from typing import TypedDict


class AgentState(TypedDict, total=False):
    """Minimal typed state; add fields only after planning requirements are defined."""

    placeholder: str
