import { useState, type FormEvent } from 'react'
import { api, type User } from './api'

type Props = { me: User; onChanged: (me: User) => void }

export default function Password({ me, onChanged }: Props) {
  const [currentPassword, setCurrent] = useState('')
  const [newPassword, setNew] = useState('')
  const [repeat, setRepeat] = useState('')
  const [message, setMessage] = useState('')
  const [error, setError] = useState('')

  async function save(event: FormEvent) {
    event.preventDefault()
    setMessage('')
    setError('')
    if (newPassword !== repeat) return setError('The two new passwords are different.')
    try {
      const updated = await api<User>('POST', '/api/auth/password', { currentPassword, newPassword })
      setCurrent('')
      setNew('')
      setRepeat('')
      setMessage('Password changed. Your other devices were signed out.')
      onChanged(updated)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  return (
    <section className="card narrow">
      <h1>{me.mustChangePassword ? 'Choose your own password' : 'Change password'}</h1>
      {me.mustChangePassword && <p className="muted">An admin set your current password. Pick one only you know to continue.</p>}
      <form className="editor" onSubmit={save}>
        <label>Current password<input type="password" autoComplete="current-password" required value={currentPassword} onChange={e => setCurrent(e.target.value)} /></label>
        <label>New password (12 characters or more)<input type="password" autoComplete="new-password" minLength={12} maxLength={100} required value={newPassword} onChange={e => setNew(e.target.value)} /></label>
        <label>New password again<input type="password" autoComplete="new-password" required value={repeat} onChange={e => setRepeat(e.target.value)} /></label>
        {error && <p className="error" role="alert">{error}</p>}
        {message && <p role="status">{message}</p>}
        <button className="primary">Save password</button>
      </form>
    </section>
  )
}
