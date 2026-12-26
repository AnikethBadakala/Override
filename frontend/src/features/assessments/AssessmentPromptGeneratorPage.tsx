import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  AlertTriangle,
  ArrowLeft,
  Check,
  ClipboardCheck,
  Code2,
  Copy,
  MessageSquareText,
  RotateCcw,
  Sparkles,
} from 'lucide-react';
import { LoadingState, Toast } from '../../components/SharedUI';
import { fetchPublishedPrompt, fetchPublishedPrompts } from './promptApi';
import type { PublishedPromptDetail, PublishedPromptSummary } from './promptTypes';
import type { AssessmentCategory } from './assessmentTypes';
import './assessments.css';

const CATEGORY_OPTIONS: {
  id: AssessmentCategory;
  label: string;
  desc: string;
  icon: typeof ClipboardCheck;
}[] = [
  {
    id: 'mcq',
    label: 'MCQ',
    desc: 'Single & multiple-choice questions',
    icon: ClipboardCheck,
  },
  {
    id: 'code_snippets',
    label: 'Code Snippets',
    desc: 'Output prediction, debugging & behavior',
    icon: Code2,
  },
  {
    id: 'scenario_based',
    label: 'Scenario-Based',
    desc: 'Architecture, incidents & trade-offs',
    icon: MessageSquareText,
  },
];

const LANGUAGE_PRESETS = [
  'Language-independent',
  'C# / .NET',
  'TypeScript',
  'JavaScript',
  'Python',
  'Java',
  'Go',
  'SQL / PostgreSQL',
  'Rust',
  'C++',
  'Custom',
];

const DEFAULT_FOCUS_FALLBACK =
  'Cover the subject comprehensively across core concepts, practical engineering decisions, edge cases, performance, security, and production best practices.';

