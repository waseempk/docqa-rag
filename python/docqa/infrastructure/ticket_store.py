import uuid


class InMemoryTicketStore:
    def __init__(self):  # the constructor; "self" is C#'s "this"
        self.drafts = {}

    def create_draft(self, summary: str, priority: str) -> str:
        draft_id = uuid.uuid4().hex[:8]
        self.drafts[draft_id] = (summary, priority)
        return draft_id

    def approve(self, draft_id: str) -> int | None:
        if self.drafts.pop(draft_id, None) is None:
            return None
        self.approved = getattr(self, "approved", 0) + 1
        return 5000 + self.approved