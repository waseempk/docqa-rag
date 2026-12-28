import { type ChangeEvent, type DragEvent, type ReactNode } from 'react'
import { api, type Doc } from './api'

/** Uploads the files one by one. Stops at the first one that is refused. */
export async function uploadAll(url: string, files: File[]) {
  for (const file of files) {
    const form = new FormData()
    form.append('file', file)
    await api('POST', url, form)
  }
}

export function DropZone({ onFiles }: { onFiles: (files: File[]) => void }) {
  function choose(event: ChangeEvent<HTMLInputElement>) {
    onFiles(Array.from(event.target.files ?? []))
    event.target.value = '' // so the same file can be chosen again
  }

  function drop(event: DragEvent) {
    event.preventDefault()
    onFiles(Array.from(event.dataTransfer.files))
  }

  return (
    <label className="drop" onDragOver={e => e.preventDefault()} onDrop={drop}>
      <strong>Drop files here, or click to choose</strong>
      <span className="muted">PDF, Word, TXT or MD, up to 10 MB each. Pictures and charts in PDF and Word files are read too.</span>
      <input type="file" multiple accept=".pdf,.docx,.txt,.md" onChange={choose} />
    </label>
  )
}

export const sizeOf = (d: Doc) =>
  `${Math.max(1, Math.round(d.size / 1024))} KB${d.figureCount > 0 ? `, ${d.figureCount} ${d.figureCount === 1 ? 'figure' : 'figures'}` : ''}`

/** One document in a list, with its own buttons as children. */
export function DocumentItem({ doc, detail, children }: { doc: Doc; detail: string; children?: ReactNode }) {
  return (
    <li>
      <div className="name">{doc.fileName}<span className="muted">{detail}</span></div>
      <span className={doc.status === 'Failed' ? 'tag off' : 'tag'}>
        {doc.status === 'Ready' ? 'Ready' : doc.status === 'Pending' ? 'Reading the file…' : `Failed: ${doc.error}`}
      </span>
      {children}
    </li>
  )
}
