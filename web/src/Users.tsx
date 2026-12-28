import { useEffect, useState, type FormEvent } from 'react'
import AdminExtras from './AdminExtras'
import { api, type User } from './api'
import Dialog, { type DialogRequest } from './Dialog'

const blank = { email: '', displayName: '', password: '', isAdmin: false, canCreateChats: false, isActive: true }
type Form = typeof blank & { id?: string }

export default function Users({ me }: { me: User }) {
  const [users, setUsers] = useState<User[]>([])
  const [form, setForm] = useState<Form | null>(null)
  const [dialog, setDialog] = useState<DialogRequest | null>(null)
  const [error, setError] = useState('')
  const [version, setVersion] = useState(0)

  const load = () => api<User[]>('GET', '/api/admin/users').then(setUsers, e => setError(e.message))
  useEffect(() => { load() }, [])

  const set = (change: Partial<Form>) => setForm(current => ({ ...current!, ...change }))
  const open = (next: Form) => { setError(''); setForm(next) }

  async function setActive({ id, displayName, isAdmin, canCreateChats }: User, isActive: boolean) {
    await api('PUT', `/api/admin/users/${id}`, { displayName, isAdmin, canCreateChats, isActive, password: null })
    setForm(null) // it may hold the old state of this user
    await load()
    setVersion(v => v + 1)
  }

  async function disable(u: User) {
    setError('')
    try {
      const chats = await api<{ name: string; isOwner: boolean }[]>('GET', `/api/admin/users/${u.id}/chats`)
      const owns = chats.some(c => c.isOwner)
      setDialog({
        title: `Disable ${u.displayName}?`,
        text: `They are signed out at once and can't sign in${chats.length === 0 ? '. They are not in any chat.' : `, so they lose access to ${chats.length === 1 ? 'this chat' : `these ${chats.length} chats`}.`} Their documents and conversations are kept, and you can enable them again.${owns ? ' Nobody can manage the chats they own until you choose a new owner on this page.' : ''}`,
        list: chats.length > 0 ? chats.map(c => c.isOwner ? `${c.name} (owner)` : c.name) : undefined,
        action: 'Disable',
        danger: true,
        onConfirm: () => setActive(u, false),
      })
    } catch (e) {
      setError((e as Error).message)
    }
  }

  async function save(event: FormEvent) {
    event.preventDefault()
    setError('')
    const { id, email, password, displayName, isAdmin, canCreateChats, isActive } = form!
    const rest = { displayName, isAdmin, canCreateChats, isActive }
    try {
      if (id) await api('PUT', `/api/admin/users/${id}`, { ...rest, password: password || null })
      else await api('POST', '/api/admin/users', { ...rest, email, password })
      setForm(null)
      await load()
      setVersion(v => v + 1)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  return (
    <>
    <section className="card">
      <div className="row">
        <h1>Users</h1>
        <button className="primary" onClick={() => open({ ...blank })}>New user</button>
      </div>

      {form && (
        <form className="editor" onSubmit={save}>
          <h2>{form.id ? `Edit ${form.email}` : 'New user'}</h2>
          {!form.id && <label>Email<input type="email" required value={form.email} onChange={e => set({ email: e.target.value })} /></label>}
          <label>Name<input required maxLength={100} value={form.displayName} onChange={e => set({ displayName: e.target.value })} /></label>
          <label>
            {form.id ? 'New password (leave empty to keep)' : 'First password (12 characters or more, they choose their own next)'}
            <input type="password" autoComplete="new-password" minLength={12} required={!form.id} value={form.password} onChange={e => set({ password: e.target.value })} />
          </label>
          <label className="check"><input type="checkbox" checked={form.canCreateChats} onChange={e => set({ canCreateChats: e.target.checked })} />Can create chats</label>
          <label className="check"><input type="checkbox" checked={form.isAdmin} disabled={form.id === me.id} onChange={e => set({ isAdmin: e.target.checked })} />Administrator</label>
          <div className="actions">
            <button type="button" onClick={() => setForm(null)}>Cancel</button>
            <button className="primary">Save</button>
          </div>
        </form>
      )}

      {dialog && <Dialog request={dialog} onClose={() => setDialog(null)} />}
      {error && <p className="error" role="alert">{error}</p>}

      <ul className="users">
        {users.map(u => (
          <li key={u.id}>
            <div className="name"><strong>{u.displayName}</strong><span className="muted">{u.email}</span></div>
            <div className="tags">
              {!u.isActive && <span className="tag off">Disabled</span>}
              {u.isAdmin && <span className="tag">Admin</span>}
              <span className="tag">{u.canCreateChats ? 'Create chats' : 'Chat only'}</span>
            </div>
            <button onClick={() => open({ ...u, password: '' })}>Edit</button>
            {u.id !== me.id && <button onClick={() => u.isActive ? disable(u) : setActive(u, true).catch(e => setError(e.message))}>{u.isActive ? 'Disable' : 'Enable'}</button>}
          </li>
        ))}
      </ul>
    </section>
    <AdminExtras version={version} />
    </>
  )
}
