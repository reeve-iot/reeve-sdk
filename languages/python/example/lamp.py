"""The protocol of the lamp: a line of JSON with what to change, answered by a line with the whole state."""

import asyncio
import json
from typing import TypedDict

import reeve


class State(TypedDict):
    id: str
    name: str
    on: bool
    brightness: int


class Connection:
    state: State

    def __init__(self, address: str, port: int) -> None:
        self.address = address
        self.port = port

    async def send(self, **changes: bool | int) -> None:
        try:
            async with asyncio.timeout(5):
                reader, writer = await asyncio.open_connection(self.address, self.port)
                try:
                    writer.write(json.dumps(changes).encode() + b"\n")
                    self.state = json.loads(await reader.readline())
                finally:
                    writer.close()
        except (OSError, ValueError) as error:
            raise reeve.PluginError(f"The lamp at {self.address} does not answer.") from error
