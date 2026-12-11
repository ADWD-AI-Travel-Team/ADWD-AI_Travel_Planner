from pydantic import AnyHttpUrl


class CoreClient:
    """Configuration-only placeholder until Core API contracts are reviewed."""

    def __init__(self, base_url: AnyHttpUrl) -> None:
        self._base_url = base_url

    @property
    def base_url(self) -> AnyHttpUrl:
        return self._base_url
