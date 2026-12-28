import { useCallback, useEffect, useState } from 'react'
import { api, type LibraryDoc } from './api'
import Dialog, { type DialogRequest } from './Dialog'
import { DocumentItem, DropZone, sizeOf, uploadAll } from './DocumentParts'

const usedIn = (d: LibraryDoc) => d.chatCount === 0 ? 'not used in a chat' : `used in ${d.chatCount} ${d.chatCount === 1 ? 'chat' : 'chats'}`

/** The shared repository. */
export default function Documents() {
  const [documents, setDocuments] = useState<LibraryDoc[] | null>(null)
  const [search, setSearch] = useState('')
  const [dialog, setDialog] = useState<DialogRequest | null>(null)
  const [error, setError] = useState('')

  const load = useCallback(() => api<LibraryDoc[]>('GET', '/api/documents').then(setDocuments, e => setError(e.message)), [])
  useEffect(() => { load() }, [load])

  // While something is being read, ask again every two seconds.
  const pending = documents?.some(d => d.status === 'Pending')
  useEffect(() => {
    if (!pending) return
    const timer = setInterval(load, 2000)
    return () => clearInterval(timer)
  }, [pending, load])

  async function upload(files: File[]) {
    setError('')
    await uploadAll('/api/documents', files).catch(e => setError(e.message))
    await load()
  }

  async function remove(d: LibraryDoc) {
    setError('')
    try {
      // Asked now, because someone may have added it to another chat since the list was loaded.
      const chats = await api<string[]>('GET', `/api/documents/${d.id}/chats`)
      setDialog({
        title: `Delete "${d.fileName}"?`,
        text: chats.length === 0
          ? "No chat uses it. It is deleted from the repository. This can't be undone."
          : `It is deleted from the repository and removed from ${chats.length === 1 ? 'the chat that uses it' : `the ${chats.length} chats that use it`}. This can't be undone.`,
        list: chats.length > 0 ? chats : undefined,
        action: chats.length === 0 ? 'Delete' : 'Delete everywhere',
        danger: true,
        onConfirm: async () => {
          await api('DELETE', `/api/documents/${d.id}`)
          await load()
        },
      })
    } catch (e) {
      setError((e as Error).message)
      await load()
    }
  }

  const shown = documents?.filter(d => d.fileName.toLowerCase().includes(search.trim().toLowerCase())) ?? []

  return (
    <section className="card">
      <h1>Documents</h1>
      <p className="muted">Every document in one place. Everyone who can create chats can see this list and use any document in their chats.</p>
      <DropZone onFiles={upload} />
      {error && <p className="error" role="alert">{error}</p>}
      {dialog && <Dialog request={dialog} onClose={() => setDialog(null)} />}
      {documents && documents.length > 0 && (
        <input className="search" type="search" aria-label="Search documents" placeholder="Search by file name" value={search} onChange={e => setSearch(e.target.value)} />
      )}
      <ul className="users">
        {shown.map(d => (
          <DocumentItem key={d.id} doc={d} detail={`${sizeOf(d)}, uploaded by ${d.uploadedBy}, ${usedIn(d)}`}>
            {d.canDelete && <button onClick={() => remove(d)}>Delete</button>}
          </DocumentItem>
        ))}
      </ul>
      {documents && shown.length === 0 && <p className="muted">{documents.length === 0 ? 'No documents yet. Add the first one above.' : 'No file name matches.'}</p>}
    </section>
  )
}
