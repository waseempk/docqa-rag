import { useEffect, useMemo, useRef, useState } from 'react'
import { api, type Usage, type UsageRow } from './api'
import { compact, count, usd } from './format'
import LineChart, { type Series } from './LineChart'

const presets = [
  { name: 'Today', days: 1 },
  { name: 'Last 7 days', days: 7 },
  { name: 'Last 30 days', days: 30 },
  { name: 'Last 90 days', days: 90 },
]
const colors = ['var(--s1)', 'var(--s2)', 'var(--s3)', 'var(--s4)', 'var(--s5)']
const other = '(other)'

const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
const today = () => iso(new Date())
function daysBefore(day: string, days: number) {
  const d = new Date(day + 'T12:00') // noon, so a change to summer time can't move it to another day
  d.setDate(d.getDate() - days)
  return iso(d)
}
const dayLabel = (day: string) => new Date(day + 'T12:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' })

type Total = { calls: number; input: number; output: number; cost: number }
function sum(rows: UsageRow[]): Total {
  return rows.reduce((t, r) => ({ calls: t.calls + r.calls, input: t.input + r.inputTokens, output: t.output + r.outputTokens, cost: t.cost + r.costUsd }),
    { calls: 0, input: 0, output: 0, cost: 0 })
}
function groupBy(rows: UsageRow[], key: (r: UsageRow) => string): Map<string, UsageRow[]> {
  const groups = new Map<string, UsageRow[]>()
  for (const r of rows) groups.set(key(r), [...(groups.get(key(r)) ?? []), r])
  return groups
}

