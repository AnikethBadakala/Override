import { useState, type ReactNode } from 'react';
import ReactMarkdown from 'react-markdown';
import remarkGfm from 'remark-gfm';
import rehypeSanitize, { defaultSchema } from 'rehype-sanitize';
import { Check, Copy, ImageOff } from 'lucide-react';
import { MermaidDiagram } from '../../components/workspace/MermaidDiagram';

const SAFE_URL_PROTOCOLS = ['http:', 'https:', 'mailto:'];

function isSafeLinkUrl(href?: string): string | undefined {
  if (!href) return undefined;
  const trimmed = href.trim();
  if (trimmed.startsWith('#') || trimmed.startsWith('/') || trimmed.startsWith('./') || trimmed.startsWith('../')) {
    return trimmed;
  }
  try {
    const parsed = new URL(trimmed);
    return SAFE_URL_PROTOCOLS.includes(parsed.protocol) ? trimmed : undefined;
  } catch {
    return undefined;
  }
}

function isSafeImageSrc(src?: string): string | undefined {
  if (!src) return undefined;
  const trimmed = src.trim();
  // Explicitly block SVG data URIs and script protocols
  if (/^data\s*:\s*image\/svg\+xml/i.test(trimmed)) return undefined;
  if (/^javascript\s*:/i.test(trimmed)) return undefined;
  // Allow safe raster data URIs (png/jpeg/gif/webp)
  if (/^data\s*:\s*image\/(png|jpeg|jpg|gif|webp);base64,/i.test(trimmed)) {
    return trimmed;
  }
  if (trimmed.startsWith('/') || trimmed.startsWith('./') || trimmed.startsWith('../')) {
    return trimmed;
  }
  try {
    const parsed = new URL(trimmed);
    return parsed.protocol === 'http:' || parsed.protocol === 'https:' ? trimmed : undefined;
  } catch {
    return undefined;
  }
}

const SANITIZE_SCHEMA = {
  ...defaultSchema,
  protocols: {
    ...defaultSchema.protocols,
    href: ['http', 'https', 'mailto'],
    src: ['http', 'https', 'data'],
  },
  tagNames: (defaultSchema.tagNames ?? []).filter(
    (tag) => tag !== 'script' && tag !== 'style' && tag !== 'iframe' && tag !== 'object' && tag !== 'embed',
  ),
};

function CodeBlockWithCopy({ language, code }: { language: string; code: string }) {
  const [copied, setCopied] = useState(false);

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(code);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1800);
    } catch {
      // ignore clipboard errors silently
    }
  };

  return (
    <div className="ref-code-block">
      <div className="ref-code-toolbar">
        <span className="ref-code-lang">{language || 'text'}</span>
        <button type="button" className="ref-code-copy-btn" onClick={() => void handleCopy()}>
          {copied ? <Check size={13} /> : <Copy size={13} />}
          {copied ? 'Copied' : 'Copy'}
        </button>
      </div>
      <pre className="ref-code-pre">
        <code>{code}</code>
      </pre>
    </div>
  );
}

function SafeImage({ src, alt }: { src?: string; alt?: string }) {
  const [failed, setFailed] = useState(false);
  const safeSrc = isSafeImageSrc(src);

  if (!safeSrc || failed) {
    return (
      <span className="ref-img-fallback" role="img" aria-label={alt || 'Unavailable image'}>
        <ImageOff size={16} aria-hidden="true" />
        <span>
          {alt ? `Image unavailable: ${alt}` : 'Image unavailable or blocked by security policy'}
        </span>
      </span>
    );
  }

  return (
    <img
      src={safeSrc}
      alt={alt ?? ''}
      loading="lazy"
      referrerPolicy="no-referrer"
      className="ref-md-img"
      onError={() => setFailed(true)}
    />
  );
}

export function ReferenceMarkdownView({ content }: { content: string }) {
  return (
    <div className="ref-markdown-body">
      <ReactMarkdown
        remarkPlugins={[remarkGfm]}
        rehypePlugins={[[rehypeSanitize, SANITIZE_SCHEMA]]}
        components={{
          pre({ children }: { children?: ReactNode }) {
            return <>{children}</>;
          },
          code({ className, children, ...props }) {
            const match = /language-([^\s]+)/.exec(className || '');
            const lang = match?.[1]?.toLowerCase() ?? '';
            const raw = String(children ?? '').replace(/\n$/, '');
            const isBlock = Boolean(match) || raw.includes('\n');

            if (isBlock && lang === 'mermaid') {
              return <MermaidDiagram diagram={raw} description="Diagram" />;
            }
            if (isBlock) {
              return <CodeBlockWithCopy language={lang} code={raw} />;
            }
            return (
              <code className="ref-inline-code" {...props}>
                {children}
              </code>
            );
          },
          table({ children }) {
            return (
              <div className="ref-table-scroll">
                <table className="ref-md-table">{children}</table>
              </div>
            );
          },
          a({ href, children }) {
            const safeHref = isSafeLinkUrl(href);
            if (!safeHref) {
              return <span className="ref-blocked-link">{children}</span>;
            }
            const isExternal = safeHref.startsWith('http://') || safeHref.startsWith('https://');
            return (
              <a
                href={safeHref}
                target={isExternal ? '_blank' : undefined}
                rel={isExternal ? 'noopener noreferrer nofollow' : undefined}
                className="ref-md-link"
              >
                {children}
              </a>
            );
          },
          img({ src, alt }) {
            return <SafeImage src={src} alt={alt} />;
          },
        }}
      >
        {content}
      </ReactMarkdown>
    </div>
  );
}
