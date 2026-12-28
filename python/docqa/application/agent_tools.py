from langchain.tools import tool

from . import order_catalog
from .caller_role import CallerRole
from .ticket_store import TicketStore


def tools_for(role: CallerRole, retriever, tickets: TicketStore) -> list:
    @tool
    def search_documents(query: str) -> str:
        """Searches store policy documents (returns, shipping, warranty) and returns passages with their source file."""
        return "\n\n".join(f"(source: {source}) {text}" for source, text in retriever.search(query))
    
    @tool
    def get_order_status(order_id: str) -> str:
        """Gets the status of a customer order by its four-digit order number."""
        return order_catalog.get_status(order_id)

    @tool
    def create_ticket(summary: str, priority: str) -> str:
        """Prepares a ticket draft for a person to approve. Only when the user asks. Priority: low, medium or high."""
        if priority.lower() not in {"low", "medium", "high"}:
            return "Invalid priority. Use low, medium or high."
        if not 5 <= len(summary.strip()) <= 200:
            return "Invalid summary. It must be 5 to 200 characters."
        draft_id = tickets.create_draft(summary.strip(), priority.lower())
        return f"Draft {draft_id} prepared. It is waiting for approval."

    if role is CallerRole.SUPPORT_AGENT:
        return [search_documents, get_order_status, create_ticket]
    return [search_documents, get_order_status]