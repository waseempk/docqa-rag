import { useEffect, useState } from 'react'
import { api, type User } from './api'
import Login from './Login'
import Users from './Users'

export default function App() {
  // undefined: still checking. null: signed out.
  const [me, setMe] = useState<User | null | undefined>(undefined)
  const [page, setPage] = useState<'chats' | 'users'>('chats')

  useEffect(() => {
    api<User>('GET', '/api/auth/me').then(setMe, () => setMe(null))
  }, [])

  if (me === undefined) return null
  if (me === null) return <Login onSignedIn={setMe} />

  async function signOut() {
    await api('POST', '/api/auth/logout').catch(() => {})
    setPage('chats')
    setMe(null)
  }

  // Hiding a link is only convenience. The server checks permissions on every request.
  return (
    <>
      <header className="topbar">
        <strong>DocQa</strong>
        <nav>
          <button className={page === 'chats' ? 'link active' : 'link'} onClick={() => setPage('chats')}>Chats</button>
          {me.isAdmin && (
            <button className={page === 'users' ? 'link active' : 'link'} onClick={() => setPage('users')}>Users</button>
          )}
        </nav>
        <span className="who">{me.displayName}</span>
        <button onClick={signOut}>Sign out</button>
      </header>
      <main>
        {page === 'users' && me.isAdmin ? (
          <Users me={me} />
        ) : (
          <section className="card">
            <h1>Chats</h1>
            <p className="muted">Chats and document upload arrive in the next phase.</p>
            <p>You can {me.canCreateChats ? 'create chats and ask questions.' : 'ask questions in chats you are added to.'}</p>
          </section>
        )}
      </main>
    </>
  )
}
