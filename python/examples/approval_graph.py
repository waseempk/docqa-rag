from typing import TypedDict

from langgraph.checkpoint.memory import InMemorySaver
from langgraph.graph import END, START, StateGraph
from langgraph.types import Command, interrupt


class State(TypedDict):
    summary: str
    result: str


def approve(state: State):
    ok = interrupt(f"Create ticket '{state['summary']}'?")
    return {"result": "ticket created" if ok else "rejected"}


graph = StateGraph(State)
graph.add_node("approve", approve)
graph.add_edge(START, "approve")
graph.add_edge("approve", END)
app = graph.compile(checkpointer=InMemorySaver())

config = {"configurable": {"thread_id": "1"}}
paused = app.invoke({"summary": "Order 1002 is late", "result": ""}, config)
print(paused["__interrupt__"])

answer = input("Approve? (y/n) ")
print(app.invoke(Command(resume=answer == "y"), config)["result"])