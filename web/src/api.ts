export type User = {
  id: string
  email: string
  displayName: string
  isAdmin: boolean
  canCreateChats: boolean
  isActive: boolean
  mustChangePassword: boolean
}

export class ApiError extends Error {
  constructor(message: string, readonly status: number) {
    super(message)
  }
}

export type Citation = { n: number; fileName: string; page?: number | null; figureId?: string | null }
export type Message = { fromUser: boolean; text: string; citations: Citation[] }

export type Conversation = { id: string; name: string }

/** Without a conversationId the question starts a new conversation, which comes back with the answer.
 *  Asks a question and calls onDelta as the answer arrives. The server sends one JSON object per line. */
export async function ask(chatId: string, conversationId: string | null, question: string, onDelta: (text: string) => void): Promise<{ answer: Message; conversation: Conversation }> {
  const response = await fetch(`/api/chats/${chatId}/ask`, {
    method: 'POST',
    headers: { 'X-Requested-With': 'docqa', 'Content-Type': 'application/json' },
    body: JSON.stringify({ question, conversationId }),
  })
  if (!response.ok) throw new ApiError(await errorText(response), response.status)

  const reader = response.body!.pipeThrough(new TextDecoderStream()).getReader()
  let buffer = ''
  for (;;) {
    const { value, done } = await reader.read()
    if (done) break
    buffer += value
    const lines = buffer.split('\n')
    buffer = lines.pop()! // the last piece may be half a line
    for (const line of lines) {
      const part = JSON.parse(line)
      if (part.error) throw new Error(part.error)
      if (part.delta) onDelta(part.delta)
      if (part.final !== undefined) {
        return { answer: { fromUser: false, text: part.final, citations: part.citations }, conversation: part.conversation }
      }
    }
  }
  throw new Error('The answer was cut off. Try again.')
}

export async function api<T>(method: string, url: string, body?: unknown): Promise<T> {
  const response = await fetch(url, {
    method,
    // The server rejects changes without this header. Other websites can't add it.
    // A file upload (FormData) sets its own content type.
    headers: { 'X-Requested-With': 'docqa', ...(body && !(body instanceof FormData) ? { 'Content-Type': 'application/json' } : {}) },
    body: body instanceof FormData ? body : body ? JSON.stringify(body) : undefined,
  })

  if (!response.ok) throw new ApiError(await errorText(response), response.status)

  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

async function errorText(response: Response): Promise<string> {
  const problem = await response.json().catch(() => null)
  if (response.status === 429) return problem?.detail ?? 'Too many attempts. Wait a minute and try again.'
  const fieldErrors = problem?.errors ? Object.values(problem.errors).flat().join(' ') : ''
  return fieldErrors || problem?.detail || `Request failed (${response.status}).`
}

export type ChatSummary = { id: string; name: string; isOwner: boolean }
export type Member = { id: string; email: string; displayName: string; isOwner: boolean; canOwn: boolean }
export type StrandedChat = { id: string; name: string; owner: string; members: Member[] }
export type AuditEntry = { at: string; actor: string; action: string; target: string }
export type Doc = { id: string; fileName: string; size: number; status: 'Pending' | 'Ready' | 'Failed'; error: string | null; figureCount: number }
/** A document in the shared repository. */
export type LibraryDoc = Doc & { uploadedBy: string; chatCount: number; canDelete: boolean }
export type Person = { id: string; email: string; displayName: string }
export type ChatDetails = {
  id: string
  name: string
  canManage: boolean
  documents: Doc[]
  members: Member[]
}
export type AiConnection = { provider: string; hasKey: boolean; keyHint: string | null; keyFromServer: boolean; endpoint: string | null; isReady: boolean; inUse: boolean; hasEmbeddings: boolean }
/** Prices are in US dollars per million tokens. */
export type AiModel = { provider: string; model: string; priceIn: number; priceOut: number }
export type AiSettings = { connections: AiConnection[]; chat: AiModel; embeddings: AiModel; documentsToRefresh: number }
export type AiModelOption = { id: string; priceIn: number | null; priceOut: number | null }
export type UsageRow = { bucket: string; key: string; provider: string; model: string; calls: number; inputTokens: number; outputTokens: number; costUsd: number }
export type Usage = { hourly: boolean; since: string | null; names: Record<string, string>; rows: UsageRow[] }
