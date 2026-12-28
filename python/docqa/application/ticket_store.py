from typing import Protocol


class TicketStore(Protocol):
    def create_draft(self, summary: str, priority: str) -> str: ...