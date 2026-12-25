from collections.abc import Awaitable, Callable
from inspect import getattr_static

import reeve
from reeve._operations import PluginOperations


def answer(name: str) -> Callable[..., Awaitable[object]]:
    async def method(*arguments: object) -> object:
        return {"method": name, "arguments": [type(argument).__name__ for argument in arguments]}

    return method


def overriding(name: str) -> object:
    is_of_the_type = isinstance(getattr_static(PluginOperations, name), classmethod)
    return classmethod(answer(name)) if is_of_the_type else answer(name)


methods = {name: overriding(name) for name in vars(PluginOperations) if not name.startswith("_")}

if __name__ == "__main__":
    reeve.run(type("Every", (reeve.Plugin,), methods))