const PLACEHOLDER_REGEX = /\{\{([a-zA-Z][a-zA-Z0-9_]*)\}\}/g;
const REQUIRED_PLACEHOLDERS = new Set([
  'subject',
  'difficulty',
  'experienceYears',
  'questionCount',
  'programmingLanguage',
  'focusAreas',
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

export function AssessmentPromptGeneratorPage() {
  const [summaries, setSummaries] = useState<PublishedPromptSummary[]>([]);
  const [selectedCategory, setSelectedCategory] = useState<AssessmentCategory>('mcq');
  const [template, setTemplate] = useState<PublishedPromptDetail | null>(null);
  const [loadingSummaries, setLoadingSummaries] = useState(true);
  const [loadingTemplate, setLoadingTemplate] = useState(false);
  const [templateError, setTemplateError] = useState<string | null>(null);

  // Learner form state (difficulty & experienceYears are strictly independent!)
  const [subject, setSubject] = useState('');
  const [difficulty, setDifficulty] = useState<'Beginner' | 'Intermediate' | 'Advanced'>('Intermediate');
  const [experienceYears, setExperienceYears] = useState('3');
  const [questionCount, setQuestionCount] = useState('10');
  const [languageChoice, setLanguageChoice] = useState('Language-independent');
  const [customLanguage, setCustomLanguage] = useState('');
  const [focusAreas, setFocusAreas] = useState('');

  const [copied, setCopied] = useState(false);
  const [copyError, setCopyError] = useState<string | null>(null);
  const [toastMsg, setToastMsg] = useState<string | null>(null);

  useEffect(() => {
    const controller = new AbortController();
    setLoadingSummaries(true);
    fetchPublishedPrompts(controller.signal)
      .then((list) => setSummaries(list))
      .catch((err) => {
        if (!controller.signal.aborted) {
          setToastMsg(err instanceof Error ? err.message : 'Unable to load prompt templates.');
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoadingSummaries(false);
      });
    return () => controller.abort();
  }, []);

  const loadTemplate = useCallback(async (cat: AssessmentCategory, signal?: AbortSignal) => {
    setLoadingTemplate(true);
    setTemplateError(null);
    setTemplate(null);
    try {
      const detail = await fetchPublishedPrompt(cat, signal);
      setTemplate(detail);
    } catch (err) {
      if (!signal?.aborted) {
        setTemplateError(
          err instanceof Error
            ? err.message
            : 'This assessment prompt template is currently unavailable.',
        );
      }
    } finally {
      if (!signal?.aborted) setLoadingTemplate(false);
    }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    void loadTemplate(selectedCategory, controller.signal);
    return () => controller.abort();
  }, [selectedCategory, loadTemplate]);

  const maxQuestions = template?.maxQuestions ?? 100;

  // Validation
  const fieldErrors = useMemo(() => {
    const errs: string[] = [];
    if (!subject.trim()) {
      errs.push('Subject / Topic Name is required.');
    }
    const exp = Number(experienceYears);
    if (experienceYears.trim() === '' || Number.isNaN(exp) || exp < 0 || exp > 60) {
      errs.push('Years of experience must be a non-negative number (0 to 60).');
    }
    const qCount = Number(questionCount);
    if (
      questionCount.trim() === '' ||
      !Number.isInteger(qCount) ||
      qCount < 1 ||
      qCount > maxQuestions
    ) {
      errs.push(`Number of questions must be an integer between 1 and ${maxQuestions}.`);
    }
    if (languageChoice === 'Custom' && !customLanguage.trim()) {
      errs.push('Please enter a custom programming language or select another option.');
    }
    return errs;
  }, [subject, experienceYears, questionCount, maxQuestions, languageChoice, customLanguage]);

  const resolvedLanguage =
    languageChoice === 'Custom' ? customLanguage.trim() : languageChoice;

  const placeholderValues = useMemo<Record<string, string>>(() => {
    const values: Record<string, string> = {
      difficulty,
      programmingLanguage: resolvedLanguage || 'Language-independent',
      focusAreas: focusAreas.trim() ? focusAreas.trim() : DEFAULT_FOCUS_FALLBACK,
    };
    if (subject.trim()) values.subject = subject.trim();
    if (experienceYears.trim() !== '' && !Number.isNaN(Number(experienceYears)) && Number(experienceYears) >= 0) {
      values.experienceYears = experienceYears.trim();
    }
    const q = Number(questionCount);
    if (questionCount.trim() !== '' && Number.isInteger(q) && q >= 1 && q <= maxQuestions) {
      values.questionCount = String(q);
    }
    return values;
  }, [subject, difficulty, experienceYears, questionCount, maxQuestions, resolvedLanguage, focusAreas]);

  const renderedPrompt = useMemo(() => {
    if (!template) return '';
    return renderSafePrompt(template.templateContent, placeholderValues);
  }, [template, placeholderValues]);

  const unresolvedPlaceholders = useMemo(() => {
    if (!renderedPrompt) return [];
    return findUnresolvedPlaceholders(renderedPrompt);
  }, [renderedPrompt]);

  const canCopy =
    Boolean(template) && fieldErrors.length === 0 && unresolvedPlaceholders.length === 0;

  const handleCopy = async () => {
    setCopyError(null);
    if (!canCopy) return;
    try {
      await navigator.clipboard.writeText(renderedPrompt);
      setCopied(true);
      setToastMsg('Complete prompt copied to clipboard. Paste it into your preferred AI model.');
      window.setTimeout(() => setCopied(false), 2500);
    } catch {
      setCopyError(
        'Clipboard access was blocked by your browser. Please select all text inside the prompt box and copy manually (Ctrl+C / Cmd+C).',
      );
    }
  };

  const handleReset = () => {
    setSubject('');
    setDifficulty('Intermediate');
    setExperienceYears('3');
    setQuestionCount('10');
    setLanguageChoice('Language-independent');
    setCustomLanguage('');
    setFocusAreas('');
    setCopied(false);
    setCopyError(null);
  };

  return (
    <div className="page-stack">
      <div className="page-header-row">
        <div>
          <Link to="/assessments" className="btn btn-ghost" style={{ marginBottom: '0.5rem', paddingLeft: 0 }}>
            <ArrowLeft size={16} /> Back to Assessments
          </Link>
          <h1 className="page-title" style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
            <Sparkles size={22} /> Generate Assessment Prompt
          </h1>
          <p className="page-subtitle">
            Customize a ready-to-copy prompt for your preferred external AI model or agent.
            OVERRIDE does not generate questions internally or call external AI providers —
            simply paste the prompt externally, save the returned JSON, and upload it in Assessments.
          </p>
        </div>
      </div>

      {/* Category Selection */}
      <div className="prompt-cat-grid">
        {CATEGORY_OPTIONS.map(({ id, label, desc, icon: Icon }) => {
          const summary = summaries.find((s) => s.category === id);
          const unavailable = !loadingSummaries && summary && !summary.isAvailable;
          const active = selectedCategory === id;
          return (
            <button
              key={id}
              type="button"
              onClick={() => setSelectedCategory(id)}
              className={`bento-card prompt-cat-card ${active ? 'active' : ''}`}
            >
              <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', width: '100%' }}>
                <span style={{ display: 'inline-flex', alignItems: 'center', gap: '0.5rem', fontWeight: 700 }}>
                  <Icon size={18} /> {label}
                </span>
                {unavailable ? (
                  <span className="badge badge-danger">Unavailable</span>
                ) : summary?.revisionNumber ? (
                  <span className="badge badge-neutral">Rev {summary.revisionNumber}</span>
                ) : null}
              </div>
              <span className="stat-subtext" style={{ textAlign: 'left' }}>{desc}</span>
            </button>
          );
        })}
      </div>

      <div className="prompt-generator-layout">
        {/* Form Panel */}
        <section className="bento-card" style={{ padding: '1.25rem', display: 'flex', flexDirection: 'column', gap: '1rem' }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
            <h2 style={{ fontSize: '1rem', margin: 0 }}>Prompt Parameters</h2>
            <button type="button" className="btn btn-ghost" onClick={handleReset}>
              <RotateCcw size={15} /> Reset Fields
            </button>
          </div>

          <div className="form-field">
            <label className="form-label" htmlFor="prompt-subject">
              Subject / Topic Name <span style={{ color: 'var(--color-danger)' }}>*</span>
            </label>
            <input
              id="prompt-subject"
              type="text"
              className="form-input"
              maxLength={150}
              placeholder="e.g. Entity Framework Core, Kubernetes Networking, System Design"
              value={subject}
              onChange={(e) => setSubject(e.target.value)}
            />
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem' }}>
            <div className="form-field">
              <label className="form-label" htmlFor="prompt-difficulty">
                Difficulty <span style={{ color: 'var(--color-danger)' }}>*</span>
              </label>
              <select
                id="prompt-difficulty"
                className="form-input"
                value={difficulty}
                onChange={(e) => setDifficulty(e.target.value as 'Beginner' | 'Intermediate' | 'Advanced')}
              >
                <option value="Beginner">Beginner</option>
                <option value="Intermediate">Intermediate</option>
                <option value="Advanced">Advanced</option>
              </select>
            </div>

            <div className="form-field">
              <label className="form-label" htmlFor="prompt-experience">
                Years of Experience <span style={{ color: 'var(--color-danger)' }}>*</span>
              </label>
              <input
                id="prompt-experience"
                type="number"
                min={0}
                max={60}
                step="0.5"
                className="form-input"
                value={experienceYears}
                onChange={(e) => setExperienceYears(e.target.value)}
              />
            </div>
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem' }}>
            <div className="form-field">
              <label className="form-label" htmlFor="prompt-count">
                Number of Questions (1–{maxQuestions}) <span style={{ color: 'var(--color-danger)' }}>*</span>
              </label>
              <input
                id="prompt-count"
                type="number"
                min={1}
                max={maxQuestions}
                step={1}
                className="form-input"
                value={questionCount}
                onChange={(e) => setQuestionCount(e.target.value)}
              />
            </div>

            <div className="form-field">
              <label className="form-label" htmlFor="prompt-language">
                Programming Language
              </label>
              <select
                id="prompt-language"
                className="form-input"
                value={languageChoice}
                onChange={(e) => setLanguageChoice(e.target.value)}
              >
                {LANGUAGE_PRESETS.map((lang) => (
                  <option key={lang} value={lang}>
                    {lang}
                  </option>
                ))}
              </select>
            </div>
          </div>

          {languageChoice === 'Custom' ? (
            <div className="form-field">
              <label className="form-label" htmlFor="prompt-custom-lang">
                Custom Programming Language <span style={{ color: 'var(--color-danger)' }}>*</span>
              </label>
              <input
                id="prompt-custom-lang"
                type="text"
                maxLength={100}
                className="form-input"
                placeholder="e.g. Elixir, Scala, Terraform HCL"
                value={customLanguage}
                onChange={(e) => setCustomLanguage(e.target.value)}
              />
            </div>
          ) : null}

          <div className="form-field">
            <label className="form-label" htmlFor="prompt-focus">
              Focus Areas <span className="stat-subtext">(optional)</span>
            </label>
            <textarea
              id="prompt-focus"
              className="form-input"
              rows={3}
              maxLength={1000}
              placeholder="e.g. Change tracking, split queries, concurrency tokens. Leave blank for comprehensive subject coverage."
              value={focusAreas}
              onChange={(e) => setFocusAreas(e.target.value)}
            />
          </div>

          {fieldErrors.length > 0 ? (
            <div className="validation-box validation-error" role="alert">
              <div style={{ display: 'flex', alignItems: 'center', gap: '0.4rem', fontWeight: 600 }}>
                <AlertTriangle size={15} /> Complete required fields before copying
              </div>
              <ul style={{ margin: '0.4rem 0 0 1.2rem', padding: 0 }}>
                {fieldErrors.map((err) => (
                  <li key={err}>{err}</li>
                ))}
              </ul>
            </div>
          ) : null}

          {unresolvedPlaceholders.length > 0 && fieldErrors.length === 0 ? (
            <div className="validation-box validation-error" role="alert">
              Unresolved placeholders detected: {unresolvedPlaceholders.join(', ')}
            </div>
          ) : null}

          <p className="stat-subtext" style={{ margin: 0 }}>
            Difficulty and professional experience are independent inputs and do not override each other.
          </p>
        </section>

        {/* Prompt Output Panel */}
        <section className="bento-card" style={{ padding: '1.25rem', display: 'flex', flexDirection: 'column', gap: '0.85rem', minWidth: 0 }}>
          <div style={{ display: 'flex', flexWrap: 'wrap', justifyContent: 'space-between', alignItems: 'center', gap: '0.5rem' }}>
            <div>
              <h2 style={{ fontSize: '1rem', margin: 0 }}>
                {template ? `${template.name} (Rev ${template.revisionNumber})` : 'Customized Prompt Preview'}
              </h2>
              {template ? (
                <p className="stat-subtext" style={{ margin: '0.2rem 0 0' }}>
                  {renderedPrompt.length.toLocaleString()} characters · Plain-text preview (no code execution)
                </p>
              ) : null}
            </div>

            <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
              <button
                type="button"
                className="btn btn-primary"
                disabled={!canCopy}
                onClick={() => void handleCopy()}
              >
                {copied ? <Check size={16} /> : <Copy size={16} />}
                {copied ? 'Copied!' : 'Copy Prompt'}
              </button>
            </div>
          </div>

          {copyError ? (
            <div className="validation-box validation-error" role="alert">
              {copyError}
            </div>
          ) : null}

          {loadingTemplate ? (
            <LoadingState label="Loading prompt template..." />
          ) : templateError ? (
            <div className="validation-box validation-error" role="alert">
              <AlertTriangle size={16} /> {templateError}
            </div>
          ) : (
            <pre className="prompt-preview-box" tabIndex={0} aria-label="Customized assessment prompt">
              {renderedPrompt}
            </pre>
          )}
        </section>
      </div>

      {toastMsg ? <Toast message={toastMsg} onDismiss={() => setToastMsg(null)} /> : null}
    </div>
  );
}
