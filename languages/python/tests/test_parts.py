import asyncio
import json
from collections.abc import Callable, Iterator, Mapping
from pathlib import Path
from typing import Any, Protocol

import pytest
from conftest import Pool, field
from plugins.parts import Bridge

import reeve
from reeve import flows, records
from reeve.testing import Harness

type Record = Mapping[str, object]

ID = "0f8fad5b-d9cb-469f-a165-70867728950e"
SUBSCRIPTION = {"subscriptionId": ID, "subscriber": "siren"}


class Reeve(Protocol):
    """Asks the plugin `Bridge`: of its instance, which has the key `old`, or without one."""

    asked: list[tuple[str, Any]]

    def ask(self, operation: str, request: Record | None = None, *, of_instance: bool = False) -> Any: ...

    def answer(self, operation: str, answer: Record | reeve.HostError) -> None: ...


class OnHarness:
    def __init__(self, harness: Harness, runner: asyncio.Runner) -> None:
        self.asked: list[tuple[str, Any]] = []
        self._harness = harness
        self._instance = harness.create(key="old")
        self._runner = runner
        for operation in ("cache.set", "settings.config.save"):
            self.answer(operation, {})

    def ask(self, operation: str, request: Record | None = None, *, of_instance: bool = False) -> Any:
        asked = self._instance if of_instance else self._harness
        return self._runner.run(asked.call(operation, request))

    def answer(self, operation: str, answer: Record | reeve.HostError) -> None:
        def reply(request: Any) -> Record:
            self.asked.append((operation, request))
            if isinstance(answer, reeve.HostError):
                raise answer
            return answer

        self._harness.answer(operation, reply)


class OnLibrary:
    def __init__(self, pool: Pool) -> None:
        self.asked: list[tuple[str, Any]] = []
        self._pool = pool
        self._answers: dict[str, Record | reeve.HostError] = {}
        pool.create(key="old")

    def ask(self, operation: str, request: Record | None = None, *, of_instance: bool = False) -> Any:
        self._pool.call(operation, "1" if of_instance else "", operation, json.dumps(request or {}))
        while (event := self._pool.wait_for_one(["asked", "ok", "fail"])).kind == "asked":
            self.asked.append((event.second, json.loads(event.third)))
            match self._answers.get(event.second, {}):
                case reeve.HostError() as error:
                    refusal = {"code": error.code, "message": error.message, "details": error.details}
                    self._pool.tell("refuse", event.name, json.dumps(refusal))
                case answer:
                    self._pool.tell("answer", event.name, json.dumps(answer))
        if event.kind == "fail":
            raise reeve.PluginError(event.second, event.first, json.loads(event.third or "null"))
        return json.loads(event.first or "{}")

    def answer(self, operation: str, answer: Record | reeve.HostError) -> None:
        self._answers[operation] = answer


@pytest.fixture
def harness(tmp_path: Path) -> Iterator[OnHarness]:
    factory = {"configurationSchema": [field("address", "Text"), field("key", "Password")], "supportsConfigFlow": True}
    parts: Record = {"blocks": ["bridge.kelvin", "bridge.rename"], "alertSubscribers": ["siren"]}
    manifest = tmp_path / "reeve-plugin.json"
    manifest.write_text(json.dumps({"declared": {"schemaVersion": 1, "factory": factory, "parts": parts}}))

    with asyncio.Runner() as runner:
        harness = runner.run(Harness(Bridge, manifest).__aenter__())
        yield OnHarness(harness, runner)
        runner.run(harness.__aexit__(None, None, None))


@pytest.fixture
def library_of_reeve(pool_of: Callable[[str], Pool]) -> OnLibrary:
    return OnLibrary(pool_of("parts.py"))


@pytest.fixture(params=["harness", "library_of_reeve"])
def host(request: pytest.FixtureRequest) -> Reeve:
    return request.getfixturevalue(request.param)


def block(name: str, **inputs: object) -> Record:
    return {
        "blockTypeId": name,
        "inputs": inputs,
        "executionId": ID,
        "userId": ID,
        "declaredOutputs": [],
        "hostTime": "2026-01-31T12:00:00Z",
    }


