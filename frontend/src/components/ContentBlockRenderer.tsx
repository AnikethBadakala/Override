import { Children, cloneElement, isValidElement, lazy, Suspense, useMemo, useState, type ReactNode } from 'react';
import ReactMarkdown from 'react-markdown';
import remarkGfm from 'remark-gfm';
import rehypeSanitize from 'rehype-sanitize';
import {
  AlertTriangle,
  Check,
  ChevronDown,
  ChevronRight,
  Copy,
  FileText,
  Lightbulb,
  MessageSquare,
  RotateCcw,
  Wrench,
} from 'lucide-react';
import type {
  CodeBlockData,
  ExerciseBlockData,
  FlashcardBlockData,
  InterviewBlockData,
  LessonBlock,
  MarkdownBlock,
  McqBlockData,
  MermaidBlockData,
  PdfBlockData,
  SimulationBlockData,
} from '../types';
import { CapPartitionSimulation } from './workspace/CapPartitionSimulation';
import { buildHighlightTokens, highlightPlainText } from './search/HighlightedText';

function highlightChildren(children: ReactNode, tokens: string[]): ReactNode {
  if (tokens.length === 0) return children;
  return Children.map(children, (child) => {
    if (typeof child === 'string') {
      return highlightPlainText(child, tokens);
    }
    if (isValidElement<{ children?: ReactNode }>(child) && child.props.children) {
      return cloneElement(child, {
        children: highlightChildren(child.props.children, tokens),
      });
    }
    return child;
  });
}

// Lazy-load Mermaid so the heavy diagram bundle is only fetched when a lesson uses it.
const LazyMermaidDiagram = lazy(() =>
  import('./workspace/MermaidDiagram').then((m) => ({ default: m.MermaidDiagram })),
);

const TOKEN_REGEX =
  /(\/\/.*$|#.*$|\/\*[\s\S]*?\*\/|"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|`(?:\\.|[^`\\])*`|\b(?:const|let|var|function|return|if|else|for|while|switch|case|break|class|public|private|protected|static|async|await|new|import|export|from|type|interface|record|using|namespace|true|false|null|undefined|SELECT|FROM|WHERE|INSERT|UPDATE|DELETE|JOIN)\b|\b\d+(?:\.\d+)?\b)/gm;

function highlightLine(line: string, lineKey: number): ReactNode[] {
  const parts: ReactNode[] = [];
  let lastIndex = 0;
  TOKEN_REGEX.lastIndex = 0;
  let match: RegExpExecArray | null;

  while ((match = TOKEN_REGEX.exec(line)) !== null) {
    if (match.index > lastIndex) {
      parts.push(line.slice(lastIndex, match.index));
    }
    const token = match[0];
    let cls = 'tok-kw';
    if (token.startsWith('//') || token.startsWith('/*') || token.startsWith('#')) {
      cls = 'tok-cm';
    } else if (token.startsWith('"') || token.startsWith("'") || token.startsWith('`')) {
      cls = 'tok-str';
    } else if (/^\d/.test(token)) {
      cls = 'tok-num';
    }
    parts.push(
      <span key={`${lineKey}-${match.index}`} className={cls}>
        {token}
      </span>,
    );
    lastIndex = match.index + token.length;
  }

  if (lastIndex < line.length) {
    parts.push(line.slice(lastIndex));
  }
  return parts;
}

function CodeBlock({
  language,
  code,
  explanation,
  runInstructions,
  highlightTokens,
}: CodeBlockData & { highlightTokens: string[] }) {
  const [copied, setCopied] = useState(false);

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(code);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1800);
    } catch {
      setCopied(false);
    }
  };

  const lines = code.split('\n');

  return (
    <div className="code-block-card">
      <div className="code-block-header">
        <span className="code-lang">{language}</span>
        <button
          type="button"
          className="code-copy-btn"
          onClick={() => void handleCopy()}
          aria-label="Copy code to clipboard"
        >
          {copied ? <Check size={14} /> : <Copy size={14} />}
          <span>{copied ? 'Copied' : 'Copy'}</span>
        </button>
      </div>
      <pre className="code-pre">
        <code>
          {lines.map((line, idx) => (
            <span key={idx}>
              {highlightLine(line, idx)}
              {idx < lines.length - 1 ? '\n' : ''}
            </span>
          ))}
        </code>
      </pre>
      {explanation ? (
        <p className="code-note">{highlightPlainText(explanation, highlightTokens)}</p>
      ) : null}
      {runInstructions ? (
        <p className="code-run">
          <strong>Run instructions:</strong> {highlightPlainText(runInstructions, highlightTokens)}
        </p>
      ) : null}
    </div>
  );
}

