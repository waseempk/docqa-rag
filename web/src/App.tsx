import { useEffect, useState } from 'react'
import { api, type User } from './api'
import Chats from './Chats'
import Dashboard from './Dashboard'
import Documents from './Documents'
import Login from './Login'
import Logo from './Logo'
import Menu from './Menu'
import Password from './Password'
import Settings from './Settings'
import Users from './Users'

export default function App() {
  // undefined: still checking. null: signed out.
  const [me, setMe] = useState<User | null | undefined>(undefined)
  const [chosen, setPage] = useState<'chats' | 'documents' | 'users' | 'dashboard' | 'settings' | 'password' | null>(null)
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
    setPage(null)
    setMe(null)
  }

  const page = chosen ?? (me.isAdmin ? 'dashboard' : 'chats') // the first page after signing in
  const canCreate = me.canCreateChats || me.isAdmin
  const nextTheme = theme === 'light' ? 'dark' : 'light'

  // Hiding a link is only convenience. The server checks permissions on every request.
  return (
    <div className="shell">
      <header className="topbar">
        <strong className="brand"><Logo />DocQa</strong>
        <nav>
          {!me.mustChangePassword && <>
            {me.isAdmin && <button className="tab" aria-current={page === 'dashboard' ? 'page' : undefined} onClick={() => setPage('dashboard')}>Dashboard</button>}
            <button className="tab" aria-current={page === 'chats' ? 'page' : undefined} onClick={() => setPage('chats')}>Chats</button>
            {canCreate && <button className="tab" aria-current={page === 'documents' ? 'page' : undefined} onClick={() => setPage('documents')}>Documents</button>}
            {me.isAdmin && <button className="tab" aria-current={page === 'users' ? 'page' : undefined} onClick={() => setPage('users')}>Users</button>}
            {me.isAdmin && <button className="tab" aria-current={page === 'settings' ? 'page' : undefined} onClick={() => setPage('settings')}>Settings</button>}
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
        ) : page === 'dashboard' && me.isAdmin ? (
          <Dashboard />
        ) : page === 'settings' && me.isAdmin ? (
          <Settings />
        ) : page === 'documents' && canCreate ? (
          <Documents />
        ) : (
          <Chats me={me} />
        )}
      </main>
    </div>
  )
}