def answers(step: str, answers: Record | None = None, **before: Record) -> dict[str, object]:
    return {"flowId": "1", "userId": ID, "stepId": step, "answers": answers or {}, "priorStepAnswers": before}


def test_a_block_gets_inputs_and_gives_outputs(host: Reeve) -> None:
    assert host.ask("block.execute", block("bridge.kelvin", Mired=250)) == {"outputs": {"Kelvin": 4000.0}}


def test_the_code_of_a_failed_block_reaches_the_workflow(host: Reeve) -> None:
    with pytest.raises(reeve.PluginError, match="Mired must be more") as failed:
        host.ask("block.execute", block("bridge.kelvin", Mired=0))
    assert failed.value.code == "NO_COLOR_TEMPERATURE"
    assert failed.value.details == {"kind": "Coded", "workflowCode": "NO_COLOR_TEMPERATURE"}


def test_a_block_that_fails_without_a_code_has_none_for_the_workflow(host: Reeve) -> None:
    with pytest.raises(reeve.PluginError, match=r"There is no block 'bridge\.other'\.") as failed:
        host.ask("block.execute", block("bridge.other"))
    assert (failed.value.code, failed.value.details) == ("FAILED", None)


@pytest.mark.parametrize(
    ("refusal", "details"),
    [
        (
            reeve.HostError("No such device.", "INVALID_OPERATION"),
            {"kind": "Coded", "workflowCode": "INVALID_OPERATION"},
        ),
        (
            reeve.HostError("Not allowed.", "PERMISSION_DENIED", {"permission": "devices.read"}),
            {"kind": "Coded", "workflowCode": "PERMISSION_DENIED"},
        ),
        (
            reeve.HostError("No such secret.", details={"kind": "Coded", "workflowCode": "secret-unresolved"}),
            {"kind": "Coded", "workflowCode": "secret-unresolved"},
        ),
        (reeve.HostError("It broke."), None),
    ],
)
def test_what_reeve_refuses_a_block_reaches_the_workflow(
    host: Reeve, refusal: reeve.HostError, details: Record | None
) -> None:
    host.answer("script.devices.get", refusal)
    with pytest.raises(reeve.PluginError, match=refusal.message) as failed:
        host.ask("block.execute", block("bridge.rename", Device=ID))
    assert (failed.value.code, failed.value.details) == (refusal.code, details)


def test_a_config_flow_waits_for_the_button_and_ends_in_a_configuration(host: Reeve, tmp_path: Path) -> None:
    button = tmp_path / "button"
    user = {"address": str(button)}

    first = host.ask("config_flow.start")
    assert (first["id"], first["mode"], first["fields"][0]["name"]) == ("user", "Form", "address")
    again = host.ask("config_flow.submit", answers("user", {"address": ""}))
    assert again == {"kind": "Retry", "message": "Say where the bridge is."}

    link = host.ask("config_flow.submit", answers("user", user))
    assert link["kind"] == "Next"
    assert (link["step"]["id"], link["step"]["mode"], link["step"]["pollIntervalMs"]) == ("link", "Polling", 2000)
    waiting = host.ask("config_flow.submit", answers("link", user=user))
    assert waiting == {"kind": "Poll", "stepId": "link", "intervalMs": 500}

    button.write_text("secret")
    done = host.ask("config_flow.submit", answers("link", user=user))
    assert done == {"kind": "Finish", "finalConfig": {"address": str(button), "key": "secret"}}


@pytest.mark.parametrize(("of_instance", "description"), [(True, "running"), (False, "stopped")])
def test_a_repair_flow_saves_a_new_key(host: Reeve, of_instance: bool, description: str) -> None:
    host.answer("settings.config.get", {"config": {"address": "192.0.2.1", "key": "old"}})
    repair = {"repairFlowId": "sign-in"}
    step = host.ask("repair_flow.start", repair, of_instance=of_instance)
    assert (step["id"], step["description"]) == ("key", description)

    submitted = repair | {"pluginInstanceId": ID, "issueId": ID} | answers("key", {"key": "new"})
    assert host.ask("repair_flow.submit", submitted, of_instance=of_instance)["kind"] == "Finish"
    assert host.asked == [
        ("settings.config.get", {"instanceId": ID}),
        ("settings.config.save", {"instanceId": ID, "config": {"address": "192.0.2.1", "key": "new"}}),
    ]
    sure = host.ask("action_flow.start", {"actionId": "forget"}, of_instance=True)
    assert sure["description"] == f"The bridge forgets {'new' if of_instance else 'old'}."


