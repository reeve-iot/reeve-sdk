import reeve


class Blocking(reeve.Plugin):
    @reeve.operation("health.stream")
    def view(self) -> None:
        raise NotImplementedError


if __name__ == "__main__":
    reeve.run(Blocking)
