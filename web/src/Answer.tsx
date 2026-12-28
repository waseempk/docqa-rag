import Markdown from 'react-markdown'
import remarkGfm from 'remark-gfm'

type Node = { type: string; value?: string; tagName?: string; properties?: object; children?: Node[] }

/** Turns every [1] in the text into a <mark>, which is shown as a highlighted button below. */
function markCitations() {
  const walk = (node: Node) => {
    if (node.tagName === 'code') return
    node.children = node.children?.flatMap(child => {
      if (child.type !== 'text') { walk(child); return [child] }
      return child.value!.split(/(\[\d+\])/).filter(Boolean).map(part =>
        /^\[\d+\]$/.test(part)
          ? { type: 'element', tagName: 'mark', properties: {}, children: [{ type: 'text', value: part.slice(1, -1) }] }
          : { type: 'text', value: part })
    })
  }
  return walk
}

// Formats the model's Markdown. Raw HTML is never rendered, and links and images are removed,
// so text injected through a document can't make the browser contact another site.
export default function Answer({ text, onCite }: { text: string; onCite?: (n: number) => void }) {
  return (
    <div className="markdown">
      <Markdown
        remarkPlugins={[remarkGfm]}
        rehypePlugins={[markCitations as never]}
        disallowedElements={['a', 'img']}
        unwrapDisallowed
        components={{
          mark: ({ children }) => (
            <button type="button" className="cite" title={`Show source ${children}`} aria-label={`Source ${children}`} onClick={() => onCite?.(Number(children))}>{children}</button>
          ),
        }}
      >
        {text}
      </Markdown>
    </div>
  )
}
