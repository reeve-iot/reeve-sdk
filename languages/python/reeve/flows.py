"""The steps and answers of config flows, repair flows and action flows.

A flow is a row of steps. Its `start` operation gives the first one, and its `submit` operation takes the answers to a
step and says what follows. This one asks for an address, waits for the button of the bridge and ends in a
configuration:

    from reeve import flows


    class Bridge(reeve.Plugin):
        @classmethod
        async def config_flow_start(cls, host: reeve.Host, request: Empty) -> ConfigFlowStep:
            return flows.form("user", "Bridge", [flows.field("address", "Address")])

        @classmethod
        async def config_flow_submit(cls, host: reeve.Host, request: ConfigFlowSubmitRequest) -> FlowSubmitResponse:
            if request["stepId"] == "user":
                return flows.next_step(flows.polling("link", "Press the button on the bridge", 2))
            address = request["priorStepAnswers"]["user"]["address"]
            key = await pair(address)
            if key is None:
                return flows.poll("link", 2)
            return flows.finish({"address": address, "key": key})

Keep nothing between two steps but what is in their answers: the next one can reach another process of the plugin, and
the same one can come twice.
"""

from __future__ import annotations

from typing import TYPE_CHECKING

if TYPE_CHECKING:
    from collections.abc import Iterable, Mapping

    from .records import (
        ConfigFlowStep,
        FlowSubmitResponse,
        OAuth2StepDefinition,
        PluginConfigField,
        PluginConfigFieldType,
    )

__all__ = [
    "error",
    "field",
    "finish",
    "form",
    "info",
    "next_step",
    "oauth2",
    "poll",
    "polling",
    "retry",
    "validate",
]


def field(
    name: str,
    label: str,
    type: PluginConfigFieldType = "Text",
    *,
    required: bool = True,
    sensitive: bool = False,
    default: str | None = None,
    description: str | None = None,
    options: Mapping[str, str] | None = None,
) -> PluginConfigField:
    """A field of a form.

    Its answer is an `int` or `None` for an `Integer`, a `bool` for a `Boolean` and text for the others, which is empty
    when nothing was entered. `default` is text for every type, such as `"80"` or `"true"`. `options` has the choices of
    a `Select`, the label by the value that is the answer. A `Password` is a secret also without `sensitive`.
    """
    return {
        "name": name,
        "label": label,
        "type": type,
        "required": required,
        "sensitive": sensitive,
        "defaultValue": default,
        "description": description,
        "options": None if options is None else [{"value": value, "label": text} for value, text in options.items()],
    }


def form(
    id: str,
    title: str,
    fields: Iterable[PluginConfigField],
    *,
    description: str | None = None,
    allow_back: bool = False,
) -> ConfigFlowStep:
    """A step with fields to fill in. `allow_back` shows a button that goes back to the step before."""
    return {
        "id": id,
        "title": title,
        "mode": "Form",
        "fields": list(fields),
        "description": description,
        "allowBack": allow_back,
    }


def info(id: str, title: str, text: str, *, allow_back: bool = False) -> ConfigFlowStep:
    """A step with a text and a button to go on."""
    return {"id": id, "title": title, "mode": "InfoMessage", "description": text, "allowBack": allow_back}


def polling(
    id: str, title: str, interval: float, *, description: str | None = None, allow_back: bool = False
) -> ConfigFlowStep:
    """A step that is submitted without answers after `interval` seconds, for example to wait until somebody has pressed
    a button on the device. Answer it with `poll` while there is nothing yet.
    """
    return {
        "id": id,
        "title": title,
        "mode": "Polling",
        "pollIntervalMs": _milliseconds(interval),
        "description": description,
        "allowBack": allow_back,
    }


def validate(id: str, title: str, *, description: str | None = None) -> ConfigFlowStep:
    """A step that is submitted by itself, once and at once, for a short check."""
    return {"id": id, "title": title, "mode": "Validate", "description": description}


def oauth2(
    id: str,
    title: str,
    definition: OAuth2StepDefinition,
    *,
    description: str | None = None,
    allow_back: bool = False,
) -> ConfigFlowStep:
    """A sign-in with the vendor. The submit of a config flow then has the tokens in its member `oAuth`."""
    return {
        "id": id,
        "title": title,
        "mode": "OAuth2",
        "oAuth2Definition": definition,
        "description": description,
        "allowBack": allow_back,
    }


def next_step(step: ConfigFlowStep) -> FlowSubmitResponse:
    """Goes on with another step. One with the id of the current step takes its place, for example to show progress."""
    return {"kind": "Next", "step": step}


def finish(configuration: Mapping[str, object] | None = None) -> FlowSubmitResponse:
    """Ends the flow. A config flow gives the configuration of the instance, a repair and an action give none."""
    return {"kind": "Finish", "finalConfig": None if configuration is None else dict(configuration)}


def retry(message: str) -> FlowSubmitResponse:
    """Shows the same step again with a message that says what is wrong with the answers."""
    return {"kind": "Retry", "message": message}


def error(message: str) -> FlowSubmitResponse:
    """Ends the flow with a failure that people read."""
    return {"kind": "Error", "message": message}


def poll(step_id: str, interval: float) -> FlowSubmitResponse:
    """Asks for the step `step_id`, one made with `polling`, again after `interval` seconds."""
    return {"kind": "Poll", "stepId": step_id, "intervalMs": _milliseconds(interval)}


def _milliseconds(seconds: float) -> int:
    return round(seconds * 1000)
