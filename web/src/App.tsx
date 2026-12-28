import { useEffect, useState } from 'react'
import { api, type User } from './api'
import Chats from './Chats'
import Login from './Login'
import Menu from './Menu'
import Password from './Password'
import Users from './Users'

export default function App() {
  // undefined: still checking. null: signed out.
  const [me, setMe] = useState<User | null | undefined>(undefined)
  const [page, setPage] = useState<'chats' | 'users' | 'password'>('chats')
  const [theme, setTheme] = useState(() => document.documentElement.dataset.theme ?? 'light')

  useEffect(() => {
    api<User>('GET', '/api/auth/me').then(setMe, () => setMe(null))
  }, [])
  useEffect(() => {
    document.documentElement.dataset.theme = theme
    localStorage.setItem('theme', theme)
  }, [theme])

  if (me === undefined) return null
  if (me === null) return <Login onSignedIn={setMe} />

  async function signOut() {
    await api('POST', '/api/auth/logout').catch(() => {})
    setPage('chats')
    setMe(null)
  }

  const nextTheme = theme === 'light' ? 'dark' : 'light'

  // Hiding a link is only convenience. The server checks permissions on every request.
  return (
    <div className="shell">
      <header className="topbar">
        <strong className="brand"><span className="logo" aria-hidden="true">D</span>DocQa</strong>
        <nav>
          {!me.mustChangePassword && <>
            <button className="tab" aria-current={page === 'chats' ? 'page' : undefined} onClick={() => setPage('chats')}>Chats</button>
            {me.isAdmin && <button className="tab" aria-current={page === 'users' ? 'page' : undefined} onClick={() => setPage('users')}>Users</button>}
          </>}
        </nav>
        <Menu
          label="Your account"
          button={<><span className="avatar" aria-hidden="true">{me.displayName.charAt(0).toUpperCase()}</span><span className="who">{me.displayName}</span></>}
          header={<>Signed in as<br /><strong>{me.email}</strong></>}
          items={[
            { label: `Use the ${nextTheme} theme`, onSelect: () => setTheme(nextTheme) },
            { label: 'Change password', onSelect: () => setPage('password') },
            { label: 'Sign out', onSelect: signOut },
          ]}
        />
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
  )
}
