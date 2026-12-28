import { useState } from 'react'
import DialogForm from './DialogForm'

export type NewUserFields = { email: string; displayName: string; password: string }

/** Creates a user from inside a chat. */
export default function NewUser({ onCreate, onClose }: { onCreate: (user: NewUserFields) => Promise<unknown>; onClose: () => void }) {
  const [user, setUser] = useState<NewUserFields>({ email: '', displayName: '', password: '' })
  const set = (change: Partial<NewUserFields>) => setUser(now => ({ ...now, ...change }))

  return (
    <DialogForm title="New user" action="Create and add" onSubmit={() => onCreate(user)} onClose={onClose}>
      <p className="muted">They join this chat and the list of users, so they can be added to other chats too. They can only ask questions. An admin can allow more.</p>
      <label>Name<input autoFocus required maxLength={100} value={user.displayName} onChange={e => set({ displayName: e.target.value })} /></label>
      <label>Email<input type="email" autoComplete="off" required maxLength={256} value={user.email} onChange={e => set({ email: e.target.value })} /></label>
      <label>First password (12 characters or more)<input type="password" autoComplete="new-password" required minLength={12} maxLength={100} value={user.password} onChange={e => set({ password: e.target.value })} /></label>
      <p className="muted">Give them this password yourself. They choose their own when they first sign in.</p>
    </DialogForm>
  )
}
