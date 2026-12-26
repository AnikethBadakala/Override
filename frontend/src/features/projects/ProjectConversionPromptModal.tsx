import { useEffect, useMemo, useState } from 'react';
import { AlertTriangle, Check, Copy, Sparkles } from 'lucide-react';
import { LoadingState, Modal } from '../../components/SharedUI';
import { fetchPublishedProjectConversionPrompt } from './projectApi';
import type { ProjectCategoryItem, PublishedProjectConversionPrompt } from './projectTypes';

const PLACEHOLDER_REGEX = /\{\{([a-zA-Z][a-zA-Z0-9_]*)\}\}/g;
const REQUIRED_PLACEHOLDERS = new Set([
  'projectName',
  'category',
  'difficulty',
  'estimatedHours',
  'sourceFormat',
  'additionalRequirements',
]);

function renderSafePrompt(template: string, values: Record<string, string>): string {
  return template.replace(PLACEHOLDER_REGEX, (fullMatch, key: string) => {
    return Object.prototype.hasOwnProperty.call(values, key) ? values[key] : fullMatch;
  });
}

function findUnresolvedPlaceholders(text: string): string[] {
  const found = new Set<string>();
  let match: RegExpExecArray | null;
  PLACEHOLDER_REGEX.lastIndex = 0;
  while ((match = PLACEHOLDER_REGEX.exec(text)) !== null) {
    if (REQUIRED_PLACEHOLDERS.has(match[1])) {
      found.add(`{{${match[1]}}}`);
    }
  }
  return Array.from(found);
}

const FORMAT_OPTIONS = ['PDF', 'HTML', 'Word (.docx)', 'Unstructured Markdown', 'Text / Notes', 'Other'];

