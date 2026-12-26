import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import {
  ArrowLeft,
  ChevronDown,
  ChevronUp,
  FileText,
  Search,
  X,
} from 'lucide-react';
import { LoadingState } from '../../components/SharedUI';
import { fetchPublishedReferenceDetail } from './referenceApi';
import { ReferenceMarkdownView } from './ReferenceMarkdownView';
import type { ReferenceDocumentDetail } from './referenceTypes';
import './references.css';

function clearHighlights(container: HTMLElement) {
  const marks = container.querySelectorAll('mark.ref-search-hit');
  marks.forEach((mark) => {
    const parent = mark.parentNode;
    if (!parent) return;
    parent.replaceChild(document.createTextNode(mark.textContent ?? ''), mark);
    parent.normalize();
  });
}

function applyHighlights(container: HTMLElement, query: string): HTMLElement[] {
  clearHighlights(container);
  const trimmed = query.trim();
  if (trimmed.length < 2) return [];

  const lowerQuery = trimmed.toLowerCase();
  const walker = document.createTreeWalker(container, NodeFilter.SHOW_TEXT, {
    acceptNode(node) {
      if (!node.nodeValue || !node.nodeValue.toLowerCase().includes(lowerQuery)) {
        return NodeFilter.FILTER_REJECT;
      }
      const parent = node.parentElement;
      if (!parent) return NodeFilter.FILTER_REJECT;
      // Preserve code blocks, inline code, links structure, diagrams, and buttons untouched
      if (parent.closest('pre, code, .mermaid-canvas, button, script, style, svg')) {
        return NodeFilter.FILTER_REJECT;
      }
      return NodeFilter.FILTER_ACCEPT;
    },
  });

  const textNodes: Text[] = [];
  let current: Node | null;
  while ((current = walker.nextNode()) !== null) {
    textNodes.push(current as Text);
  }

  const hits: HTMLElement[] = [];
  for (const node of textNodes) {
    const text = node.nodeValue ?? '';
    const lowerText = text.toLowerCase();
    let startIdx = 0;
    let foundIdx = lowerText.indexOf(lowerQuery, startIdx);
    if (foundIdx === -1) continue;

    const frag = document.createDocumentFragment();
    while (foundIdx !== -1) {
      if (foundIdx > startIdx) {
        frag.appendChild(document.createTextNode(text.slice(startIdx, foundIdx)));
      }
      const mark = document.createElement('mark');
      mark.className = 'ref-search-hit';
      mark.textContent = text.slice(foundIdx, foundIdx + trimmed.length);
      frag.appendChild(mark);
      hits.push(mark);

      startIdx = foundIdx + trimmed.length;
      foundIdx = lowerText.indexOf(lowerQuery, startIdx);
    }
    if (startIdx < text.length) {
      frag.appendChild(document.createTextNode(text.slice(startIdx)));
    }
    node.parentNode?.replaceChild(frag, node);
  }

  return hits;
}

