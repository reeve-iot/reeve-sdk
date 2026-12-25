import json
from collections.abc import Callable

import pytest
from conftest import Pool

EVERY_OPERATION = {
    "alert.subscribe",
    "block.execute",
    "config_flow.ended",
    "config_flow.start",
    "connection.lost",
    "diagnostics.collect",
    "health.get",
    "input.command",
    "input.command_raw",
    "input.redescribe",
    "input.resync",
    "menu.get",
    "repair_flow.start",
    "view.build",
}


def test_an_instance_lives_from_create_to_destroy(pool: Pool) -> None:
    pool.create()
    pool.tell("start", "1")
    asked = pool.wait("asked")
    assert asked[2:4] == ("1", "device.discovered")
    assert json.loads(asked.third) == {"device": {"friendlyName": "Lämpchen"}}
    pool.tell("answer", asked.name, "{}")
    assert pool.wait("ok", "start").first == ""

    pool.call("redescribing", "1", "input.redescribe", '{"id": 7}')
    asked = pool.wait("asked")
    assert asked[2:] == ("redescribing", "devices.get", '{"id": 7}')
    pool.tell("answer", asked.name, '{"device": {"id": 7}}')
    assert json.loads(pool.wait("ok", "redescribing").first) == {"device": {"id": 7}}

    pool.tell("stop", "1")
    asked = pool.wait("asked")
    assert asked[2:] == ("1", "device.removed", "")
    pool.tell("answer", asked.name, "{}")
    pool.wait("ok", "stop")
    pool.tell("destroy", "1")
    pool.wait("returned", "destroy")
    assert pool.end() == (0, "")


def test_the_plugin_says_what_it_is_and_answers(pool_of: Callable[[str], Pool]) -> None:
    pool = pool_of("lamp.py")
    runs = pool.wait("runs")
    assert (runs.name, json.loads(runs.first)) == ("lamp", {"discoveryProviderType": "lamp"})
    assert {event.name for event in pool.seen if event.kind == "answers"} == EVERY_OPERATION


def test_a_run_that_is_refused_ends_with_the_reason(pool_of: Callable[[str], Pool]) -> None:
    assert pool_of("unknown.py").end() == (1, "Reeve does not know it.\n")


def test_a_plugin_with_a_method_that_cannot_answer_does_not_run(pool_of: Callable[[str], Pool]) -> None:
    status, errors = pool_of("blocking.py").end()
    assert status == 1
    assert "Blocking.view answers the operation 'health.stream', so it has to be a coroutine" in errors


def test_the_configuration_has_the_types_of_the_declaration(pool: Pool) -> None:
    pool.create(port="8080", secure="True", token="0123")
    pool.call("health", "1", "health.get")
    configuration = json.loads(pool.wait("ok", "health").first)["configuration"]
    assert configuration == {"address": "192.0.2.1", "port": 8080, "secure": True, "token": "0123"}


def test_fields_left_empty_are_none(pool: Pool) -> None:
    pool.create(port="")
    pool.call("health", "1", "health.get")
    configuration = json.loads(pool.wait("ok", "health").first)["configuration"]
    assert configuration == {"address": "192.0.2.1", "port": None, "secure": None}


def test_calls_before_the_start_is_done_are_answered_by_the_same_instance(pool: Pool) -> None:
    pool.create()
    pool.call("early", "1", "health.get")
    assert json.loads(pool.wait("ok", "early").first)["made"] == 1
    pool.tell("start", "1")
    asked = pool.wait("asked")
    pool.call("during", "1", "health.get")
    assert json.loads(pool.wait("ok", "during").first)["made"] == 1
    pool.tell("answer", asked.name, "{}")
    pool.wait("ok", "start")


@pytest.mark.parametrize(
    ("configuration", "message"),
    [
        ({"address": "nowhere"}, "LookupError: no lamp lives there"),
        ({"address": "locked"}, "The lamp refused the password."),
        ({"port": "hunter2"}, "The configuration field 'port' is not a whole number."),
        ({"secure": "hunter2"}, "The configuration field 'secure' is not true or false."),
    ],
)
def test_a_start_fails_with_the_reason(pool: Pool, configuration: dict[str, str], message: str) -> None:
    pool.create(**configuration)
    pool.tell("start", "1")
    assert pool.wait("fail", "start")[2:] == ("FAILED", message, "")


def test_an_operation_of_the_type_is_answered(pool: Pool) -> None:
    pool.call("block", "", "block.execute", '{"inputs": [1, 2]}')
    asked = pool.wait("asked")
    assert asked[2:] == ("block", "script.clock", "")
    pool.tell("answer", asked.name, '"noon"')
    assert json.loads(pool.wait("ok", "block").first) == {"outputs": {"sum": 3}, "clock": "noon"}
    assert pool.wait("log", "block")[2:4] == ("info", "lamp: the block ran")


def test_an_operation_that_needs_an_instance_says_so(pool: Pool) -> None:
    pool.call("health", "", "health.get")
    assert pool.wait("fail", "health")[2:4] == ("INVALID_STATE", "'health.get' needs an instance.")


def test_a_repair_flow_gets_the_instance_that_runs(pool: Pool) -> None:
    pool.call("without", "", "repair_flow.start", '{"repairFlowId": "address"}')
    assert json.loads(pool.wait("ok", "without").first)["title"] == "nowhere"
    pool.create()
    pool.call("with", "1", "repair_flow.start", '{"repairFlowId": "address"}')
    assert json.loads(pool.wait("ok", "with").first)["title"] == "192.0.2.1"


