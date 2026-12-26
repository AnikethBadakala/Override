import { useState } from 'react';
import { Check, Copy } from 'lucide-react';
import { MermaidDiagram } from '../../components/workspace/MermaidDiagram';
import type {
  AssessmentCodeSnippet,
  AssessmentDiagram,
  AssessmentTable,
} from './assessmentTypes';

export function AssessmentCodeBlock({ snippet }: { snippet: AssessmentCodeSnippet }) {
  const [copied, setCopied] = useState(false);

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(snippet.code);
      setCopied(true);
      setTimeout(() => setCopied(false), 1800);
    } catch {
      // clipboard unavailable
    }
  };

  return (
    <div className="assessment-code-wrap">
      <div className="assessment-code-header">
        <span>
          {snippet.label ? <strong>{snippet.label} · </strong> : null}
          {snippet.language || 'text'}
        </span>
        <button
          type="button"
          className="btn btn-ghost btn-sm"
          style={{ color: '#e5e7eb', minHeight: 26, padding: '0.15rem 0.5rem' }}
          onClick={() => void handleCopy()}
        >
          {copied ? <Check size={13} /> : <Copy size={13} />}
          {copied ? 'Copied' : 'Copy'}
        </button>
      </div>
      <pre className="assessment-code-pre">
        <code>{snippet.code}</code>
      </pre>
    </div>
  );
}

export function AssessmentDiagramBlock({ diagram }: { diagram: AssessmentDiagram }) {
  return (
    <div
      style={{
        padding: '0.85rem',
        borderRadius: 'var(--radius-md)',
        background: 'var(--color-surface-subtle)',
        border: '1px solid var(--color-divider)',
      }}
    >
      {diagram.caption ? (
        <div style={{ fontSize: '0.78rem', fontWeight: 600, color: 'var(--color-text-secondary)', marginBottom: '0.45rem' }}>
          {diagram.caption}
        </div>
      ) : null}
      <MermaidDiagram diagram={diagram.source} description={diagram.caption ?? 'Architecture diagram'} />
    </div>
  );
}

export function AssessmentTableBlock({ table }: { table: AssessmentTable }) {
  return (
    <div className="data-table-wrap">
      {table.caption ? (
        <div
          style={{
            padding: '0.55rem 0.85rem',
            fontSize: '0.78rem',
            fontWeight: 600,
            color: 'var(--color-text-secondary)',
            borderBottom: '1px solid var(--color-divider)',
          }}
        >
          {table.caption}
        </div>
      ) : null}
      <table className="data-table">
        <thead>
          <tr>
            {table.headers.map((h, i) => (
              <th key={i}>{h}</th>
            ))}
          </tr>
        </thead>
        <tbody>
          {table.rows.map((row, rIdx) => (
            <tr key={rIdx}>
              {row.map((cell, cIdx) => (
                <td key={cIdx}>{cell}</td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export function formatCategoryLabel(category: string): string {
  switch (category) {
    case 'mcq':
      return 'MCQ';
    case 'code_snippets':
      return 'Code Snippets';
    case 'scenario_based':
      return 'Scenario-Based';
    default:
      return category;
  }
}

export function formatDuration(seconds: number): string {
  const safe = Math.max(0, Math.floor(seconds));
  const hrs = Math.floor(safe / 3600);
  const mins = Math.floor((safe % 3600) / 60);
  const secs = safe % 60;
  if (hrs > 0) return `${hrs}h ${mins}m ${secs}s`;
  return `${mins}m ${secs.toString().padStart(2, '0')}s`;
}
