import ReactMarkdown from 'react-markdown'

// Renders AI-generated Markdown (headings, **bold**, lists, paragraphs) with
// light Tailwind styling. Intentionally inherits text color/size/alignment from
// the parent so it works both in the report card and the mediator chat bubble.
// onWikiLink: optional handler for internal `#wiki=<id>` links (the graph view
// pre-encodes [[wikilinks]] into that form); regular links keep opening in a
// new tab.
export default function Markdown({ children, onWikiLink }: {
  children: string
  onWikiLink?: (id: string) => void
}) {
  return (
    <ReactMarkdown
      components={{
        p: ({ children }) => <p className="mb-2 last:mb-0">{children}</p>,
        strong: ({ children }) => <strong className="font-semibold">{children}</strong>,
        em: ({ children }) => <em className="italic">{children}</em>,
        h1: ({ children }) => <h3 className="font-semibold text-base mt-3 mb-1 first:mt-0">{children}</h3>,
        h2: ({ children }) => <h3 className="font-semibold text-base mt-3 mb-1 first:mt-0">{children}</h3>,
        h3: ({ children }) => <h3 className="font-semibold mt-3 mb-1 first:mt-0">{children}</h3>,
        ul: ({ children }) => <ul className="list-disc pl-5 space-y-1 mb-2">{children}</ul>,
        ol: ({ children }) => <ol className="list-decimal pl-5 space-y-1 mb-2">{children}</ol>,
        li: ({ children }) => <li>{children}</li>,
        a: ({ children, href }) => {
          if (onWikiLink && href?.startsWith('#wiki=')) {
            const target = decodeURIComponent(href.slice('#wiki='.length))
            return (
              <a
                href={href}
                className="underline"
                onClick={e => { e.preventDefault(); onWikiLink(target) }}
              >
                {children}
              </a>
            )
          }
          return (
            <a href={href} className="underline" target="_blank" rel="noopener noreferrer">{children}</a>
          )
        },
      }}
    >
      {children}
    </ReactMarkdown>
  )
}