export default function Dashboard() {
  const [range, setRange] = useState(() => ({ from: daysBefore(today(), 29), to: today() }))
  const [shown, setShown] = useState<{ usage: Usage; from: string; to: string } | null>(null)
  const [busy, setBusy] = useState(true)
  const [error, setError] = useState('')
  const chosen = useRef(new Map<string, string>()) // a chat keeps its colour when the period changes

  useEffect(() => {
    let current = true
    setBusy(true)
    const timeZone = Intl.DateTimeFormat().resolvedOptions().timeZone
    api<Usage>('GET', `/api/admin/usage?from=${range.from}&to=${range.to}&timeZone=${encodeURIComponent(timeZone)}`)
      .then(usage => { if (current) { setShown({ usage, ...range }); setError('') } })
      .catch(e => { if (current) setError(e.message) })
      .finally(() => { if (current) setBusy(false) })
    return () => { current = false }
  }, [range])

  const view = useMemo(() => {
    if (!shown) return null
    const { usage, from, to } = shown

    let buckets: string[] = []
    if (usage.hourly) {
      const hours = from === today() ? new Date().getHours() + 1 : 24 // nothing is known about the rest of today
      buckets = Array.from({ length: hours }, (_, h) => `${from}T${String(h).padStart(2, '0')}`)
    } else {
      for (let day = to; day >= from; day = daysBefore(day, 1)) buckets.unshift(`${day}T00`)
    }
    const label = (bucket: string) => usage.hourly ? `${bucket.slice(11)}:00` : dayLabel(bucket.slice(0, 10))

    const chats = [...groupBy(usage.rows, r => r.key)]
      .map(([key, rows]) => ({ key, name: usage.names[key], rows, ...sum(rows) }))
      .sort((a, b) => b.cost - a.cost || b.input + b.output - a.input - a.output)

    const top = chats.slice(0, colors.length)
    const taken = new Set(top.map(c => chosen.current.get(c.key)))
    for (const c of top) {
      if (!chosen.current.has(c.key)) {
        const color = colors.find(x => !taken.has(x))!
        chosen.current.set(c.key, color)
        taken.add(color)
      }
    }
    // Two chats that were never shown together can have the same colour. The later one gets a free one.
    const used = new Set<string>()
    for (const c of top) {
      let color = chosen.current.get(c.key)!
      if (used.has(color)) {
        color = colors.find(x => !taken.has(x)) ?? colors.find(x => !used.has(x))!
        chosen.current.set(c.key, color)
        taken.add(color)
      }
      used.add(color)
    }

    const lines = top.map(c => ({ key: c.key, name: c.name, color: chosen.current.get(c.key)!, rows: c.rows }))
    const rest = chats.slice(colors.length)
    if (rest.length > 0) lines.push({ key: other, name: `Other (${rest.length})`, color: 'var(--muted)', rows: rest.flatMap(c => c.rows) })

    const seriesOf = (value: (r: UsageRow) => number): Series[] => lines.map(({ rows, ...line }) => {
      const byBucket = new Map<string, number>()
      for (const r of rows) byBucket.set(r.bucket, (byBucket.get(r.bucket) ?? 0) + value(r))
      return { ...line, values: buckets.map(b => byBucket.get(b) ?? 0) }
    })

    const details = [...groupBy(usage.rows, r => `${r.bucket} ${r.key}`).values()]
      .map(rows => ({ bucket: rows[0].bucket, name: usage.names[rows[0].key], ...sum(rows) }))
      .sort((a, b) => b.bucket.localeCompare(a.bucket) || b.cost - a.cost)

    return {
      chats, details, label, labels: buckets.map(label), lines,
      total: sum(usage.rows),
      tokens: seriesOf(r => r.inputTokens + r.outputTokens),
      cost: seriesOf(r => r.costUsd),
      models: [...groupBy(usage.rows, r => `${r.provider} ${r.model}`)]
        .map(([key, rows]) => ({ key, provider: rows[0].provider, model: rows[0].model, ...sum(rows) })).sort((a, b) => b.cost - a.cost),
      per: usage.hourly ? 'hour' : 'day',
    }
  }, [shown])

  return (
    <div className="dashboard">
      <h1>Dashboard</h1>
      <div className="filters">
        <div className="presets" role="group" aria-label="Period">
          {presets.map(p => {
            const from = daysBefore(today(), p.days - 1)
            return <button key={p.name} aria-pressed={range.from === from && range.to === today()} onClick={() => setRange({ from, to: today() })}>{p.name}</button>
          })}
        </div>
        <label>From<input type="date" required value={range.from} max={range.to} onChange={e => e.target.value && setRange({ from: e.target.value, to: e.target.value > range.to ? e.target.value : range.to })} /></label>
        <label>To<input type="date" required value={range.to} min={range.from} max={today()} onChange={e => e.target.value && setRange({ from: e.target.value < range.from ? e.target.value : range.from, to: e.target.value })} /></label>
      </div>
      {error && <p className="error" role="alert">{error}</p>}

      {view && shown && (
        <div className={busy ? 'results busy' : 'results'} aria-busy={busy}>
          <dl className="tiles">
            <div><dt>Approximate cost</dt><dd>{usd(view.total.cost)}</dd></div>
            <div><dt>Tokens in</dt><dd title={count(view.total.input)}>{compact(view.total.input)}</dd></div>
            <div><dt>Tokens out</dt><dd title={count(view.total.output)}>{compact(view.total.output)}</dd></div>
            <div><dt>AI calls</dt><dd>{compact(view.total.calls)}</dd></div>
          </dl>

          {view.chats.length === 0 ? (
            <section className="card"><p className="muted">{shown.usage.since
              ? `No AI calls in this period. The first one was recorded on ${new Date(shown.usage.since).toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric' })}.`
              : 'No AI calls yet. Ask a question in a chat, and it appears here.'}</p></section>
          ) : <>
            <section className="card">
              <ul className="legend">
                {view.lines.map(l => <li key={l.key}><i style={{ background: l.color }} />{l.name}</li>)}
              </ul>
              <LineChart title={`Tokens per ${view.per}`} labels={view.labels} series={view.tokens} format={compact} />
              <LineChart title={`Approximate cost per ${view.per}, in US dollars`} labels={view.labels} series={view.cost} format={usd} />
            </section>

            <section className="card">
              <h2>By chat</h2>
              <UsageTable first="Chat" rows={view.chats.map(c => ({ ...c, cell: c.name }))} />
              <details>
                <summary>Every {view.per}</summary>
                <UsageTable first={view.per === 'day' ? 'Day' : 'Hour'} second="Chat"
                  rows={view.details.map(d => ({ ...d, key: `${d.bucket} ${d.name}`, cell: view.label(d.bucket), cell2: d.name }))} />
              </details>
            </section>

            <section className="card">
              <h2>By model</h2>
              <UsageTable first="Model" rows={view.models.map(m => ({ ...m, cell: `${m.model} (${m.provider})` }))} />
            </section>
          </>}
          <p className="muted note">
            Cost is tokens times the prices on the Settings page at the time of each call, so your provider's bill can differ a little.
          </p>
        </div>
      )}
    </div>
  )
}

function UsageTable({ first, second, rows }: { first: string; second?: string; rows: (Total & { key: string; cell: string; cell2?: string })[] }) {
  return (
    <div className="table-scroll">
      <table className="figures-table">
        <thead><tr><th>{first}</th>{second && <th>{second}</th>}<th>Calls</th><th>Tokens in</th><th>Tokens out</th><th>Cost</th></tr></thead>
        <tbody>
          {rows.map((r, i) => (
            <tr key={`${r.key} ${i}`}><th scope="row">{r.cell}</th>{second && <th>{r.cell2}</th>}<td>{count(r.calls)}</td><td>{count(r.input)}</td><td>{count(r.output)}</td><td>{usd(r.cost)}</td></tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}
