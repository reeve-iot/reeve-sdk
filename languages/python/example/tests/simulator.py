import asyncio
import json
from typing import Self

from lamp import State


class Simulator:
    def __init__(self) -> None:
        self.port: int = 0
        self.state: State = {"id": "4c1f", "name": "Desk lamp", "on": False, "brightness": 60}

    async def __aenter__(self) -> Self:
        self.server = await asyncio.start_server(self.answer, "127.0.0.1", self.port)
        self.port = self.server.sockets[0].getsockname()[1]
        return self

    async def __aexit__(self, *error: object) -> None:
        self.server.close()
        await self.server.wait_closed()

    async def answer(self, reader: asyncio.StreamReader, writer: asyncio.StreamWriter) -> None:
        self.state.update(json.loads(await reader.readline()))
        writer.write(json.dumps(self.state).encode() + b"\n")
        await writer.drain()
        writer.close()