def test_an_action_of_the_instance_runs(host: Reeve) -> None:
    [action] = host.ask("menu.get", of_instance=True)["actions"]
    chosen = {"actionId": action["actionId"]}
    step = host.ask("action_flow.start", chosen, of_instance=True)
    assert (step["mode"], step["description"]) == ("InfoMessage", "The bridge forgets old.")
    submitted = chosen | answers(step["id"])
    assert host.ask("action_flow.submit", submitted, of_instance=True)["kind"] == "Finish"
    again = host.ask("action_flow.submit", submitted, of_instance=True)
    assert again == {"kind": "Error", "message": "The bridge has no key."}


def test_an_alert_reaches_its_subscriber(host: Reeve) -> None:
    alert = {
        "issueId": ID,
        "pluginInstanceId": ID,
        "code": "LEAK",
        "severity": "Critical",
        "message": "Water!",
        "raisedAtUtc": "2026-01-31T12:00:00Z",
    }
    host.ask("alert.subscribe", SUBSCRIPTION)
    host.ask("alert.deliver", SUBSCRIPTION | {"alert": alert})
    host.ask("alert.unsubscribe", SUBSCRIPTION)
    assert host.asked == [("cache.set", {"key": "siren", "value": "Water!"})]


DEFINITION: records.OAuth2StepDefinition = {
    "authorizationEndpoint": "https://example.com/authorize",
    "tokenEndpoint": "https://example.com/token",
    "clientId": "reeve",
    "clientSecret": "secret",
    "scopes": ["devices"],
}


@pytest.mark.parametrize(
    "step",
    [
        flows.form(
            "user",
            "Cloud",
            [
                flows.field("port", "Port", "Integer", required=False, default="80", description="Mostly 80"),
                flows.field("region", "Region", "Select", options={"eu": "Europe", "us": "America"}),
            ],
            allow_back=True,
        ),
        flows.info("read", "Read this", "The bridge is new."),
        flows.polling("link", "Press the button", 0.25, description="It is on top."),
        flows.validate("check", "Checking"),
        flows.oauth2("vendor", "Sign in", DEFINITION),
    ],
    ids=lambda step: step["mode"],
)
def test_reeve_takes_every_step(tmp_path: Path, step: records.ConfigFlowStep) -> None:
    class Shown(reeve.Plugin):
        @classmethod
        async def config_flow_start(cls, host: reeve.Host, request: records.Empty) -> records.ConfigFlowStep:
            return step

    assert ask(Shown, tmp_path, "config_flow.start", {}) == step


@pytest.mark.parametrize(
    ("answer", "member"),
    [
        ({"kind": "Next"}, "step"),
        ({"kind": "Retry"}, "message"),
        ({"kind": "Error", "message": None}, "message"),
        ({"kind": "Poll", "intervalMs": 500}, "stepId"),
        ({"kind": "Poll", "stepId": "link"}, "intervalMs"),
    ],
)
def test_an_answer_that_lacks_a_member_is_refused(
    tmp_path: Path, answer: records.FlowSubmitResponse, member: str
) -> None:
    class Lacking(reeve.Plugin):
        @classmethod
        async def config_flow_submit(
            cls, host: reeve.Host, request: records.ConfigFlowSubmitRequest
        ) -> records.FlowSubmitResponse:
            return answer

    refusal = f"answered a flow step with {answer['kind']}, but without '{member}'"
    with pytest.raises(reeve.HostError, match=refusal) as refused:
        ask(Lacking, tmp_path, "config_flow.submit", answers("link"))
    assert refused.value.code == "INVALID_OPERATION"


def ask(plugin: type[reeve.Plugin], directory: Path, operation: str, request: Record) -> Any:
    manifest = directory / "reeve-plugin.json"
    manifest.write_text(json.dumps({"declared": {"schemaVersion": 1, "factory": None, "parts": {}}}))

    async def scenario() -> Any:
        async with Harness(plugin, manifest) as harness:
            return await harness.call(operation, request)

    return asyncio.run(scenario())
