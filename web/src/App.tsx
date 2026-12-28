import { useEffect, useState } from 'react'
import { api, type User } from './api'
import Chats from './Chats'
import Login from './Login'
import ThemeToggle from './ThemeToggle'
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
      <div className="shell">
      <header className="topbar">
        <strong className="brand"><span className="logo" aria-hidden="true">D</span>DocQa</strong>
        <nav>
          <button className={page === 'chats' ? 'link active' : 'link'} onClick={() => setPage('chats')}>Chats</button>
          {me.isAdmin && (
            <button className={page === 'users' ? 'link active' : 'link'} onClick={() => setPage('users')}>Users</button>
          )}
        </nav>
        <ThemeToggle />
        <span className="who"><span className="avatar" aria-hidden="true">{me.displayName.charAt(0).toUpperCase()}</span>{me.displayName}</span>
        <button onClick={signOut}>Sign out</button>
      </header>
      <main className={page === 'chats' ? 'full' : ''}>
        {page === 'users' && me.isAdmin ? (
          <Users me={me} />
        ) : (
          <Chats me={me} />
        )}
      </main>
      </div>
    </>
  )
}
