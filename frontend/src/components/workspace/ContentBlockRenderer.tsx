import { useState } from 'react';
import ReactMarkdown from 'react-markdown';
import remarkGfm from 'remark-gfm';
import rehypeSanitize from 'rehype-sanitize';
import { AlertTriangle, ChevronDown, ChevronRight, FileText, MessageSquare } from 'lucide-react';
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
} from '../../types/lesson';
import { CodeBlock } from './CodeBlock';
import { ExerciseCard } from './ExerciseCard';
import { Flashcard } from './Flashcard';
import { MermaidDiagram } from './MermaidDiagram';
import { SimulationRenderer } from './SimulationRenderer';

function InterviewCard({ block }: { block: InterviewBlockData }) {
  const [open, setOpen] = useState(false);

  return (
    <div className="interview-card">
      <div className="interview-top">
        <span className="badge badge-lavender">
          <MessageSquare size={12} />
          Interview Question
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

interface ContentBlockRendererProps {
  block: LessonBlock;
}

export function ContentBlockRenderer({ block }: ContentBlockRendererProps) {
  switch (block.type) {
    case 'markdown': {
      const md = block as MarkdownBlock;
      return (
        <div className="markdown-prose">
          <ReactMarkdown remarkPlugins={[remarkGfm]} rehypePlugins={[rehypeSanitize]}>
            {md.text}
          </ReactMarkdown>
        </div>
      );
    }
    case 'code': {
      const cb = block as CodeBlockData;
      return (
        <CodeBlock
          language={cb.language}
          code={cb.code}
          explanation={cb.explanation}
          runInstructions={cb.runInstructions}
        />
      );
    }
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
    case 'simulation':
      return <SimulationRenderer block={block as SimulationBlockData} />;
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
