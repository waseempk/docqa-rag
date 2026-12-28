import { useState } from 'react'
import type { Citation } from './api'

const place = (c: Citation) => (c.page != null ? `${c.fileName}, page ${c.page}` : c.fileName)

/** What an answer is based on: the figures it cites, shown, and the files and pages it cites, listed. */
export default function Evidence({ chatId, citations, active }: { chatId: string; citations: Citation[]; active: number | null }) {
  const figures = citations.filter(c => c.figureId)

  // One line per file and page, with every citation number that points there.
  const sources = new Map<string, Citation[]>()
  for (const c of citations) sources.set(place(c), [...(sources.get(place(c)) ?? []), c])

  return (
    <>
      {figures.length > 0 && (
        <div className="figures">
          {figures.map(c => <Figure key={c.n} citation={c} url={`/api/chats/${chatId}/figures/${c.figureId}`} active={active === c.n} />)}
        </div>
      )}
      <div className="sources">
        <h3>Sources</h3>
        <ul>
          {[...sources].map(([name, cited]) => (
            <li key={name} className={cited.some(c => c.n === active) ? 'active' : ''}>
              {cited.map(c => <span key={c.n} className="cite">{c.n}</span>)}
              <span>{name}</span>
            </li>
          ))}
        </ul>
      </div>
    </>
  )
}

function Figure({ citation, url, active }: { citation: Citation; url: string; active: boolean }) {
  const [large, setLarge] = useState(false)
  const [missing, setMissing] = useState(false)
  if (missing) return <p className="muted">The figure from {place(citation)} is gone because its document was deleted.</p>

  const alt = `Figure from ${place(citation)}`
  return (
    <figure className={active ? 'active' : ''}>
      <button type="button" onClick={() => setLarge(true)} aria-label={`Enlarge: ${alt}`}>
        <img src={url} alt={alt} onError={() => setMissing(true)} />
      </button>
      <figcaption><span className="cite">{citation.n}</span>{place(citation)}</figcaption>
      {large && (
        <dialog ref={d => { if (d && !d.open) d.showModal() }} onClose={() => setLarge(false)} onClick={e => e.currentTarget.close()}>
          <img src={url} alt={alt} />
          <form method="dialog"><button className="primary">Close</button></form>
        </dialog>
      )}
    </figure>
  )
}
