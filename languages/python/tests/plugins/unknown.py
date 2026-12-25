import reeve


class Unknown(reeve.Plugin):
    @reeve.operation("unknown.operation")
    async def unknown(self, host: reeve.Host, request: object) -> None:
        raise NotImplementedError


if __name__ == "__main__":
    reeve.run(Unknown)