export function ProjectConversionPromptModal({
  open,
  categories,
  onClose,
  onCopied,
}: {
  open: boolean;
  categories: ProjectCategoryItem[];
  onClose: () => void;
  onCopied?: (msg: string) => void;
}) {
  const [template, setTemplate] = useState<PublishedProjectConversionPrompt | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const [projectName, setProjectName] = useState('');
  const [category, setCategory] = useState('');
  const [difficulty, setDifficulty] = useState<'beginner' | 'intermediate' | 'advanced'>('intermediate');
  const [estimatedHours, setEstimatedHours] = useState('');
  const [sourceFormat, setSourceFormat] = useState('PDF');
  const [additionalRequirements, setAdditionalRequirements] = useState('');

  const [copied, setCopied] = useState(false);
  const [copyError, setCopyError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) return;
    const controller = new AbortController();
    setLoading(true);
    setError(null);
    fetchPublishedProjectConversionPrompt(controller.signal)
      .then((res) => setTemplate(res))
      .catch((err) => {
        if (!controller.signal.aborted) {
          setError(err instanceof Error ? err.message : 'Unable to load the conversion prompt template.');
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [open]);

  const renderedPrompt = useMemo(() => {
    if (!template) return '';
    return renderSafePrompt(template.templateContent, {
      projectName: projectName.trim() || '[Enter Project Name]',
      category: category.trim() || 'General AI Engineering',
      difficulty,
      estimatedHours: estimatedHours.trim() || 'Estimate from document content',
      sourceFormat,
      additionalRequirements:
        additionalRequirements.trim() ||
        'Preserve all existing architecture, code examples, diagrams, testing, security, and deployment instructions.',
    });
  }, [template, projectName, category, difficulty, estimatedHours, sourceFormat, additionalRequirements]);

  const unresolved = useMemo(() => (renderedPrompt ? findUnresolvedPlaceholders(renderedPrompt) : []), [renderedPrompt]);
  const canCopy = Boolean(template) && projectName.trim().length > 0 && unresolved.length === 0;

  const handleCopy = async () => {
    if (!canCopy) return;
    setCopyError(null);
    try {
      await navigator.clipboard.writeText(renderedPrompt);
      setCopied(true);
      onCopied?.('Conversion prompt copied. Paste it into your external AI tool with your project document.');
      window.setTimeout(() => setCopied(false), 2200);
    } catch {
      setCopyError('Clipboard access was blocked. Select the prompt text and copy manually (Ctrl+C / Cmd+C).');
    }
  };

  return (
    <Modal open={open} title="Convert Existing Project to Tagged Markdown" onClose={onClose}>
      <div style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
        <p className="stat-subtext" style={{ margin: 0 }}>
          Customize this prompt and copy it into an external AI tool along with your existing PDF, HTML, Word, or
          Markdown project guide. OVERRIDE does not call AI models internally.
        </p>

        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(190px, 1fr))', gap: '0.65rem' }}>
          <div className="form-field">
            <label className="form-label" htmlFor="pcp-name">
              Project Name <span style={{ color: 'var(--color-danger)' }}>*</span>
            </label>
            <input
              id="pcp-name"
              type="text"
              className="form-input"
              maxLength={200}
              placeholder="e.g. Hybrid Search RAG Pipeline"
              value={projectName}
              onChange={(e) => setProjectName(e.target.value)}
            />
          </div>

          <div className="form-field">
            <label className="form-label" htmlFor="pcp-cat">Category</label>
            <input
              id="pcp-cat"
              type="text"
              className="form-input"
              list="pcp-category-options"
              placeholder="e.g. RAG Engineering"
              value={category}
              onChange={(e) => setCategory(e.target.value)}
            />
            <datalist id="pcp-category-options">
              {categories.map((c) => (
                <option key={c.id} value={c.name} />
              ))}
            </datalist>
          </div>

          <div className="form-field">
            <label className="form-label" htmlFor="pcp-diff">Difficulty</label>
            <select
              id="pcp-diff"
              className="form-input"
              value={difficulty}
              onChange={(e) => setDifficulty(e.target.value as 'beginner' | 'intermediate' | 'advanced')}
            >
              <option value="beginner">Beginner</option>
              <option value="intermediate">Intermediate</option>
              <option value="advanced">Advanced</option>
            </select>
          </div>

          <div className="form-field">
            <label className="form-label" htmlFor="pcp-hours">Estimated Hours (optional)</label>
            <input
              id="pcp-hours"
              type="number"
              min={1}
              max={500}
              className="form-input"
              placeholder="e.g. 12"
              value={estimatedHours}
              onChange={(e) => setEstimatedHours(e.target.value)}
            />
          </div>

          <div className="form-field">
            <label className="form-label" htmlFor="pcp-format">Existing Document Format</label>
            <select
              id="pcp-format"
              className="form-input"
              value={sourceFormat}
              onChange={(e) => setSourceFormat(e.target.value)}
            >
              {FORMAT_OPTIONS.map((opt) => (
                <option key={opt} value={opt}>{opt}</option>
              ))}
            </select>
          </div>
        </div>

        <div className="form-field">
          <label className="form-label" htmlFor="pcp-reqs">Additional Requirements / Focus Areas</label>
          <textarea
            id="pcp-reqs"
            className="form-input"
            rows={2}
            maxLength={1500}
            placeholder="Optional: specify evaluation metrics, local models, or sections to emphasize."
            value={additionalRequirements}
            onChange={(e) => setAdditionalRequirements(e.target.value)}
          />
        </div>

        {loading ? (
          <LoadingState label="Loading published conversion prompt..." />
        ) : error ? (
          <div className="validation-box validation-error" role="alert">
            <AlertTriangle size={15} /> {error}
          </div>
        ) : (
          <>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.5rem', flexWrap: 'wrap' }}>
              <span className="stat-subtext" style={{ display: 'inline-flex', alignItems: 'center', gap: '0.35rem' }}>
                <Sparkles size={13} />
                {template ? `${template.name} (Rev ${template.revisionNumber})` : 'Prompt Preview'}
              </span>
              <button type="button" className="btn btn-primary" disabled={!canCopy} onClick={() => void handleCopy()}>
                {copied ? <Check size={15} /> : <Copy size={15} />}
                {copied ? 'Copied!' : 'Copy Customized Prompt'}
              </button>
            </div>

            {!projectName.trim() ? (
              <div className="stat-subtext" style={{ color: 'var(--color-peach-dark)' }}>
                Enter a Project Name above to enable copying.
              </div>
            ) : null}

            {copyError ? (
              <div className="validation-box validation-error" role="alert">{copyError}</div>
            ) : null}

            <pre
              className="prompt-preview-box"
              style={{ maxHeight: '34vh', overflowY: 'auto', fontSize: '0.8rem', whiteSpace: 'pre-wrap' }}
              tabIndex={0}
              aria-label="Customized project conversion prompt"
            >
              {renderedPrompt}
            </pre>
          </>
        )}
      </div>
    </Modal>
  );
}
