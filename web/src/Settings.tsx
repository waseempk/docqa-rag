import { useEffect, useState, type FormEvent } from 'react'
import { api, type AiConnection, type AiModel, type AiModelOption, type AiSettings } from './api'
import Dialog, { type DialogRequest } from './Dialog'
import DialogForm from './DialogForm'
import { usd } from './format'

const titles: Record<string, string> = { OpenAI: 'OpenAI', Anthropic: 'Anthropic (Claude)', Local: 'Local or other OpenAI-compatible server' }

function statusOf(c: AiConnection) {
  if (!c.isReady) return 'Not set up'
  if (c.provider === 'Local') return `${c.endpoint}${c.hasKey ? ', with a key' : ''}`
  return `${c.keyFromServer ? "Key from the server's .env file" : 'Key saved'}${c.keyHint ? `, ends in ${c.keyHint}` : ''}`
}

export default function Settings() {
  const [settings, setSettings] = useState<AiSettings | null>(null)
  const [editing, setEditing] = useState<AiConnection | null>(null)
  const [dialog, setDialog] = useState<DialogRequest | null>(null)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('') // here, because the form starts again after saving

  const load = () => api<AiSettings>('GET', '/api/admin/ai').then(s => { setSettings(s); setError('') }, e => setError(e.message))
  useEffect(() => { load() }, [])

  const refreshing = settings?.documentsToRefresh ?? 0
  useEffect(() => {
    if (refreshing === 0) return
    const timer = setInterval(load, 3000)
    return () => clearInterval(timer)
  }, [refreshing])

  if (!settings) return error ? <p className="error" role="alert">{error}</p> : null

  const remove = (c: AiConnection) => setDialog({
    title: c.provider === 'Local' ? 'Remove the local server?' : `Remove the ${c.provider} key?`,
    text: c.provider === 'Local' ? 'Its address and key are deleted here. The server itself is not touched.' : 'It is deleted from DocQa. To make it useless everywhere, also revoke it at the provider.',
    action: 'Remove',
    danger: true,
    onConfirm: async () => { await api('DELETE', `/api/admin/ai/connections/${c.provider}`); await load() },
  })

  return (
    <>
      <section className="card">
        <h1>Settings</h1>
        <h2 className="section-title">AI providers</h2>
        <p className="muted">Keys are stored encrypted and are never shown again.</p>
        <ul className="users">
          {settings.connections.map(c => (
            <li key={c.provider}>
              <div className="name"><strong>{titles[c.provider] ?? c.provider}</strong><span className="muted">{statusOf(c)}</span></div>
              {c.inUse && <div className="tags"><span className="tag">In use</span></div>}
              <button onClick={() => setEditing(c)}>{c.provider === 'Local' ? (c.isReady ? 'Change' : 'Set up') : c.isReady ? 'Change key' : 'Add key'}</button>
              {c.isReady && !c.keyFromServer && <button onClick={() => remove(c)}>Remove</button>}
            </li>
          ))}
        </ul>
        {error && <p className="error" role="alert">{error}</p>}
      </section>

      <Models key={JSON.stringify([settings.chat, settings.embeddings, settings.connections])} settings={settings} notice={notice} onSaved={async () => { await load(); setNotice('Saved.') }} onChange={() => setNotice('')} ask={setDialog} />

      {editing && <ConnectionDialog connection={editing} onSaved={load} onClose={() => setEditing(null)} />}
      {dialog && <Dialog request={dialog} onClose={() => setDialog(null)} />}
    </>
  )
}

function ConnectionDialog({ connection, onSaved, onClose }: { connection: AiConnection; onSaved: () => Promise<void>; onClose: () => void }) {
  const local = connection.provider === 'Local'
  const [apiKey, setApiKey] = useState('')
  const [endpoint, setEndpoint] = useState(connection.endpoint ?? '')

  async function save() {
    await api('PUT', `/api/admin/ai/connections/${connection.provider}`, { apiKey: apiKey || null, endpoint: local ? endpoint : null })
    await onSaved()
  }

  return (
    <DialogForm title={titles[connection.provider] ?? connection.provider} action="Check and save" ready={local ? !!endpoint.trim() : !!apiKey.trim()} onSubmit={save} onClose={onClose}>
      {local && <>
        <label>Address<input type="url" required autoFocus maxLength={300} placeholder="http://host.docker.internal:11434/v1" value={endpoint} onChange={e => setEndpoint(e.target.value)} /></label>
        <p className="muted">When DocQa runs in Docker, this computer is called host.docker.internal, not localhost. Ollama uses port 11434 and LM Studio port 1234.</p>
      </>}
      <label>
        {local ? `API key (${connection.hasKey ? 'leave empty to keep it' : 'only if the server asks for one'})` : 'API key'}
        <input type="password" autoComplete="off" autoFocus={!local} maxLength={500} value={apiKey} onChange={e => setApiKey(e.target.value)} />
      </label>
    </DialogForm>
  )
}

