from pathlib import Path
from unittest import IsolatedAsyncioTestCase
from uuid import UUID

import pytest
import reeve
from reeve.testing import Harness

from main import LampPlugin

MANIFEST = Path(__file__).parents[1] / "reeve-plugin.json"
ID = str(UUID(int=1))


class KelvinTests(IsolatedAsyncioTestCase):
    async def test_the_block_converts_a_color_temperature(self) -> None:
        async with Harness(LampPlugin, MANIFEST) as harness:
            assert await harness.call("block.execute", run(250)) == {"outputs": {"Kelvin": 4000}}
            impossible = run(0)
            with pytest.raises(reeve.PluginError) as failure:
                await harness.call("block.execute", impossible)
            assert failure.value.code == "NO_COLOR_TEMPERATURE"


def run(mired: float) -> dict[str, object]:
    return {
        "blockTypeId": "lamp.kelvin",
        "inputs": {"Mired": mired},
        "executionId": ID,
        "userId": ID,
        "declaredOutputs": [],
        "hostTime": "2026-01-01T12:00:00Z",
    }
