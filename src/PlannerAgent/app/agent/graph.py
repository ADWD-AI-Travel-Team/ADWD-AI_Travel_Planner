from langgraph.graph import END, START, StateGraph
from langgraph.graph.state import CompiledStateGraph

from app.agent.state import AgentState


def _placeholder_node(state: AgentState) -> AgentState:
    return {"placeholder": state.get("placeholder", "graph-ready")}


def build_graph() -> CompiledStateGraph:
    """Build a no-op graph that proves the LangGraph runtime is wired."""
    graph = StateGraph(AgentState)
    graph.add_node("placeholder", _placeholder_node)
    graph.add_edge(START, "placeholder")
    graph.add_edge("placeholder", END)
    return graph.compile()
