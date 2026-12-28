import os
import secrets

from fastapi import Depends, FastAPI, Header, HTTPException, Query
from langchain.chat_models import init_chat_model
from langchain_openai import OpenAIEmbeddings

from ..application.agent_service import ask
from ..application.caller_role import CallerRole
from ..infrastructure.ticket_store import InMemoryTicketStore
from ..infrastructure.vector_store import InMemoryRetriever

SERVICE_KEY = os.environ["DOCQA_API_KEY"]
SUPPORT_KEY = os.environ["DOCQA_SUPPORT_KEY"]
if SERVICE_KEY == SUPPORT_KEY:
    raise RuntimeError("The two keys must be different.")

model = init_chat_model("openai:gpt-4o-mini", temperature=0)
retriever = InMemoryRetriever(OpenAIEmbeddings(model="text-embedding-3-small"))
tickets = InMemoryTicketStore()
app = FastAPI()


def caller_role(x_api_key: str = Header(default="")) -> CallerRole:
    if secrets.compare_digest(x_api_key.encode(), SUPPORT_KEY.encode()):
        return CallerRole.SUPPORT_AGENT
    if secrets.compare_digest(x_api_key.encode(), SERVICE_KEY.encode()):
        return CallerRole.CUSTOMER
    raise HTTPException(401)


@app.get("/agent")
def agent(q: str = Query(min_length=1, max_length=1000), role: CallerRole = Depends(caller_role)):
    return ask(model, q, role, retriever, tickets)


@app.post("/tickets/drafts/{draft_id}/approve")
def approve(draft_id: str, role: CallerRole = Depends(caller_role)):
    if role is not CallerRole.SUPPORT_AGENT:
        raise HTTPException(403)
    ticket_id = tickets.approve(draft_id)
    if ticket_id is None:
        raise HTTPException(404)
    return {"ticketId": ticket_id}