function Models({ settings, notice, onSaved, onChange, ask }: { settings: AiSettings; notice: string; onSaved: () => Promise<void>; onChange: () => void; ask: (request: DialogRequest) => void }) {
  const [chat, setChat] = useState<Draft>(() => draftOf(settings.chat))
  const [embeddings, setEmbeddings] = useState<Draft>(() => draftOf(settings.embeddings))
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  const searchChanged = embeddings.provider !== settings.embeddings.provider || embeddings.model.trim() !== settings.embeddings.model

  async function save() {
    await api('PUT', '/api/admin/ai/models', { chat: modelOf(chat), embeddings: modelOf(embeddings) })
    await onSaved()
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError('')
    onChange()
    if (searchChanged) {
      ask({
        title: 'Change the search model?',
        text: 'Every document has to be prepared again with the new model, which uses tokens. Until a document is done, chats can\'t find anything in it. This starts at once and usually takes a few seconds per document.',
        action: 'Change',
        onConfirm: save,
      })
      return
    }
    setBusy(true)
    try {
      await save()
    } catch (e) {
      setError((e as Error).message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="card">
      <h2>Models</h2>
      <p className="muted">A new model is tried out before it is saved. The list shows list prices in US dollars per million tokens. The dashboard uses the prices in the boxes, which you can change.</p>
      <form className="models" onSubmit={submit}>
        <ModelFields title="Answers" help="Writes the answers and describes figures in documents." connections={settings.connections} draft={chat} onChange={setChat} />
        <ModelFields title="Search" help="Finds the passages for a question. Anthropic has no models for this." embeddings
          connections={settings.connections.filter(c => c.hasEmbeddings)} draft={embeddings} onChange={setEmbeddings} />
        {settings.documentsToRefresh > 0 && <p role="status">Preparing {settings.documentsToRefresh} {settings.documentsToRefresh === 1 ? 'document' : 'documents'} for the new search model…</p>}
        {error && <p className="error" role="alert">{error}</p>}
        {notice && !error && <p role="status">{notice}</p>}
        <div className="actions"><button className="primary" disabled={busy}>{busy ? 'Checking…' : 'Save models'}</button></div>
      </form>
    </section>
  )
}

// Prices are text while they are being typed.
type Draft = { provider: string; model: string; priceIn: string; priceOut: string }
const draftOf = (m: AiModel): Draft => ({ provider: m.provider, model: m.model, priceIn: String(m.priceIn), priceOut: String(m.priceOut) })
const modelOf = (d: Draft): AiModel => ({ provider: d.provider, model: d.model.trim(), priceIn: Number(d.priceIn), priceOut: Number(d.priceOut || 0) })

type FieldsProps = { title: string; help: string; embeddings?: boolean; connections: AiConnection[]; draft: Draft; onChange: (draft: Draft) => void }

function costOf(o: AiModelOption, embeddings: boolean) {
  if (o.priceIn === null) return 'price not known'
  if (o.priceIn === 0 && !o.priceOut) return 'no cost'
  return embeddings ? usd(o.priceIn) : `${usd(o.priceIn)} in, ${usd(o.priceOut ?? 0)} out`
}

function ModelFields({ title, help, embeddings = false, connections, draft, onChange }: FieldsProps) {
  // The models of each provider, or the reason why they could not be loaded.
  const [lists, setLists] = useState<Record<string, AiModelOption[] | string>>({})

  useEffect(() => {
    let current = true
    for (const { provider } of connections) {
      const show = (list: AiModelOption[] | string) => { if (current) setLists(old => ({ ...old, [provider]: list })) }
      api<AiModelOption[]>('GET', `/api/admin/ai/connections/${provider}/models?embeddings=${embeddings}`).then(show, e => show(e.message))
    }
    return () => { current = false }
  }, []) // the form starts again when a connection changes

  function choose(value: string) {
    const [provider, model] = JSON.parse(value) as [string, string]
    const list = lists[provider]
    const option = Array.isArray(list) ? list.find(o => o.id === model) : undefined
    // An unknown price stays empty, so that the price of the old model isn't used by mistake.
    onChange({ provider, model, priceIn: String(option?.priceIn ?? ''), priceOut: String(option?.priceOut ?? '') })
  }

  function optionsOf(c: AiConnection) {
    const list = lists[c.provider]
    const models = Array.isArray(list) ? list : []
    // The chosen model is always there, even while the list is loading or when the provider has dropped it.
    const missing = draft.provider === c.provider && !models.some(o => o.id === draft.model)
    return <>
      {missing && <option value={JSON.stringify([c.provider, draft.model])}>{draft.model}</option>}
      {models.map(o => <option key={o.id} value={JSON.stringify([c.provider, o.id])} disabled={!c.isReady}>{o.id} ({costOf(o, embeddings)})</option>)}
      {models.length === 0 && !missing && <option disabled>{list === undefined ? 'Loading…' : typeof list === 'string' ? 'Could not be loaded' : 'No models'}</option>}
    </>
  }

  const problems = connections.filter(c => typeof lists[c.provider] === 'string')

  return (
    <fieldset>
      <legend>{title}</legend>
      <p className="muted">{help}</p>
      <div className="fields">
        <label>Model
          <select required value={JSON.stringify([draft.provider, draft.model])} onChange={e => choose(e.target.value)}>
            {connections.map(c => (
              <optgroup key={c.provider} label={`${titles[c.provider] ?? c.provider}${c.isReady ? '' : c.provider === 'Local' ? ': set it up above to use it' : ': add a key above to use these'}`}>
                {optionsOf(c)}
              </optgroup>
            ))}
          </select>
        </label>
        <label>{embeddings ? 'Price' : 'Price in'}<input type="number" required min={0} max={10000} step="any" value={draft.priceIn} onChange={e => onChange({ ...draft, priceIn: e.target.value })} /></label>
        {!embeddings && <label>Price out<input type="number" required min={0} max={10000} step="any" value={draft.priceOut} onChange={e => onChange({ ...draft, priceOut: e.target.value })} /></label>}
      </div>
      {draft.priceIn === '' && <p className="muted">DocQa has no list price for this model. Enter it from the provider's price page.</p>}
      {problems.map(c => <p key={c.provider} className="error">{titles[c.provider]}: the models could not be loaded. {lists[c.provider] as string}</p>)}
    </fieldset>
  )
}
