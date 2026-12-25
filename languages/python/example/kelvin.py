"""A workflow block that converts a color temperature."""

import reeve
from reeve.records import BlockExecuteRequest, BlockExecuteResponse


class KelvinBlock(reeve.Plugin):
    @classmethod
    async def block_execute(cls, host: reeve.Host, request: BlockExecuteRequest) -> BlockExecuteResponse:
        mired: float = request["inputs"]["Mired"]
        if mired <= 0:
            raise reeve.PluginError("Mired must be more than 0.", "NO_COLOR_TEMPERATURE")
        return {"outputs": {"Kelvin": 1_000_000 / mired}}
