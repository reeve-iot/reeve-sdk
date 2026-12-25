from collections.abc import Callable

_NAME = "__reeve_operation__"


def operation[Method: Callable[..., object]](name: str) -> Callable[[Method], Method]:
    """Marks the method of a `Plugin` that answers the operation `name`, for one that is newer than this package.

    The others are methods of `Plugin` to override, without this decorator.

    The method is a coroutine that takes the `Host` of the call and the request, a dictionary, and returns the answer or
    `None` for an empty one. An operation that Reeve asks without an instance is answered by a `classmethod`, with this
    decorator below `@classmethod`.
    """

    def mark(method: Method) -> Method:
        setattr(method, _NAME, name)
        return method

    return mark


def name_of(member: object) -> str | None:
    return getattr(getattr(member, "__func__", member), _NAME, None)
