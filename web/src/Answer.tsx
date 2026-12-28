import Markdown from 'react-markdown'
import remarkGfm from 'remark-gfm'

// Formats the model's Markdown. Raw HTML is never rendered, and links and images are removed,
// so text injected through a document can't make the browser contact another site.
export default function Answer({ text }: { text: string }) {
  return (
    <div className="markdown">
      <Markdown remarkPlugins={[remarkGfm]} disallowedElements={['a', 'img']} unwrapDisallowed>
        {text}
      </Markdown>
    </div>
  )
}