export function ReferenceReaderPage() {
  const { id } = useParams<{ id: string }>();
  const articleRef = useRef<HTMLDivElement>(null);
  const hitsRef = useRef<HTMLElement[]>([]);

  const [doc, setDoc] = useState<ReferenceDocumentDetail | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [findQuery, setFindQuery] = useState('');
  const [matchCount, setMatchCount] = useState(0);
  const [activeMatchIndex, setActiveMatchIndex] = useState(0);

  useEffect(() => {
    if (!id) return;
    const controller = new AbortController();
    setLoading(true);
    setError(null);
    fetchPublishedReferenceDetail(id, controller.signal)
      .then((d) => setDoc(d))
      .catch((err) => {
        if (!controller.signal.aborted) {
          setError(err instanceof Error ? err.message : 'Reference document not found or unavailable.');
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [id]);

  const scrollToHit = useCallback((idx: number) => {
    const hits = hitsRef.current;
    hits.forEach((el, i) => {
      if (i === idx) {
        el.classList.add('active');
        el.scrollIntoView({ behavior: 'smooth', block: 'center' });
      } else {
        el.classList.remove('active');
      }
    });
  }, []);

  useEffect(() => {
    const container = articleRef.current;
    if (!container || !doc) return;
    const timer = window.setTimeout(() => {
      const hits = applyHighlights(container, findQuery);
      hitsRef.current = hits;
      setMatchCount(hits.length);
      if (hits.length > 0) {
        setActiveMatchIndex(0);
        scrollToHit(0);
      } else {
        setActiveMatchIndex(0);
      }
    }, 120);
    return () => window.clearTimeout(timer);
  }, [findQuery, doc, scrollToHit]);

  const handlePrev = () => {
    if (matchCount === 0) return;
    const next = (activeMatchIndex - 1 + matchCount) % matchCount;
    setActiveMatchIndex(next);
    scrollToHit(next);
  };

  const handleNext = () => {
    if (matchCount === 0) return;
    const next = (activeMatchIndex + 1) % matchCount;
    setActiveMatchIndex(next);
    scrollToHit(next);
  };

  const handleClear = () => {
    setFindQuery('');
    if (articleRef.current) clearHighlights(articleRef.current);
    hitsRef.current = [];
    setMatchCount(0);
    setActiveMatchIndex(0);
  };

  if (loading) {
    return <LoadingState label="Opening reference document..." />;
  }

  if (error || !doc) {
    return (
      <div className="page-stack">
        <Link to="/references" className="btn btn-ghost" style={{ alignSelf: 'flex-start', paddingLeft: 0 }}>
          <ArrowLeft size={16} /> Back to Reference Library
        </Link>
        <div className="validation-box validation-error" role="alert">
          {error ?? 'Reference document not found.'}
        </div>
      </div>
    );
  }

  return (
    <div className="page-stack">
      <div>
        <Link to="/references" className="btn btn-ghost" style={{ marginBottom: '0.4rem', paddingLeft: 0 }}>
          <ArrowLeft size={16} /> Back to Reference Library
        </Link>

        <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.45rem', alignItems: 'center', marginBottom: '0.4rem' }}>
          <span className="badge badge-neutral">{doc.categoryName}</span>
          <span className="badge badge-lavender">
            <FileText size={12} /> Markdown
          </span>
          <span className="stat-subtext">
            Updated {new Date(doc.updatedAtUtc).toLocaleDateString()}
          </span>
        </div>

        <h1 className="page-title">{doc.title}</h1>
        {doc.description ? <p className="page-subtitle">{doc.description}</p> : null}
        {doc.tags.length > 0 ? (
          <div className="ref-tag-row" style={{ marginTop: '0.5rem' }}>
            {doc.tags.map((t) => (
              <span key={t} className="ref-tag-chip">#{t}</span>
            ))}
          </div>
        ) : null}
      </div>

      {/* Independent In-Document Search */}
      <div className="ref-reader-search-bar" role="search" aria-label="Search within document">
        <div className="ref-search-wrap" style={{ flex: '1 1 220px' }}>
          <Search size={15} className="ref-search-icon" aria-hidden="true" />
          <input
            type="text"
            className="form-input ref-search-input"
            placeholder="Search within this document (min 2 chars; code blocks & diagrams preserved)..."
            value={findQuery}
            onChange={(e) => setFindQuery(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter') {
                e.preventDefault();
                if (e.shiftKey) handlePrev();
                else handleNext();
              }
            }}
          />
        </div>

        <span className="stat-subtext" style={{ minWidth: 74, textAlign: 'center' }}>
          {findQuery.trim().length >= 2
            ? matchCount > 0
              ? `${activeMatchIndex + 1} / ${matchCount}`
              : '0 matches'
            : ''}
        </span>

        <button type="button" className="btn btn-ghost" disabled={matchCount === 0} onClick={handlePrev} aria-label="Previous match">
          <ChevronUp size={16} />
        </button>
        <button type="button" className="btn btn-ghost" disabled={matchCount === 0} onClick={handleNext} aria-label="Next match">
          <ChevronDown size={16} />
        </button>
        <button type="button" className="btn btn-ghost" disabled={!findQuery} onClick={handleClear} aria-label="Clear search">
          <X size={16} /> Clear
        </button>
      </div>

      {/* Continuous Scrollable Document Content */}
      <article className="bento-card ref-reader-article" ref={articleRef}>
        <ReferenceMarkdownView content={doc.markdownContent} />
      </article>
    </div>
  );
}
