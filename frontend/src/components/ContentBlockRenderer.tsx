import { useState } from 'react';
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
import { MermaidDiagram } from './workspace/MermaidDiagram';

function CodeBlock({ language, code, explanation, runInstructions }: CodeBlockData) {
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
        <code>{code}</code>
      </pre>
      {explanation ? <p className="code-note">{explanation}</p> : null}
      {runInstructions ? (
        <p className="code-run">
          <strong>Run instructions:</strong> {runInstructions}
        </p>
      ) : null}
    </div>
  );
}

function ExerciseCard({ block }: { block: ExerciseBlockData }) {
  const [showHints, setShowHints] = useState(false);
  const [showSolution, setShowSolution] = useState(false);

  return (
    <div className="exercise-card">
      <div className="exercise-header">
        <span className="badge badge-peach">
          <Wrench size={12} /> Exercise
        </span>
      </div>
      <p className="exercise-scenario">{block.scenario}</p>
      <div className="exercise-reqs">
        <strong>Requirements</strong>
        <ul>
          {block.requirements.map((req) => (
            <li key={req}>{req}</li>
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
              <li key={hint}>{hint}</li>
            ))}
          </ul>
        </div>
      ) : null}
      {showSolution ? (
        <div className="exercise-drawer solution">
          <strong>Solution</strong>
          <p>{block.solution}</p>
        </div>
      ) : null}
    </div>
  );
}

function Flashcard({ block }: { block: FlashcardBlockData }) {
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
      <p className="flashcard-text">{flipped ? block.back : block.front}</p>
    </button>
  );
}

function InterviewCard({ block }: { block: InterviewBlockData }) {
  const [open, setOpen] = useState(false);
  return (
    <div className="interview-card">
      <div className="interview-top">
        <span className="badge badge-lavender">
          <MessageSquare size={12} /> Interview Question
        </span>
      </div>
      <h4>{block.question}</h4>
      <button
        type="button"
        className="btn btn-secondary"
        onClick={() => setOpen((v) => !v)}
        aria-expanded={open}
      >
        {open ? <ChevronDown size={15} /> : <ChevronRight size={15} />}
        {open ? 'Hide answer' : 'Reveal answer'}
      </button>
      {open ? <p className="interview-answer">{block.answer}</p> : null}
    </div>
  );
}

function InlineMcqCard({ block }: { block: McqBlockData }) {
  const [selected, setSelected] = useState<number | null>(null);
  const [checked, setChecked] = useState(false);
  const q = block.question;
  const isCorrect = selected === q.correctIndex;

  return (
    <div className="inline-mcq-card">
      <span className="badge badge-peach">Quick Check</span>
      <h4>{q.question}</h4>
      <div className="mcq-options">
        {q.options.map((option, idx) => (
          <label
            key={option}
            className={`mcq-option ${selected === idx ? 'selected' : ''} ${
              checked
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
        disabled={selected === null}
        onClick={() => setChecked(true)}
      >
        Check answer
      </button>
      {checked ? (
        <p className={`mcq-feedback ${isCorrect ? 'ok' : 'err'}`}>
          <strong>{isCorrect ? 'Correct.' : 'Not quite.'}</strong> {q.explanation}
        </p>
      ) : null}
    </div>
  );
}

export function ContentBlockRenderer({ block }: { block: LessonBlock }) {
  switch (block.type) {
    case 'markdown':
      return (
        <div className="markdown-prose">
          <ReactMarkdown remarkPlugins={[remarkGfm]} rehypePlugins={[rehypeSanitize]}>
            {(block as MarkdownBlock).text}
          </ReactMarkdown>
        </div>
      );
    case 'code':
      return <CodeBlock {...(block as CodeBlockData)} />;
    case 'mermaid': {
      const mb = block as MermaidBlockData;
      return <MermaidDiagram diagram={mb.diagram} description={mb.description} />;
    }
    case 'exercise':
      return <ExerciseCard block={block as ExerciseBlockData} />;
    case 'interview':
      return <InterviewCard block={block as InterviewBlockData} />;
    case 'flashcard':
      return <Flashcard block={block as FlashcardBlockData} />;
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
              Asset key: <code>{pdf.assetKey}</code> · Authorized storage download deferred to
              later phase.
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
