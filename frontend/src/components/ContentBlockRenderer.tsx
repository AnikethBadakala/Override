import { Children, cloneElement, isValidElement, lazy, Suspense, useMemo, useState, type ReactNode } from 'react';
import ReactMarkdown from 'react-markdown';
import remarkGfm from 'remark-gfm';
import rehypeSanitize from 'rehype-sanitize';
import {
  AlertTriangle,
  Check,
  CheckSquare,
  ChevronDown,
  ChevronRight,
  Copy,
  FileText,
  Info,
  Lightbulb,
  MessageSquare,
  RotateCcw,
  ShieldAlert,
  Wrench,
} from 'lucide-react';
import type {
  CalloutBlockData,
  ChecklistBlockData,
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
  TableBlockData,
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
  filename,
  fileName,
  explanation,
  runInstructions,
  highlightTokens,
}: CodeBlockData & { highlightTokens: string[] }) {
  const [copied, setCopied] = useState(false);
  const safeCode = code ?? '';
  const displayFileName = filename || fileName || null;

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(safeCode);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1800);
    } catch {
      setCopied(false);
    }
  };

  const lines = safeCode.split('\n');

  return (
    <div className="code-block-card">
      <div className="code-block-header">
        <div className="code-header-meta">
          <span className="code-lang">{language || 'text'}</span>
          {displayFileName ? <span className="code-filename">{displayFileName}</span> : null}
        </div>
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
  const requirements = block.requirements ?? [];
  const hints = block.hints ?? [];
  const solution = block.solution ?? '';

  return (
    <div className="exercise-card">
      <div className="exercise-header">
        <span className="badge badge-peach">
          <Wrench size={12} /> Exercise
        </span>
      </div>
      <p className="exercise-scenario">{highlightPlainText(block.scenario, highlightTokens)}</p>
      {requirements.length > 0 ? (
        <div className="exercise-reqs">
          <strong>Requirements</strong>
          <ul>
            {requirements.map((req, idx) => (
              <li key={`${idx}-${req}`}>{highlightPlainText(req, highlightTokens)}</li>
            ))}
          </ul>
        </div>
      ) : null}
      <div className="exercise-toggles">
        {hints.length > 0 ? (
          <button
            type="button"
            className="btn btn-secondary"
            onClick={() => setShowHints((v) => !v)}
            aria-expanded={showHints}
          >
            {showHints ? <ChevronDown size={15} /> : <ChevronRight size={15} />}
            <Lightbulb size={14} />
            {showHints ? 'Hide hints' : `Show hints (${hints.length})`}
          </button>
        ) : null}
        {solution ? (
          <button
            type="button"
            className="btn btn-secondary"
            onClick={() => setShowSolution((v) => !v)}
            aria-expanded={showSolution}
          >
            {showSolution ? <ChevronDown size={15} /> : <ChevronRight size={15} />}
            {showSolution ? 'Hide solution' : 'Reveal solution'}
          </button>
        ) : null}
      </div>
      {showHints && hints.length > 0 ? (
        <div className="exercise-drawer hints">
          <strong>Hints</strong>
          <ul>
            {hints.map((hint, idx) => (
              <li key={`${idx}-${hint}`}>{highlightPlainText(hint, highlightTokens)}</li>
            ))}
          </ul>
        </div>
      ) : null}
      {showSolution && solution ? (
        <div className="exercise-drawer solution">
          <strong>Solution</strong>
          <p>{highlightPlainText(solution, highlightTokens)}</p>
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

function CalloutCard({
  block,
  highlightTokens,
  markdownComponents,
}: {
  block: CalloutBlockData;
  highlightTokens: string[];
  markdownComponents?: Record<string, (props: { children?: ReactNode }) => ReactNode>;
}) {
  const title = block.title?.trim() ?? '';
  const body = block.text ?? block.content ?? block.markdown ?? '';
  const normalizedTone = (block.tone ?? 'info').toLowerCase();

  // Compatibility with KnowledgeMarkdownParser V3.0 output for existing imported docs:
  // @interview and @flashcard are stored as callout blocks with semantic title prefixes.
  if (title.startsWith('Interview Question:')) {
    const question = title.slice('Interview Question:'.length).trim() || 'Interview Question';
    return (
      <InterviewCard
        block={{ id: block.id, type: 'interview', question, answer: body }}
        highlightTokens={highlightTokens}
      />
    );
  }
  if (title.startsWith('Flashcard:')) {
    const front = title.slice('Flashcard:'.length).trim() || 'Flashcard Prompt';
    return (
      <Flashcard
        block={{ id: block.id, type: 'flashcard', front, back: body }}
        highlightTokens={highlightTokens}
      />
    );
  }

  const isExerciseCallout = title.startsWith('Practical Exercise:');
  const tone = isExerciseCallout
    ? 'tip'
    : normalizedTone === 'warning' || normalizedTone === 'tip' || normalizedTone === 'danger'
      ? normalizedTone
      : 'info';

  const ToneIcon = isExerciseCallout
    ? Wrench
    : tone === 'warning'
      ? AlertTriangle
      : tone === 'tip'
        ? Lightbulb
        : tone === 'danger'
          ? ShieldAlert
          : Info;

  const displayTitle = isExerciseCallout
    ? title.slice('Practical Exercise:'.length).trim() || 'Practical Exercise'
    : title || (block.type === 'note' ? 'Note' : 'Callout');

  return (
    <aside className={`callout-card callout-${tone}`} aria-label={displayTitle}>
      <div className="callout-header">
        <ToneIcon size={16} className="callout-icon" aria-hidden="true" />
        <strong className="callout-title">
          {highlightPlainText(displayTitle, highlightTokens)}
        </strong>
        {isExerciseCallout ? <span className="badge badge-peach">Exercise</span> : null}
      </div>
      {body.trim().length > 0 ? (
        <div className="callout-body markdown-prose">
          <ReactMarkdown
            remarkPlugins={[remarkGfm]}
            rehypePlugins={[rehypeSanitize]}
            components={markdownComponents}
          >
            {body}
          </ReactMarkdown>
        </div>
      ) : null}
    </aside>
  );
}

function ChecklistCard({
  block,
  highlightTokens,
}: {
  block: ChecklistBlockData;
  highlightTokens: string[];
}) {
  const items = block.items ?? [];
  const [checked, setChecked] = useState<Record<number, boolean>>({});

  const toggle = (idx: number) => {
    setChecked((prev) => ({ ...prev, [idx]: !prev[idx] }));
  };

  return (
    <div className="checklist-card">
      <div className="checklist-header">
        <CheckSquare size={16} aria-hidden="true" />
        <strong>{highlightPlainText(block.title || 'Checklist', highlightTokens)}</strong>
      </div>
      <ul className="checklist-items">
        {items.map((item, idx) => {
          const isChecked = Boolean(checked[idx]);
          return (
            <li key={`${block.id}-${idx}`} className={`checklist-item ${isChecked ? 'checked' : ''}`}>
              <label>
                <input
                  type="checkbox"
                  checked={isChecked}
                  onChange={() => toggle(idx)}
                />
                <span>{highlightPlainText(item, highlightTokens)}</span>
              </label>
            </li>
          );
        })}
      </ul>
    </div>
  );
}

function InlineMcqCard({ block }: { block: McqBlockData }) {
  const [selected, setSelected] = useState<number | null>(null);
  const [checked, setChecked] = useState(false);
  const q = block.question;
  if (!q) {
    return null;
  }
  const options = q.options ?? [];
  const hasAnswerKey = q.correctIndex !== undefined && q.correctIndex >= 0;
  const isCorrect = hasAnswerKey && selected === q.correctIndex;

  return (
    <div className="inline-mcq-card">
      <span className="badge badge-peach">Quick Check</span>
      <h4>{q.question}</h4>
      <div className="mcq-options">
        {options.map((option, idx) => (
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
          <LazyMermaidDiagram
            diagram={mb.diagram}
            description={mb.description || mb.caption || 'Architecture diagram'}
          />
        </Suspense>
      );
    }
    case 'callout':
    case 'note':
      return (
        <CalloutCard
          block={block as CalloutBlockData}
          highlightTokens={highlightTokens}
          markdownComponents={markdownComponents}
        />
      );
    case 'checklist':
      return (
        <ChecklistCard
          block={block as ChecklistBlockData}
          highlightTokens={highlightTokens}
        />
      );
    case 'table': {
      const tb = block as TableBlockData;
      return (
        <div className="data-table-wrap">
          <table className="data-table">
            {tb.headers && tb.headers.length > 0 ? (
              <thead>
                <tr>
                  {tb.headers.map((h, i) => (
                    <th key={i}>{highlightPlainText(h, highlightTokens)}</th>
                  ))}
                </tr>
              </thead>
            ) : null}
            <tbody>
              {(tb.rows ?? []).map((row, ri) => (
                <tr key={ri}>
                  {row.map((cell, ci) => (
                    <td key={ci}>{highlightPlainText(cell, highlightTokens)}</td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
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
    case 'inlineQuiz':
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