def test_a_call_that_is_given_up_ends_its_task(pool: Pool) -> None:
    pool.create()
    pool.call("resync", "1", "input.resync")
    assert pool.wait("log").second == "lamp: resync began"
    pool.tell("give_up", "resync")
    assert pool.wait("fail", "resync")[2:4] == ("CANCELLED", "The call was given up.")
    assert pool.wait("log").second == "lamp: resync ended"
    pool.wait("returned", "resync")


def test_a_start_is_given_up_with_its_instance(pool: Pool) -> None:
    pool.create(address="slow")
    pool.tell("start", "1")
    pool.wait("log")
    pool.tell("give_up", "1")
    assert pool.wait("fail", "start").first == "CANCELLED"
    pool.wait("returned", "start")


def test_the_thread_of_a_call_returns_when_the_host_lives_on(pool: Pool) -> None:
    pool.call("alerts", "", "alert.subscribe")
    pool.wait("ok", "alerts")
    pool.wait("returned", "alerts")


def test_a_plugin_error_keeps_its_code_and_details(pool: Pool) -> None:
    pool.create()
    pool.call("command", "1", "input.command", '{"key": "colour"}')
    assert pool.wait("fail", "command")[2:] == ("NOT_SUPPORTED", "colour cannot be set", '{"key": "colour"}')


def test_a_plugin_error_with_details_that_are_no_json_fails_the_call(pool: Pool) -> None:
    pool.create()
    pool.call("command", "1", "input.command", '{"key": "scene"}')
    failed = pool.wait("fail", "command")
    assert failed.first == "FAILED"
    assert failed.second.startswith("TypeError: ")
    assert '{"key": key}' in pool.wait("log", "1").second


def test_another_exception_is_answered_with_its_type_and_logged(pool: Pool) -> None:
    pool.create()
    pool.call("raw", "1", "input.command_raw", '{"a": 1}')
    assert pool.wait("fail", "raw")[2:] == ("FAILED", "ZeroDivisionError: the lamp has no brightness", "")
    logged = pool.wait("log", "1")
    assert logged.first == "error"
    assert logged.second.startswith("reeve: input.command_raw failed\nTraceback")
    pool.call("bare", "1", "input.command_raw")
    assert pool.wait("fail", "bare").second == "TimeoutError"


def test_an_exit_in_a_handler_fails_its_call_and_nothing_else(pool: Pool) -> None:
    pool.create("1")
    pool.create("2", address="quit")
    pool.call("lost", "1", "connection.lost")
    message = "RuntimeError: The plugin called sys.exit(3), which would end all its instances."
    assert pool.wait("fail", "lost")[2:4] == ("FAILED", message)
    logged = pool.wait("log", "1")
    assert logged.first == "error"
    assert logged.second.startswith("reeve: connection.lost failed\nTraceback")
    pool.tell("start", "2")
    assert "sys.exit('no lamp')" in pool.wait("fail", "start").second
    pool.call("health", "1", "health.get")
    pool.wait("ok", "health")


def test_an_answer_that_is_no_json_fails_the_call(pool: Pool) -> None:
    pool.create()
    pool.call("menu", "1", "menu.get")
    failed = pool.wait("fail", "menu")
    assert failed.first == "FAILED"
    assert failed.second.startswith("ValueError: ")


def test_a_failure_of_the_host_passes_through(pool: Pool) -> None:
    pool.create()
    pool.call("redescribing", "1", "input.redescribe")
    error = {"code": "PERMISSION_DENIED", "message": "Not allowed.", "details": {"permission": "devices.read"}}
    pool.tell("refuse", pool.wait("asked").name, json.dumps(error))
    failed = pool.wait("fail", "redescribing")
    assert (failed.first, failed.second, json.loads(failed.third)) == tuple(error.values())


def test_a_request_that_is_no_json_is_refused(pool: Pool) -> None:
    pool.create()
    pool.call("health", "1", "health.get", "{no")
    failed = pool.wait("fail", "health")
    assert failed.first == "INVALID_JSON"
    assert failed.second.startswith("The request of 'health.get' is not JSON: ")


def test_log_lines_arrive_with_their_level_and_instance(pool: Pool) -> None:
    pool.create("1")
    pool.create("2")
    pool.call("view", "2", "view.build")
    pool.wait("ok", "view")
    lines = [event[1:4] for event in pool.seen if event.kind == "log"]
    assert lines == [
        ("2", "trace", "lamp: a trace"),
        ("2", "debug", "lamp: a detail"),
        ("2", "info", "lamp: a line for people"),
        ("2", "warning", "lamp: a doubt"),
        ("2", "error", "lamp: a fault"),
        ("2", "critical", "lamp: the end"),
    ]


def test_a_task_that_fails_unseen_is_logged_for_its_instance(pool: Pool) -> None:
    pool.create()
    pool.call("diagnostics", "1", "diagnostics.collect")
    logged = pool.wait("log")
    assert (logged.name, logged.first) == ("1", "error")
    assert logged.second.endswith("RuntimeError: the background gave in")


def test_a_host_that_has_ended_refuses_questions_and_its_lines_go_to_standard_error(pool: Pool) -> None:
    pool.call("flow", "", "config_flow.start")
    pool.wait("ok", "flow")
    pool.call("ended", "", "config_flow.ended")
    pool.wait("ok", "ended")
    assert pool.end() == (0, "lamp: INVALID_STATE: The reeve_host has ended.\n")
    assert all(event.kind != "log" for event in pool.seen)
