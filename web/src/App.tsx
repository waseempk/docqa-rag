import { useEffect, useState } from 'react'
import { api, type User } from './api'
import Chats from './Chats'
import Login from './Login'
import Password from './Password'
import ThemeToggle from './ThemeToggle'
import Users from './Users'

export default function App() {
  // undefined: still checking. null: signed out.
  const [me, setMe] = useState<User | null | undefined>(undefined)
  const [page, setPage] = useState<'chats' | 'users' | 'password'>('chats')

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
          {!me.mustChangePassword && <>
          <button className={page === 'chats' ? 'link active' : 'link'} onClick={() => setPage('chats')}>Chats</button>
          {me.isAdmin && (
            <button className={page === 'users' ? 'link active' : 'link'} onClick={() => setPage('users')}>Users</button>
          )}
          </>}
        </nav>
        <ThemeToggle />
        <button className="link who" title="Change password" onClick={() => setPage('password')}>
          <span className="avatar" aria-hidden="true">{me.displayName.charAt(0).toUpperCase()}</span>{me.displayName}
        </button>
        <button onClick={signOut}>Sign out</button>
      </header>
      <main className={page === 'chats' && !me.mustChangePassword ? 'full' : ''}>
        {page === 'password' || me.mustChangePassword ? (
          <Password me={me} onChanged={setMe} />
        ) : page === 'users' && me.isAdmin ? (
          <Users me={me} />
        ) : (
          <Chats me={me} />
        )}
      </main>
      </div>
    </>
  )
}
