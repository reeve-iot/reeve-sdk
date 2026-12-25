from collections.abc import Collection, Mapping
from typing import Any

from ._contract import OPERATIONS
from ._errors import HostError

_REPAIR_START = "repair_flow.start"
_NAMED_FACTS = {
    "discovery.scan": ["discoveryProviderType"],
    "onboarding.context": ["onboardingKind", "onboardingDisplayName"],
}
_TOGETHER = [
    ["camera.session_open", "camera.session_signal", "camera.session_close"],
    ["drain.capture", "drain.restore"],
    ["onboarding.context", "onboarding.complete"],
    ["notification.send", "notification.test"],
]
_CALLERS = {"instance": "an instance", "type": "the plugin type", "run": "a run of a block"}
_FLOW_ANSWERS = {"Next": ["step"], "Retry": ["message"], "Error": ["message"], "Poll": ["stepId", "intervalMs"]}
_WITHOUT_HOST = ["config_flow.start", "config_flow.ended", _REPAIR_START]
_SERVICES = {
    "cache.": "cache",
    "devices.command": "devices.control",
    "devices.raw_properties": "devices.control",
    "devices.": "devices.read",
    "egress.": "http.egress",
    "notify.": "notify",
    "oauth.": "oauth.tokens",
    "peers.": "peers",
    "push.": "push.devices",
    "scenes.": "scenes",
    "settings.": "settings",
    "storage.": "storage",
    "tls.trust": "tls.trust",
    "tls.": "http.egress",
}


def refuse_plugin(answered: Collection[str], facts: Mapping[str, Any], declared: Mapping[str, Any]) -> None:
    for name in answered:
        if OPERATIONS.get(name, {}).get("direction") != "plugin":
            raise _invalid(f"The plugin answers the operation '{name}', which this version of Reeve does not know.")
    for name, needed in _NAMED_FACTS.items():
        missing = next((fact for fact in needed if not facts.get(fact)), None)
        if name in answered and missing is not None:
            raise _invalid(f"The plugin answers {name}, but its facts do not name '{missing}'.")
    for has, part, needed in _parts(answered, facts, declared):
        missing = next((name for name in needed if name not in answered), None)
        if has and missing is not None:
            raise _invalid(f"The plugin declares {part}, but does not answer the operation '{missing}'.")
    _refuse_half_a_group(answered)
    if _REPAIR_START in answered and not facts.get("repairFlowIds"):
        raise _invalid("The plugin answers 'repair_flow.start', but its facts name no 'repairFlowIds'.")


def refuse_scope(operation: str, scope: str) -> None:
    known = OPERATIONS.get(operation, {})
    if known.get("direction") != "host":
        raise HostError(f"This version of Reeve does not know the operation '{operation}'.", "OPERATION_UNKNOWN")
    if scope not in known["scopes"]:
        raise HostError(f"The operation {operation} cannot be used for {_CALLERS[scope]}.", "WRONG_SCOPE")


def refuse_use(operation: str, scope: str, within: str | None, answered: Collection[str]) -> None:
    if operation == "health.report" and "health.get" in answered:
        raise _invalid("The plugin answers 'health.get', so Reeve asks it for its health and takes no report.")
    if operation == "devices.feed.subscribe" and "feed.event" not in answered:
        raise _invalid("The plugin does not answer 'feed.event', so it cannot subscribe to a feed.")
    if scope != "type" or within is None:
        return
    if operation.startswith("device.") and not within.startswith("repair_flow."):
        message = f"The operation {operation} needs an instance. Without one only a repair flow can use it."
        raise HostError(message, "WRONG_SCOPE")
    if within in _WITHOUT_HOST and operation != "metrics.report":
        service = next((service for start, service in _SERVICES.items() if operation.startswith(start)), None)
        if service is None:
            raise _invalid(
                "The start and the end of a flow have no access to the host. Ask it while a step is answered."
            )
        raise HostError(f"The service '{service}' does not exist for this plugin.", "SERVICE_UNAVAILABLE")


def refuse_answer(operation: str, answer: Mapping[str, Any]) -> None:
    if operation.endswith("_flow.submit"):
        for member in _FLOW_ANSWERS.get(answer["kind"], []):
            if answer.get(member) is None:
                raise _invalid(f"The plugin answered a flow step with {answer['kind']}, but without '{member}'.")


def _refuse_half_a_group(answered: Collection[str]) -> None:
    for group in _TOGETHER:
        answers = next((name for name in group if name in answered), None)
        missing = next((name for name in group if name not in answered), None)
        if answers is not None and missing is not None:
            raise _invalid(f"The plugin answers '{answers}', but not the operation '{missing}', which belongs to it.")


def _parts(
    answered: Collection[str], facts: Mapping[str, Any], declared: Mapping[str, Any]
) -> list[tuple[bool, str, list[str]]]:
    parts: Mapping[str, Any] = declared["parts"]
    factory: Mapping[str, Any] = declared["factory"] or {}
    return [
        (bool(parts.get("blocks")), "workflow blocks", ["block.execute"]),
        (
            bool(parts.get("alertSubscribers")),
            "alert subscribers",
            ["alert.subscribe", "alert.deliver", "alert.unsubscribe"],
        ),
        (bool(factory.get("supportsConfigFlow")), "a config flow", ["config_flow.start", "config_flow.submit"]),
        ("action_flow.start" in answered, "actions", ["action_flow.submit", "menu.get"]),
        (bool(facts.get("repairFlowIds")), "repair flows", [_REPAIR_START, "repair_flow.submit"]),
    ]


def _invalid(message: str) -> HostError:
    return HostError(message, "INVALID_OPERATION")
