import { useRef, useState, type ChangeEvent } from 'react';
import {
  AlertTriangle,
  CheckCircle2,
  Database,
  Eye,
  FileJson,
  ShieldAlert,
  Upload,
} from 'lucide-react';
import capLessonRaw from '../../data/mock/cap-theorem.mock.json';
import { CATALOG_STATS } from '../../data/mockCatalog';
import {
  MOCK_IMPORT_HISTORY,
  MOCK_TOPIC_SUGGESTIONS,
} from '../../data/mockDashboard';
import {
  validateLessonJson,
  type LessonValidationResult,
} from '../../lib/lessonValidator';
import type { LessonDocument } from '../../types/lesson';
import { StatCard } from '../../components/dashboard/StatCard';
import { Modal } from '../../components/shared/Modal';
import { Toast } from '../../components/shared/Toast';
import { ContentBlockRenderer } from '../../components/workspace/ContentBlockRenderer';
import './admin.css';

export function AdminPage() {
  const fileInputRef = useRef<HTMLInputElement>(null);
  const [fileName, setFileName] = useState<string | null>(null);
  const [parsedLesson, setParsedLesson] = useState<LessonDocument | null>(null);
  const [validation, setValidation] = useState<LessonValidationResult | null>(null);
  const [previewOpen, setPreviewOpen] = useState(false);
  const [toastMsg, setToastMsg] = useState<string | null>(null);

  const loadJsonContent = (name: string, text: string) => {
    setFileName(name);
    try {
      const parsed: unknown = JSON.parse(text);
      const result = validateLessonJson(parsed);
      setValidation(result);
      setParsedLesson(result.valid ? (parsed as LessonDocument) : null);
    } catch (err) {
      setParsedLesson(null);
      setValidation({
        valid: false,
        errors: [
          `Invalid JSON syntax: ${err instanceof Error ? err.message : 'Unable to parse file.'}`,
        ],
        warnings: [],
      });
    }
  };

  const handleFileChange = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    const text = await file.text();
    loadJsonContent(file.name, text);
    e.target.value = '';
  };

  const handleLoadPilotSample = () => {
    loadJsonContent('sample-lesson.json (pilot)', JSON.stringify(capLessonRaw, null, 2));
  };

  return (
    <div className="library-page">
      <header className="page-header">
        <div>
          <h1>Admin</h1>
          <p className="page-subtitle">
            Catalog overview, lesson JSON validation preview, draft management, and import history.
          </p>
        </div>
        <span className="badge badge-warning">
          <ShieldAlert size={13} />
          Mocked Admin UI (No Auth Yet)
        </span>
      </header>

      <div className="admin-banner">
        <strong>Phase 2 Notice:</strong>
        <span>
          File validation, preview, draft/published states, and persistence are{' '}
          <strong>mocked locally</strong> in the browser. Production authorization and transactional
          publishing will run server-side in a later phase.
        </span>
      </div>

      <div className="stats-row">
        <StatCard
          label="Catalog Tracks"
          value={CATALOG_STATS.tracks}
          subtext={`${CATALOG_STATS.modules} modules`}
          icon={<Database size={20} />}
          tone="lavender"
        />
        <StatCard
          label="Catalog Topics"
          value={CATALOG_STATS.topics.toLocaleString()}
          subtext={`${CATALOG_STATS.subtopics.toLocaleString()} subtopics`}
          icon={<FileJson size={20} />}
          tone="peach"
        />
        <StatCard
          label="Published Lessons"
          value={CATALOG_STATS.availableLessons}
          subtext="CAP Theorem pilot"
          icon={<CheckCircle2 size={20} />}
          tone="lavender"
        />
        <StatCard
          label="Source Records"
          value={CATALOG_STATS.sourceRecordsExcluded.toLocaleString()}
          subtext="Provenance only"
          icon={<AlertTriangle size={20} />}
          tone="neutral"
        />
      </div>

      <section className="bento-card">
        <div className="bento-card-header">
          <h2>Lesson JSON Upload & Preview (Mock Validator)</h2>
          <button
            type="button"
            className="btn btn-secondary"
            onClick={handleLoadPilotSample}
          >
            Load Pilot CAP JSON
          </button>
        </div>

        <div className="upload-zone">
          <Upload size={26} style={{ color: 'var(--color-lavender)' }} />
          <h3>Select a lesson JSON file</h3>
          <p>
            Validates structure against the V1.0 lesson contract rules (required fields, ID
            patterns, unique IDs, known block types, supported simulations, assessment range).
            Never executes uploaded HTML or scripts.
          </p>
          <input
            ref={fileInputRef}
            type="file"
            accept=".json,application/json"
            onChange={(e) => void handleFileChange(e)}
            className="sr-only"
            aria-label="Upload lesson JSON file"
          />
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => fileInputRef.current?.click()}
          >
            Choose JSON File
          </button>
        </div>

        {validation ? (
          <div className="validation-panel" style={{ marginTop: '1rem' }}>
            <div className="bento-card-header" style={{ marginBottom: 0 }}>
              <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', flexWrap: 'wrap' }}>
                <span className={`badge ${validation.valid ? 'badge-success' : 'badge-danger'}`}>
                  {validation.valid ? 'Client Validation Passed' : 'Validation Failed'}
                </span>
                <strong>{fileName}</strong>
              </div>

              {validation.valid && parsedLesson ? (
                <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
                  <button
                    type="button"
                    className="btn btn-secondary"
                    onClick={() => setPreviewOpen(true)}
                  >
                    <Eye size={14} /> Preview Lesson
                  </button>
                  <button
                    type="button"
                    className="btn btn-primary"
                    onClick={() =>
                      setToastMsg(
                        'Mock publish simulated only — server-side publishing arrives in Phase 3+.',
                      )
                    }
                  >
                    Simulate Publish (Mock)
                  </button>
                </div>
              ) : null}
            </div>

            {validation.summary ? (
              <div className="topic-meta-row">
                <span>Topic: {validation.summary.title}</span>
                <span>ID: {validation.summary.topicId}</span>
                <span>Rev: {validation.summary.revision}</span>
                <span>Levels: {validation.summary.levelCount}</span>
                <span>Sections: {validation.summary.sectionCount}</span>
                <span>Blocks: {validation.summary.blockCount}</span>
                <span>Questions: {validation.summary.questionCount}</span>
              </div>
            ) : null}

            {validation.errors.length > 0 ? (
              <ul className="validation-list errors">
                {validation.errors.map((err) => (
                  <li key={err}>{err}</li>
                ))}
              </ul>
            ) : null}

            {validation.warnings.length > 0 ? (
              <ul className="validation-list warnings">
                {validation.warnings.map((warn) => (
                  <li key={warn}>{warn}</li>
                ))}
              </ul>
            ) : null}
          </div>
        ) : null}
      </section>

      <div className="bento-grid-main">
        <section className="bento-card span-7">
          <div className="bento-card-header">
            <h2>Import History (Mock)</h2>
            <span className="badge badge-neutral">Draft & Published</span>
          </div>
          <div className="data-table-wrap">
            <table className="data-table">
              <thead>
                <tr>
                  <th>Topic ID</th>
                  <th>Title</th>
                  <th>Rev</th>
                  <th>Status</th>
                  <th>Note</th>
                </tr>
              </thead>
              <tbody>
                {MOCK_IMPORT_HISTORY.map((row) => (
                  <tr key={row.id}>
                    <td>
                      <code>{row.topicId}</code>
                    </td>
                    <td>
                      <strong>{row.title}</strong>
                    </td>
                    <td>{row.revision}</td>
                    <td>
                      <span
                        className={`badge ${
                          row.status === 'Published' ? 'badge-success' : 'badge-peach'
                        }`}
                      >
                        {row.status}
                      </span>
                    </td>
                    <td>{row.importedAt}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>

        <section className="bento-card span-5">
          <div className="bento-card-header">
            <h2>Topic Suggestions (Mock)</h2>
          </div>
          <div className="revision-list">
            {MOCK_TOPIC_SUGGESTIONS.map((sug) => (
              <div key={sug.id} className="revision-item">
                <div className="revision-info">
                  <strong>{sug.title}</strong>
                  <span>
                    {sug.track} · {sug.votes} votes
                  </span>
                </div>
                <span className="badge badge-lavender">{sug.status}</span>
              </div>
            ))}
          </div>
        </section>
      </div>

      <Modal
        open={previewOpen && parsedLesson !== null}
        title={parsedLesson ? `Preview: ${parsedLesson.title} (Rev ${parsedLesson.revision})` : 'Preview'}
        onClose={() => setPreviewOpen(false)}
      >
        {parsedLesson ? (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
            <p className="page-subtitle">
              Rendering first section of <strong>{parsedLesson.levels[0]?.level}</strong> level
              using safe content block renderer:
            </p>
            {parsedLesson.levels[0]?.sections[0]?.blocks.map((block) => (
              <ContentBlockRenderer key={block.id} block={block} />
            ))}
            <pre className="preview-json">{JSON.stringify(parsedLesson, null, 2)}</pre>
          </div>
        ) : null}
      </Modal>

      {toastMsg ? (
        <Toast message={toastMsg} tone="info" onDismiss={() => setToastMsg(null)} />
      ) : null}
    </div>
  );
}
