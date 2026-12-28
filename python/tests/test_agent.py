from docqa.application.agent_tools import tools_for
from docqa.application.caller_role import CallerRole
from docqa.infrastructure.ticket_store import InMemoryTicketStore


def names(role):
    return [t.name for t in tools_for(role, None, InMemoryTicketStore())]


def test_customer_gets_no_ticket_tool():
    assert "create_ticket" not in names(CallerRole.CUSTOMER)


def test_support_agent_gets_ticket_tool():
    assert "create_ticket" in names(CallerRole.SUPPORT_AGENT)