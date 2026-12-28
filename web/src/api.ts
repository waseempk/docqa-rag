export type User = {
  id: string
  email: string
  displayName: string
  isAdmin: boolean
  canCreateChats: boolean
  isActive: boolean
}

export class ApiError extends Error {
  constructor(message: string, readonly status: number) {
    super(message)
  }
}

export async function api<T>(method: string, url: string, body?: unknown): Promise<T> {
  const response = await fetch(url, {
    method,
    // The server rejects changes without this header. Other websites can't add it.
    headers: { 'X-Requested-With': 'docqa', ...(body ? { 'Content-Type': 'application/json' } : {}) },
    body: body ? JSON.stringify(body) : undefined,
  })

  if (!response.ok) throw new ApiError(await errorText(response), response.status)

  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

async function errorText(response: Response): Promise<string> {
  if (response.status === 429) return 'Too many attempts. Wait a minute and try again.'
  const problem = await response.json().catch(() => null)
  const fieldErrors = problem?.errors ? Object.values(problem.errors).flat().join(' ') : ''
  return fieldErrors || problem?.detail || `Request failed (${response.status}).`
}
