from collections.abc import Mapping
from pathlib import Path
from typing import Any, ClassVar, Self

import reeve
from reeve import flows
from reeve.records import (
    ActionFlowStartRequest,
    ActionFlowSubmitRequest,
    AlertDeliverRequest,
    AlertSubscribeRequest,
    AlertUnsubscribeRequest,
    BlockExecuteRequest,
    BlockExecuteResponse,
    ConfigFlowStep,
    ConfigFlowSubmitRequest,
    Empty,
    FlowSubmitResponse,
    MenuGetResponse,
    NativePluginFacts,
    RepairFlowStartRequest,
    RepairFlowSubmitRequest,
)

SIGN_IN = "sign-in"


def pair(address: str) -> str | None:
    button = Path(address)
    return button.read_text() if button.exists() else None


class Bridge(reeve.Plugin):
    facts: ClassVar[NativePluginFacts] = {"repairFlowIds": [SIGN_IN]}
    subscriptions: ClassVar[dict[str, reeve.Host]] = {}

    def __init__(self, host: reeve.Host, configuration: Mapping[str, Any]) -> None:
        super().__init__(host, configuration)
        self.key = configuration["key"]

    @classmethod
    async def block_execute(cls, host: reeve.Host, request: BlockExecuteRequest) -> BlockExecuteResponse:
        inputs = request["inputs"]
        match request["blockTypeId"]:
            case "bridge.kelvin":
                mired: float = inputs["Mired"]
                if mired <= 0:
                    raise reeve.PluginError("Mired must be more than 0.", "NO_COLOR_TEMPERATURE")
                return {"outputs": {"Kelvin": 1_000_000 / mired}}
            case "bridge.rename":
                device = await host.script_devices_get({"deviceId": inputs["Device"]})
                return {"outputs": {"Name": device["friendlyName"]}}
            case unknown:
                raise reeve.PluginError(f"There is no block '{unknown}'.")

    @classmethod
    async def config_flow_start(cls, host: reeve.Host, request: Empty) -> ConfigFlowStep:
        return flows.form("user", "Bridge", [flows.field("address", "Address")])

    @classmethod
    async def config_flow_submit(cls, host: reeve.Host, request: ConfigFlowSubmitRequest) -> FlowSubmitResponse:
        if request["stepId"] == "user":
            if not request["answers"]["address"]:
                return flows.retry("Say where the bridge is.")
            return flows.next_step(flows.polling("link", "Press the button on the bridge", 2))
        address = request["priorStepAnswers"]["user"]["address"]
        key = pair(address)
        if key is None:
            return flows.poll("link", 0.5)
        return flows.finish({"address": address, "key": key})

    @classmethod
    async def repair_flow_start(
        cls, instance: Self | None, host: reeve.Host, request: RepairFlowStartRequest
    ) -> ConfigFlowStep:
        key = flows.field("key", "Key", "Password")
        return flows.form("key", "Sign in again", [key], description="stopped" if instance is None else "running")

    @classmethod
    async def repair_flow_submit(
        cls, instance: Self | None, host: reeve.Host, request: RepairFlowSubmitRequest
    ) -> FlowSubmitResponse:
        key = request["answers"]["key"]
        instance_id = request["pluginInstanceId"]
        saved = await host.settings_config_get({"instanceId": instance_id})
        await host.settings_config_save({"instanceId": instance_id, "config": saved["config"] | {"key": key}})
        if instance is not None:
            instance.key = key
        return flows.finish()

    async def menu_get(self, host: reeve.Host, request: Empty) -> MenuGetResponse:
        return {"actions": [{"actionId": "forget", "label": "Forget the key"}]}

    async def action_flow_start(self, host: reeve.Host, request: ActionFlowStartRequest) -> ConfigFlowStep:
        return flows.info("sure", "Forget the key", f"The bridge forgets {self.key}.")

    async def action_flow_submit(self, host: reeve.Host, request: ActionFlowSubmitRequest) -> FlowSubmitResponse:
        if self.key is None:
            return flows.error("The bridge has no key.")
        self.key = None
        return flows.finish()

    @classmethod
    async def alert_subscribe(cls, host: reeve.Host, request: AlertSubscribeRequest) -> None:
        cls.subscriptions[request["subscriptionId"]] = host

    @classmethod
    async def alert_deliver(cls, host: reeve.Host, request: AlertDeliverRequest) -> None:
        subscription = cls.subscriptions[request["subscriptionId"]]
        await subscription.cache_set({"key": request["subscriber"], "value": request["alert"]["message"]})

    @classmethod
    async def alert_unsubscribe(cls, host: reeve.Host, request: AlertUnsubscribeRequest) -> None:
        del cls.subscriptions[request["subscriptionId"]]


if __name__ == "__main__":
    reeve.run(Bridge)
