from langchain.chat_models import init_chat_model
from langgraph.graph import START, MessagesState, StateGraph
from langgraph.prebuilt import ToolNode, tools_condition

from docqa.application.agent_tools import tools_for
from docqa.application.caller_role import CallerRole
from docqa.infrastructure.ticket_store import InMemoryTicketStore

tools = tools_for(CallerRole.CUSTOMER, None, InMemoryTicketStore())
model = init_chat_model("openai:gpt-4o-mini", temperature=0).bind_tools(tools)


def call_model(state: MessagesState):
    return {"messages": [model.invoke(state["messages"])]}


graph = StateGraph(MessagesState)
graph.add_node("model", call_model)
graph.add_node("tools", ToolNode(tools))
graph.add_edge(START, "model")
graph.add_conditional_edges("model", tools_condition)  # tool calls -> "tools", otherwise end
graph.add_edge("tools", "model")

result = graph.compile().invoke({"messages": [("user", "Where is order 1002?")]})
for message in result["messages"]:
    message.pretty_print()