function ExerciseCard({
  block,
  highlightTokens,
}: {
  block: ExerciseBlockData;
  highlightTokens: string[];
}) {
  const [showHints, setShowHints] = useState(false);
  const [showSolution, setShowSolution] = useState(false);

  return (
    <div className="exercise-card">
      <div className="exercise-header">
        <span className="badge badge-peach">
          <Wrench size={12} /> Exercise
        </span>
      </div>
      <p className="exercise-scenario">{highlightPlainText(block.scenario, highlightTokens)}</p>
      <div className="exercise-reqs">
        <strong>Requirements</strong>
        <ul>
          {block.requirements.map((req) => (
            <li key={req}>{highlightPlainText(req, highlightTokens)}</li>
          ))}
        </ul>
      </div>
      <div className="exercise-toggles">
        {block.hints.length > 0 ? (
          <button
            type="button"
            className="btn btn-secondary"
            onClick={() => setShowHints((v) => !v)}
            aria-expanded={showHints}
          >
            {showHints ? <ChevronDown size={15} /> : <ChevronRight size={15} />}
            <Lightbulb size={14} />
            {showHints ? 'Hide hints' : `Show hints (${block.hints.length})`}
          </button>
        ) : null}
        <button
          type="button"
          className="btn btn-secondary"
          onClick={() => setShowSolution((v) => !v)}
          aria-expanded={showSolution}
        >
          {showSolution ? <ChevronDown size={15} /> : <ChevronRight size={15} />}
          {showSolution ? 'Hide solution' : 'Reveal solution'}
        </button>
      </div>
      {showHints ? (
        <div className="exercise-drawer hints">
          <strong>Hints</strong>
          <ul>
            {block.hints.map((hint) => (
              <li key={hint}>{highlightPlainText(hint, highlightTokens)}</li>
            ))}
          </ul>
        </div>
      ) : null}
      {showSolution ? (
        <div className="exercise-drawer solution">
          <strong>Solution</strong>
          <p>{highlightPlainText(block.solution, highlightTokens)}</p>
        </div>
      ) : null}
    </div>
  );
}

function Flashcard({
  block,
  highlightTokens,
}: {
  block: FlashcardBlockData;
  highlightTokens: string[];
}) {
  const [flipped, setFlipped] = useState(false);
  return (
    <button
      type="button"
      className={`flashcard ${flipped ? 'flipped' : ''}`}
      onClick={() => setFlipped((v) => !v)}
      aria-pressed={flipped}
    >
      <div className="flashcard-top">
        <span className={`badge ${flipped ? 'badge-success' : 'badge-lavender'}`}>
          {flipped ? 'Answer' : 'Flashcard Prompt'}
        </span>
        <span className="flashcard-hint">
          <RotateCcw size={13} /> Click to flip
        </span>
      </div>
      <p className="flashcard-text">
        {highlightPlainText(flipped ? block.back : block.front, highlightTokens)}
      </p>
    </button>
  );
}

function InterviewCard({
  block,
  highlightTokens,
}: {
  block: InterviewBlockData;
  highlightTokens: string[];
}) {
  const [open, setOpen] = useState(false);
  return (
    <div className="interview-card">
      <div className="interview-top">
        <span className="badge badge-lavender">
          <MessageSquare size={12} /> Interview Question
        </span>
      </div>
      <h4>{highlightPlainText(block.question, highlightTokens)}</h4>
      <button
        type="button"
        className="btn btn-secondary"
        onClick={() => setOpen((v) => !v)}
        aria-expanded={open}
      >
        {open ? <ChevronDown size={15} /> : <ChevronRight size={15} />}
        {open ? 'Hide answer' : 'Reveal answer'}
      </button>
      {open ? (
        <p className="interview-answer">{highlightPlainText(block.answer, highlightTokens)}</p>
      ) : null}
    </div>
  );
}

function InlineMcqCard({ block }: { block: McqBlockData }) {
  const [selected, setSelected] = useState<number | null>(null);
  const [checked, setChecked] = useState(false);
  const q = block.question;
  const hasAnswerKey = q.correctIndex !== undefined;
  const isCorrect = hasAnswerKey && selected === q.correctIndex;

  return (
    <div className="inline-mcq-card">
      <span className="badge badge-peach">Quick Check</span>
      <h4>{q.question}</h4>
      <div className="mcq-options">
        {q.options.map((option, idx) => (
          <label
            key={`${block.id}-${idx}`}
            className={`mcq-option ${selected === idx ? 'selected' : ''} ${
              checked && hasAnswerKey
                ? idx === q.correctIndex
                  ? 'correct'
                  : selected === idx
                    ? 'incorrect'
                    : ''
                : ''
            }`}
          >
            <input
              type="radio"
              name={block.id}
              checked={selected === idx}
              onChange={() => {
                setSelected(idx);
                setChecked(false);
              }}
            />
            <span>{option}</span>
          </label>
        ))}
      </div>
      <button
        type="button"
        className="btn btn-primary"
        disabled={selected === null || !hasAnswerKey}
        onClick={() => setChecked(true)}
      >
        Check answer
      </button>
      {checked && hasAnswerKey ? (
        <p className={`mcq-feedback ${isCorrect ? 'ok' : 'err'}`}>
          <strong>{isCorrect ? 'Correct.' : 'Not quite.'}</strong> {q.explanation ?? ''}
        </p>
      ) : null}
    </div>
  );
}

