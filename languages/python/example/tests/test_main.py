from collections.abc import Mapping
from pathlib import Path
from unittest import IsolatedAsyncioTestCase
from uuid import UUID

import pytest
import reeve
from reeve.testing import Harness

from main import LampPlugin
from simulator import Simulator

MANIFEST = Path(__file__).parents[1] / "reeve-plugin.json"
ID = str(UUID(int=1))


class LampTests(IsolatedAsyncioTestCase):
    async def test_a_command_reaches_the_lamp(self) -> None:
        async with Simulator() as device, Harness(LampPlugin, MANIFEST) as harness:
            lamp = harness.create(address="127.0.0.1", port=device.port)
            await lamp.start()
            assert harness.devices["4c1f"]["friendlyName"] == "Desk lamp"
            assert harness.states["4c1f"]["isOn"] is False
            await lamp.command("4c1f", {"light.isOn": True, "light.brightness": 40})
            assert (device.state["on"], device.state["brightness"]) == (True, 40)
            assert (harness.states["4c1f"]["isOn"], harness.states["4c1f"]["brightness"]) == (True, 40)

    async def test_a_lamp_that_was_away_comes_back(self) -> None:
        device = Simulator()
        async with Harness(LampPlugin, MANIFEST) as harness:
            async with device:
                lamp = harness.create(address="127.0.0.1", port=device.port)
                await lamp.start()
            await harness.advance(10)
            assert harness.online["4c1f"] is False
            health = await lamp.call("health.get")
            assert health == {"status": "Degraded", "message": "The lamp at 127.0.0.1 does not answer."}
            async with device:
                await harness.advance(10)
                assert harness.online["4c1f"] is True

    async def test_the_config_flow_asks_again_until_the_lamp_answers(self) -> None:
        async with Simulator() as device, Harness(LampPlugin, MANIFEST) as harness:
            step = await harness.call("config_flow.start")
            assert [field["name"] for field in step["fields"]] == ["address", "port"]
            wrong = await harness.call("config_flow.submit", submitted({"address": "127.0.0.1", "port": 1}))
            assert (wrong["kind"], wrong["message"]) == ("Retry", "The lamp at 127.0.0.1 does not answer.")
            answers = {"address": "127.0.0.1", "port": device.port}
            right = await harness.call("config_flow.submit", submitted(answers))
            assert (right["kind"], right["finalConfig"]) == ("Finish", answers)

    async def test_the_block_converts_a_color_temperature(self) -> None:
        async with Harness(LampPlugin, MANIFEST) as harness:
            assert await harness.call("block.execute", run(250)) == {"outputs": {"Kelvin": 4000}}
            with pytest.raises(reeve.PluginError) as failure:
                await harness.call("block.execute", run(0))
            assert failure.value.code == "NO_COLOR_TEMPERATURE"


def submitted(answers: Mapping[str, object]) -> dict[str, object]:
    return {"flowId": ID, "userId": ID, "stepId": "lamp", "answers": answers, "priorStepAnswers": {}}


def run(mired: float) -> dict[str, object]:
    return {
        "blockTypeId": "lamp.kelvin",
        "inputs": {"Mired": mired},
        "executionId": ID,
        "userId": ID,
        "declaredOutputs": [],
        "hostTime": "2026-01-01T12:00:00Z",
    }
