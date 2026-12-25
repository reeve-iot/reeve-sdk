import logging
import sys
from contextvars import ContextVar

from ._library import Library

log = logging.getLogger("reeve")
current_host: ContextVar[int | None] = ContextVar("reeve_host", default=None)


class HostHandler(logging.Handler):
    def __init__(self, library: Library) -> None:
        super().__init__()
        self._library = library
        self.setFormatter(logging.Formatter("%(name)s: %(message)s"))

    def emit(self, record: logging.LogRecord) -> None:
        try:
            host = current_host.get()
            if host is not None and self._library.cancelled(host, 0) >= 0:
                self._library.log(host, min(record.levelno // 10, 5), self.format(record))
            elif record.levelno >= logging.INFO:
                print(self.format(record), file=sys.stderr)
        except Exception:
            self.handleError(record)


def log_to_host(library: Library) -> None:
    root = logging.getLogger()
    root.setLevel(logging.NOTSET)
    root.addHandler(HostHandler(library))
