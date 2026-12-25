from collections.abc import Mapping
from typing import Any

from ._json import json_of

FAILED = "FAILED"


class PluginError(Exception):
    """A failure the plugin answers with: a message for people and a code for programs.

    `code` is one of `errorCodes` in `native/operations.json` or one of the plugin's own, in capitals. `details` is an
    object with more about the failure; it has to fit into JSON.

    In a workflow block `code` is also the code that the workflow can match in its error handling. When the block gives
    `details`, they are a `BlockFailureDetails` and say that code instead.
    """

    def __init__(self, message: str, code: str = FAILED, details: Mapping[str, object] | None = None) -> None:
        super().__init__(message)
        json_of(details)
        self.message = message
        self.code = code
        self.details = details


class HostError(Exception):
    """Reeve refused or failed what the plugin asked.

    `code` is one of `errorCodes` in `native/operations.json`; `details` is there for failures that have more to say.
    A handler that lets it out fails with the same code, message and details.
    """

    def __init__(self, message: str, code: str = FAILED, details: Mapping[str, Any] | None = None) -> None:
        super().__init__(message)
        self.message = message
        self.code = code
        self.details = details


def reason_of(error: Exception) -> str:
    if isinstance(error, PluginError | HostError):
        return error.message
    kind, text = type(error).__name__, str(error)
    return f"{kind}: {text}" if text else kind
