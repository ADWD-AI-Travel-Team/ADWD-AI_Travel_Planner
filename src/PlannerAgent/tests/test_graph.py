from app.agent.graph import build_graph


def test_placeholder_graph_compiles_and_invokes() -> None:
    graph = build_graph()

    assert graph.invoke({}) == {"placeholder": "graph-ready"}