export function ContentBlockRenderer({
  block,
  highlightQuery,
}: {
  block: LessonBlock;
  highlightQuery?: string;
}) {
  const highlightTokens = useMemo(
    () => buildHighlightTokens(highlightQuery ?? ''),
    [highlightQuery],
  );

  const markdownComponents = useMemo(() => {
    if (highlightTokens.length === 0) return undefined;
    return {
      p: ({ children }: { children?: ReactNode }) => (
        <p>{highlightChildren(children, highlightTokens)}</p>
      ),
      li: ({ children }: { children?: ReactNode }) => (
        <li>{highlightChildren(children, highlightTokens)}</li>
      ),
      td: ({ children }: { children?: ReactNode }) => (
        <td>{highlightChildren(children, highlightTokens)}</td>
      ),
      th: ({ children }: { children?: ReactNode }) => (
        <th>{highlightChildren(children, highlightTokens)}</th>
      ),
      h1: ({ children }: { children?: ReactNode }) => (
        <h1>{highlightChildren(children, highlightTokens)}</h1>
      ),
      h2: ({ children }: { children?: ReactNode }) => (
        <h2>{highlightChildren(children, highlightTokens)}</h2>
      ),
      h3: ({ children }: { children?: ReactNode }) => (
        <h3>{highlightChildren(children, highlightTokens)}</h3>
      ),
      h4: ({ children }: { children?: ReactNode }) => (
        <h4>{highlightChildren(children, highlightTokens)}</h4>
      ),
      blockquote: ({ children }: { children?: ReactNode }) => (
        <blockquote>{highlightChildren(children, highlightTokens)}</blockquote>
      ),
    };
  }, [highlightTokens]);

  switch (block.type) {
    case 'markdown':
      return (
        <div className="markdown-prose">
          <ReactMarkdown
            remarkPlugins={[remarkGfm]}
            rehypePlugins={[rehypeSanitize]}
            components={markdownComponents}
          >
            {(block as MarkdownBlock).text}
          </ReactMarkdown>
        </div>
      );
    case 'code':
      return <CodeBlock {...(block as CodeBlockData)} highlightTokens={highlightTokens} />;
    case 'mermaid': {
      const mb = block as MermaidBlockData;
      return (
        <Suspense
          fallback={
            <div className="mermaid-card">
              <p className="stat-subtext">Loading diagram viewer...</p>
            </div>
          }
        >
          <LazyMermaidDiagram diagram={mb.diagram} description={mb.description} />
        </Suspense>
      );
    }
    case 'exercise':
      return (
        <ExerciseCard block={block as ExerciseBlockData} highlightTokens={highlightTokens} />
      );
    case 'interview':
      return (
        <InterviewCard block={block as InterviewBlockData} highlightTokens={highlightTokens} />
      );
    case 'flashcard':
      return <Flashcard block={block as FlashcardBlockData} highlightTokens={highlightTokens} />;
    case 'simulation': {
      const sb = block as SimulationBlockData;
      if (sb.component === 'cap-partition-v1') {
        return (
          <CapPartitionSimulation
            initialValue={sb.config.initialValue}
            updatedValue={sb.config.updatedValue}
          />
        );
      }
      return (
        <div className="unsupported-block" role="alert">
          <AlertTriangle size={16} />
          <span>
            Unsupported simulation component: <code>{sb.component}</code>. Only trusted React
            simulation components are rendered.
          </span>
        </div>
      );
    }
    case 'mcq':
      return <InlineMcqCard block={block as McqBlockData} />;
    case 'pdf': {
      const pdf = block as PdfBlockData;
      return (
        <div className="pdf-ref-card">
          <FileText size={20} className="pdf-icon" />
          <div>
            <strong>{pdf.title}</strong>
            <span>
              PDF document unavailable right now — authorized document storage (Supabase Storage)
              is planned for a later phase.
            </span>
          </div>
        </div>
      );
    }
    default:
      return (
        <div className="unsupported-block" role="alert">
          <AlertTriangle size={16} />
          <span>
            Unsupported content block type: <code>{block.type}</code>. Skipped safely.
          </span>
        </div>
      );
  }
}
