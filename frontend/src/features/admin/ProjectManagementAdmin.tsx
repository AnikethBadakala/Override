import { useCallback, useEffect, useState, type FormEvent } from 'react';
import {
  Archive,
  ArchiveRestore,
  Copy,
  Download,
  FileJson,
  FolderGit2,
  History,
  Plus,
  RefreshCw,
  Send,
  Sparkles,
  Trash2,
  Upload,
} from 'lucide-react';
import {
  archiveAdminProject,
  archiveAdminProjectCategory,
  createAdminProjectCategory,
  deleteProjectContent,
  fetchAdminProjectCategories,
  fetchAdminProjectRevisions,
  fetchAdminProjects,
  fetchProjectDeleteImpact,
  getSourceMarkdownDownloadUrl,
  importNewProject,
  importProjectRevision,
  publishProjectRevision,
  unpublishProjectRevision,
  updateAdminProjectCategory,
  uploadProjectPackage,
  validateProjectUpload,
} from '../projects/projectApi';
import type {
  AdminProjectRevisionItem,
  AdminProjectSummary,
  ProjectCategoryItem,
} from '../projects/projectTypes';
import { EmptyState, LoadingState, Modal } from '../../components/SharedUI';
import { ProjectConversionPromptAdmin } from './ProjectConversionPromptAdmin';

type SubTab = 'manage' | 'import' | 'categories' | 'prompt';

const TAGGED_MARKDOWN_TEMPLATE = `---
formatVersion: "1.0"
title: "Sample Project Title"
shortDescription: "Short summary of what learners will build locally."
category: "RAG Engineering"
difficulty: intermediate
estimatedHours: 8
tags: [ai, rag, local]
technologies: [Ollama, React, Docker, PostgreSQL]
hasZeroCostPath: true
objectives:
  - "Design and build a complete dual-language AI pipeline locally."
  - "Verify functionality, security, and evaluation metrics."
dotnetSummary: "ASP.NET Core Web API implementation with xUnit tests and React frontend."
pythonSummary: "FastAPI implementation with pytest tests and React frontend."
---

<!-- @section: overview -->

# Project Overview

Describe the problem statement and high-level solution.

<!-- @section: prerequisites -->

# Prerequisite Knowledge

## Core Concepts
- **Embeddings**: Numeric vector representations of text meaning.
- **Chunking**: Splitting documents into retrieval-sized windows.

<!-- @section: cost-guide -->

# Zero-Cost Implementation Guide

| Tool | Tier | Local Alternative | Notes |
| --- | --- | --- | --- |
| Ollama | open-source | Ollama local daemon | Free local inference |

<!-- @milestone: architecture | scope: common | phase: Design | estimatedMinutes: 20 -->

# System Architecture

<!-- @task: design-data-flow -->

## Design the Data Flow

\`\`\`mermaid
flowchart LR
  UI["React UI"] --> API[".NET or Python API"]
  API --> DB["PostgreSQL"]
\`\`\`

<!-- @milestone: api-dotnet | scope: dotnet | phase: Development | estimatedMinutes: 45 -->

# Build the .NET API

<!-- @task: dotnet-health -->

## Create Health Endpoint

\`\`\`csharp
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
\`\`\`

<!-- @expected-output: Health Response -->
\`\`\`json
{ "status": "ok" }
\`\`\`

<!-- @milestone: api-python | scope: python | phase: Development | estimatedMinutes: 45 -->

# Build the Python API

<!-- @task: python-health -->

## Create Health Endpoint

\`\`\`python
from fastapi import FastAPI
app = FastAPI()

@app.get("/health")
def health():
    return {"status": "ok"}
\`\`\`

<!-- @expected-output: Health Response -->
\`\`\`json
{"status": "ok"}
\`\`\`

<!-- @milestone: challenge | scope: common | phase: Extension -->

# Independent Challenge

<!-- @task: extend-citations | optional: true -->

## Add Source Citations

<!-- @challenge: Return Structured Citations -->
Extend the API response to include source metadata for every answer.
Requirements:
- Include source name and chunk index.
Constraints:
- Do not use any paid external APIs.
Hints:
- Store metadata alongside the chunk record.
Solution:
Project metadata columns into the API response DTO.
`;

function statusBadge(status: string): string {
  switch (status) {
    case 'Published':
      return 'badge-success';
    case 'Draft':
      return 'badge-peach';
    case 'Deleted':
      return 'badge-danger';
    default:
      return 'badge-neutral';
  }
}

export function ProjectManagementAdmin({ onNotify }: { onNotify: (msg: string) => void }) {
  const [subTab, setSubTab] = useState<SubTab>('manage');
  const [categories, setCategories] = useState<ProjectCategoryItem[]>([]);
  const [projects, setProjects] = useState<AdminProjectSummary[]>([]);
  const [loading, setLoading] = useState(true);
  const [busyId, setBusyId] = useState<string | null>(null);

  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [categoryFilter, setCategoryFilter] = useState('');

  // Import state
  const [importMode, setImportMode] = useState<'create' | 'update'>('create');
  const [targetProjectId, setTargetProjectId] = useState('');
  const [importCatId, setImportCatId] = useState('');
  const [projectFile, setProjectFile] = useState<File | null>(null);
  const [dotnetZip, setDotnetZip] = useState<File | null>(null);
  const [pythonZip, setPythonZip] = useState<File | null>(null);
  const [resourceFiles, setResourceFiles] = useState<File[]>([]);
  const [confirmDuplicate, setConfirmDuplicate] = useState(false);
  const [importBusy, setImportBusy] = useState<'validate' | 'import' | null>(null);
  const [validationRes, setValidationRes] = useState<Awaited<ReturnType<typeof validateProjectUpload>> | null>(null);
  const [importMsg, setImportMsg] = useState<string | null>(null);

  // Category form state
  const [catName, setCatName] = useState('');
  const [catDesc, setCatDesc] = useState('');
  const [editingCatId, setEditingCatId] = useState<string | null>(null);

  // Revisions modal
  const [revProject, setRevProject] = useState<AdminProjectSummary | null>(null);
  const [revisions, setRevisions] = useState<AdminProjectRevisionItem[]>([]);
  const [revLoading, setRevLoading] = useState(false);

  // Delete Content modal
  const [deleteTarget, setDeleteTarget] = useState<AdminProjectSummary | null>(null);
  const [deleteImpact, setDeleteImpact] = useState<Awaited<ReturnType<typeof fetchProjectDeleteImpact>> | null>(null);
  const [confirmTitle, setConfirmTitle] = useState('');
  const [deleteReason, setDeleteReason] = useState('');
  const [deleting, setDeleting] = useState(false);

  const loadAll = useCallback(async () => {
    setLoading(true);
    try {
      const [cats, projs] = await Promise.all([
        fetchAdminProjectCategories(true),
        fetchAdminProjects({
          search: search.trim() || undefined,
          categoryId: categoryFilter || undefined,
          status: statusFilter || undefined,
        }),
      ]);
      setCategories(cats);
      setProjects(projs);
      if (!importCatId && cats.length > 0) {
        const firstActive = cats.find((c) => !c.isArchived) ?? cats[0];
        setImportCatId(firstActive.id);
      }
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unable to load AI Project Lab admin data.');
    } finally {
      setLoading(false);
    }
  }, [search, categoryFilter, statusFilter, importCatId, onNotify]);

  useEffect(() => {
    void loadAll();
  }, [loadAll]);

  const openRevisions = async (proj: AdminProjectSummary) => {
    setRevProject(proj);
    setRevLoading(true);
    try {
      setRevisions(await fetchAdminProjectRevisions(proj.id));
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unable to load project revisions.');
    } finally {
      setRevLoading(false);
    }
  };

  const handleValidate = async () => {
    if (!projectFile) return;
    setImportBusy('validate');
    setImportMsg(null);
    try {
      const res = await validateProjectUpload(projectFile, importMode === 'update' ? targetProjectId || undefined : undefined);
      setValidationRes(res);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Validation failed.');
    } finally {
      setImportBusy(null);
    }
  };

  const handleImport = async () => {
    if (!projectFile) return;
    setImportBusy('import');
    setImportMsg(null);
    try {
      if (importMode === 'create') {
        if (!importCatId) {
          onNotify('Select a project category before importing.');
          return;
        }
        const res = await importNewProject({
          categoryId: importCatId,
          projectFile,
          dotnetZip,
          pythonZip,
          resources: resourceFiles,
          confirmDuplicate,
        });
        setImportMsg(res.message);
        onNotify(res.message);
      } else {
        if (!targetProjectId) {
          onNotify('Select an existing project to update.');
          return;
        }
        const res = await importProjectRevision(targetProjectId, {
          projectFile,
          dotnetZip,
          pythonZip,
          resources: resourceFiles,
        });
        setImportMsg(res.message);
        onNotify(res.message);
      }
      setProjectFile(null);
      setDotnetZip(null);
      setPythonZip(null);
      setResourceFiles([]);
      setValidationRes(null);
      setConfirmDuplicate(false);
      await loadAll();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Project import failed.');
    } finally {
      setImportBusy(null);
    }
  };

  const handleCopyTemplate = async () => {
    try {
      await navigator.clipboard.writeText(TAGGED_MARKDOWN_TEMPLATE);
      onNotify('Tagged Markdown template copied to clipboard.');
    } catch {
      onNotify('Clipboard access blocked. Use Download Sample instead.');
    }
  };

  const handleDownloadSample = () => {
    const blob = new Blob([TAGGED_MARKDOWN_TEMPLATE], { type: 'text/markdown;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'override-project-sample-v1.md';
    a.click();
    URL.revokeObjectURL(url);
  };

  const handleSaveCategory = async (e: FormEvent) => {
    e.preventDefault();
    if (!catName.trim()) return;
    try {
      if (editingCatId) {
        await updateAdminProjectCategory(editingCatId, { name: catName.trim(), description: catDesc.trim() || null });
        onNotify('Project category updated.');
      } else {
        await createAdminProjectCategory({ name: catName.trim(), description: catDesc.trim() || null });
        onNotify('Project category created.');
      }
      setCatName('');
      setCatDesc('');
      setEditingCatId(null);
      await loadAll();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Failed to save category.');
    }
  };

  const handleUploadPackageToRev = async (revisionId: string, file: File, language: 'dotnet' | 'python') => {
    setBusyId(revisionId);
    try {
      await uploadProjectPackage(revisionId, file, 'source', language, `${language}-source`);
      onNotify(`Uploaded ${language} source ZIP.`);
      if (revProject) await openRevisions(revProject);
      await loadAll();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Failed to upload package.');
    } finally {
      setBusyId(null);
    }
  };

  const handlePublish = async (revisionId: string) => {
    setBusyId(revisionId);
    try {
      await publishProjectRevision(revisionId);
      onNotify('Project revision published.');
      if (revProject) await openRevisions(revProject);
      await loadAll();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Publish failed.');
    } finally {
      setBusyId(null);
    }
  };

  const handleUnpublish = async (revisionId: string) => {
    setBusyId(revisionId);
    try {
      await unpublishProjectRevision(revisionId);
      onNotify('Project revision unpublished.');
      if (revProject) await openRevisions(revProject);
      await loadAll();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unpublish failed.');
    } finally {
      setBusyId(null);
    }
  };

  const openDeleteModal = async (proj: AdminProjectSummary) => {
    setDeleteTarget(proj);
    setDeleteImpact(null);
    setConfirmTitle('');
    setDeleteReason('');
    try {
      setDeleteImpact(await fetchProjectDeleteImpact(proj.id));
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unable to load deletion impact.');
    }
  };

  const handleConfirmDelete = async () => {
    if (!deleteTarget) return;
    setDeleting(true);
    try {
      const res = await deleteProjectContent(deleteTarget.id, confirmTitle.trim(), deleteReason.trim());
      onNotify(`Deleted ${res.deletedRevisions} revision(s) and ${res.deletedPackages} package(s). Learner history preserved.`);
      setDeleteTarget(null);
      await loadAll();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Delete failed.');
    } finally {
      setDeleting(false);
    }
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      <div className="admin-tabs" role="tablist" aria-label="Project Management sections">
        <button type="button" role="tab" aria-selected={subTab === 'manage'} className={`admin-tab ${subTab === 'manage' ? 'active' : ''}`} onClick={() => setSubTab('manage')}>
          <FolderGit2 size={15} /> Manage Projects
        </button>
        <button type="button" role="tab" aria-selected={subTab === 'import'} className={`admin-tab ${subTab === 'import' ? 'active' : ''}`} onClick={() => setSubTab('import')}>
          <Upload size={15} /> Import Project
        </button>
        <button type="button" role="tab" aria-selected={subTab === 'categories'} className={`admin-tab ${subTab === 'categories' ? 'active' : ''}`} onClick={() => setSubTab('categories')}>
          <Plus size={15} /> Categories
        </button>
        <button type="button" role="tab" aria-selected={subTab === 'prompt'} className={`admin-tab ${subTab === 'prompt' ? 'active' : ''}`} onClick={() => setSubTab('prompt')}>
          <Sparkles size={15} /> Conversion Prompt
        </button>
      </div>

      {subTab === 'manage' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Manage AI Projects ({projects.length})</h2>
            <button type="button" className="btn btn-secondary" onClick={() => void loadAll()}>
              <RefreshCw size={14} /> Refresh
            </button>
          </div>

          <div className="filter-toolbar" style={{ marginBottom: '0.85rem' }}>
            <input type="search" className="form-input" placeholder="Search project title..." value={search} onChange={(e) => setSearch(e.target.value)} />
            <select className="form-input" value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)}>
              <option value="">All Statuses</option>
              <option value="Published">Published</option>
              <option value="Draft">Draft</option>
              <option value="Archived">Archived</option>
              <option value="Deleted">Deleted Content</option>
            </select>
            <select className="form-input" value={categoryFilter} onChange={(e) => setCategoryFilter(e.target.value)}>
              <option value="">All Categories</option>
              {categories.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select>
          </div>

          {loading ? (
            <LoadingState label="Loading projects..." />
          ) : projects.length === 0 ? (
            <EmptyState title="No AI projects yet" description="Use Import Project to upload a Project Schema V1.0 JSON file and source code ZIPs." />
          ) : (
            <div className="data-table-wrap">
              <table className="data-table">
                <thead>
                  <tr>
                    <th>Project</th>
                    <th>Category</th>
                    <th>Difficulty</th>
                    <th>Status</th>
                    <th>Packages</th>
                    <th>Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {projects.map((p) => (
                    <tr key={p.id}>
                      <td>
                        <strong>{p.title}</strong>
                        <div className="stat-subtext">
                          {p.activePublishedRevision ? `Published Rev ${p.activePublishedRevision}` : 'No published'}
                          {p.latestDraftRevision ? ` · Draft Rev ${p.latestDraftRevision}` : ''}
                        </div>
                      </td>
                      <td>{p.categoryName}</td>
                      <td style={{ textTransform: 'capitalize' }}>{p.difficulty}</td>
                      <td><span className={`badge ${statusBadge(p.contentStatus)}`}>{p.contentStatus}</span></td>
                      <td>
                        <div style={{ display: 'flex', gap: '0.25rem', flexWrap: 'wrap' }}>
                          <span className={`badge ${p.hasDotNetPackage ? 'badge-success' : 'badge-neutral'}`}>
                            {p.hasDotNetPackage ? '.NET ZIP' : '.NET (Guide only)'}
                          </span>
                          <span className={`badge ${p.hasPythonPackage ? 'badge-success' : 'badge-neutral'}`}>
                            {p.hasPythonPackage ? 'Python ZIP' : 'Python (Guide only)'}
                          </span>
                        </div>
                      </td>
                      <td>
                        <div style={{ display: 'flex', gap: '0.35rem', flexWrap: 'wrap' }}>
                          <button type="button" className="btn btn-secondary" onClick={() => { setImportMode('update'); setTargetProjectId(p.id); setSubTab('import'); }}>
                            <Upload size={13} /> Update
                          </button>
                          {p.totalRevisions > 0 ? (
                            <button type="button" className="btn btn-secondary" onClick={() => void openRevisions(p)}>
                              <History size={13} /> History ({p.totalRevisions})
                            </button>
                          ) : null}
                          {!p.isContentDeleted ? (
                            <button
                              type="button"
                              className="btn btn-secondary"
                              onClick={() => void archiveAdminProject(p.id, !p.isArchived).then(() => { onNotify(p.isArchived ? 'Project restored.' : 'Project archived.'); return loadAll(); })}
                            >
                              {p.isArchived ? <ArchiveRestore size={13} /> : <Archive size={13} />}
                              {p.isArchived ? 'Restore' : 'Archive'}
                            </button>
                          ) : null}
                          {!p.isContentDeleted ? (
                            <button type="button" className="btn btn-secondary" style={{ color: 'var(--color-danger)' }} onClick={() => void openDeleteModal(p)}>
                              <Trash2 size={13} /> Delete
                            </button>
                          ) : null}
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      ) : null}

      {subTab === 'import' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Import AI Project (Tagged Markdown or JSON V1.0)</h2>
            <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap', alignItems: 'center' }}>
              <button type="button" className="btn btn-secondary" onClick={() => void handleCopyTemplate()}>
                <Copy size={13} /> Copy Template
              </button>
              <button type="button" className="btn btn-secondary" onClick={handleDownloadSample}>
                <Download size={13} /> Download Sample
              </button>
              <span className="badge badge-lavender">Upload → Validate → Draft → Publish</span>
            </div>
          </div>

          <div className="admin-tabs" style={{ marginBottom: '1rem' }}>
            <button type="button" className={`admin-tab ${importMode === 'create' ? 'active' : ''}`} onClick={() => { setImportMode('create'); setValidationRes(null); setImportMsg(null); setConfirmDuplicate(false); }}>
              Create New Project
            </button>
            <button type="button" className={`admin-tab ${importMode === 'update' ? 'active' : ''}`} onClick={() => { setImportMode('update'); setValidationRes(null); setImportMsg(null); setConfirmDuplicate(false); }}>
              Update Existing Project
            </button>
          </div>

          <div className="admin-create-form" style={{ marginBottom: '1rem' }}>
            {importMode === 'create' ? (
              <div className="admin-form-field">
                <label htmlFor="proj-cat">Project Category</label>
                <select id="proj-cat" value={importCatId} onChange={(e) => setImportCatId(e.target.value)}>
                  <option value="">Select category</option>
                  {categories.filter((c) => !c.isArchived).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
                </select>
              </div>
            ) : (
              <div className="admin-form-field">
                <label htmlFor="proj-target">Target Project</label>
                <select id="proj-target" value={targetProjectId} onChange={(e) => setTargetProjectId(e.target.value)}>
                  <option value="">Choose existing project</option>
                  {projects.map((p) => <option key={p.id} value={p.id}>{p.title} ({p.id})</option>)}
                </select>
              </div>
            )}

            <div className="admin-form-field">
              <label htmlFor="proj-json">Tagged Markdown (.md/.markdown) or JSON (required, max 5 MB)</label>
              <input
                id="proj-json"
                type="file"
                accept=".json,.md,.markdown,application/json,text/markdown"
                onChange={(e) => { setProjectFile(e.target.files?.[0] ?? null); setValidationRes(null); }}
              />
            </div>

            <div className="admin-form-field">
              <label htmlFor="proj-dotnet">C#/.NET Source ZIP (optional, max 15 MB)</label>
              <input id="proj-dotnet" type="file" accept=".zip,application/zip" onChange={(e) => setDotnetZip(e.target.files?.[0] ?? null)} />
            </div>

            <div className="admin-form-field">
              <label htmlFor="proj-python">Python Source ZIP (optional, max 15 MB)</label>
              <input id="proj-python" type="file" accept=".zip,application/zip" onChange={(e) => setPythonZip(e.target.files?.[0] ?? null)} />
            </div>

            <div className="admin-form-field">
              <label htmlFor="proj-resources">Supporting Resources (optional, max 10 MB each)</label>
              <input id="proj-resources" type="file" multiple onChange={(e) => setResourceFiles(Array.from(e.target.files ?? []))} />
            </div>
          </div>

          <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
            <button type="button" className="btn btn-secondary" disabled={!projectFile || importBusy !== null} onClick={() => void handleValidate()}>
              <FileJson size={14} /> {importBusy === 'validate' ? 'Validating...' : 'Validate Document'}
            </button>
            <button type="button" className="btn btn-primary" disabled={!projectFile || importBusy !== null} onClick={() => void handleImport()}>
              <Upload size={14} /> {importBusy === 'import' ? 'Importing...' : 'Import as Draft'}
            </button>
          </div>

          {importMode === 'create' && validationRes?.duplicateWarnings && validationRes.duplicateWarnings.length > 0 ? (
            <label style={{ display: 'flex', gap: '0.45rem', alignItems: 'center', marginTop: '0.85rem', fontSize: '0.88rem' }}>
              <input type="checkbox" checked={confirmDuplicate} onChange={(e) => setConfirmDuplicate(e.target.checked)} />
              I confirm I intentionally want to create a separate project with a matching title.
            </label>
          ) : null}

          {importMsg ? <div className="validation-panel" style={{ marginTop: '0.85rem' }}><strong>{importMsg}</strong></div> : null}

          {validationRes ? (
            <div className="validation-panel" style={{ marginTop: '0.85rem' }}>
              <span className={`badge ${validationRes.valid ? 'badge-success' : 'badge-danger'}`}>
                {validationRes.valid ? 'Valid Project Schema V1.0' : 'Validation Failed'}
              </span>
              {validationRes.summary ? (
                <div className="topic-meta-row" style={{ marginTop: '0.45rem' }}>
                  <span><strong>{validationRes.summary.title}</strong></span>
                  <span>{validationRes.summary.difficulty}</span>
                  <span>~{validationRes.summary.estimatedHours}h</span>
                  <span>{validationRes.summary.prerequisiteGroupCount} prereq groups</span>
                  <span>{validationRes.summary.milestoneCount} milestones</span>
                  <span>{validationRes.summary.taskCount} tasks</span>
                </div>
              ) : null}
              {validationRes.errors.length > 0 ? (
                <ul className="validation-list errors">{validationRes.errors.map((e, i) => <li key={i}>{e}</li>)}</ul>
              ) : null}
              {validationRes.warnings.length > 0 ? (
                <ul className="validation-list warnings">{validationRes.warnings.map((w, i) => <li key={i}>{w}</li>)}</ul>
              ) : null}
            </div>
          ) : null}
        </section>
      ) : null}

      {subTab === 'categories' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Project Categories</h2>
          </div>
          <form className="admin-create-form" onSubmit={(e) => void handleSaveCategory(e)} style={{ marginBottom: '1rem' }}>
            <div className="admin-form-field">
              <label htmlFor="pcat-name">{editingCatId ? 'Edit Category Name' : 'New Category Name'}</label>
              <input id="pcat-name" required value={catName} onChange={(e) => setCatName(e.target.value)} placeholder="e.g. RAG Engineering, Agentic AI" />
            </div>
            <div className="admin-form-field">
              <label htmlFor="pcat-desc">Description</label>
              <input id="pcat-desc" value={catDesc} onChange={(e) => setCatDesc(e.target.value)} placeholder="Short summary" />
            </div>
            <div style={{ display: 'flex', gap: '0.4rem', alignItems: 'flex-end' }}>
              <button type="submit" className="btn btn-primary"><Plus size={14} /> {editingCatId ? 'Save' : 'Add Category'}</button>
              {editingCatId ? <button type="button" className="btn btn-secondary" onClick={() => { setEditingCatId(null); setCatName(''); setCatDesc(''); }}>Cancel</button> : null}
            </div>
          </form>

          <div className="data-table-wrap">
            <table className="data-table">
              <thead><tr><th>Name</th><th>Projects</th><th>Status</th><th>Actions</th></tr></thead>
              <tbody>
                {categories.map((c) => (
                  <tr key={c.id}>
                    <td><strong>{c.name}</strong>{c.description ? <div className="stat-subtext">{c.description}</div> : null}</td>
                    <td>{c.projectCount}</td>
                    <td><span className={`badge ${c.isArchived ? 'badge-neutral' : 'badge-success'}`}>{c.isArchived ? 'Archived' : 'Active'}</span></td>
                    <td>
                      <div style={{ display: 'flex', gap: '0.35rem' }}>
                        <button type="button" className="btn btn-secondary" onClick={() => { setEditingCatId(c.id); setCatName(c.name); setCatDesc(c.description ?? ''); }}>Edit</button>
                        <button type="button" className="btn btn-secondary" onClick={() => void archiveAdminProjectCategory(c.id, !c.isArchived).then(() => loadAll())}>
                          {c.isArchived ? 'Restore' : 'Archive'}
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      ) : null}

      {subTab === 'prompt' ? (
        <ProjectConversionPromptAdmin onNotify={onNotify} />
      ) : null}

      {/* Revision History & Package Modal */}
      <Modal open={Boolean(revProject)} title={revProject ? `Revisions — ${revProject.title}` : 'Revisions'} onClose={() => setRevProject(null)}>
        {revLoading ? (
          <LoadingState label="Loading project revisions..." />
        ) : (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.75rem' }}>
            <div className="topic-meta-row" style={{ fontSize: '0.84rem' }}>
              <span><strong>Total revisions:</strong> {revisions.length}</span>
              <span><strong>Updates:</strong> {Math.max(0, revisions.length - 1)}</span>
              <span className="badge badge-neutral">Superseded revisions retain metadata only</span>
            </div>
            <div className="data-table-wrap">
              <table className="data-table">
                <thead><tr><th>Rev</th><th>Status</th><th>Resources</th><th>Updated</th><th>Actions</th></tr></thead>
                <tbody>
                  {revisions.map((r) => {
                    const isPurged = Boolean(r.payloadPurged);
                    const hasDotNet = r.packages.some((p) => p.packageKind === 'source' && p.language === 'dotnet');
                    const hasPython = r.packages.some((p) => p.packageKind === 'source' && p.language === 'python');
                    return (
                      <tr key={r.id}>
                        <td><strong>Rev {r.revision}</strong></td>
                        <td>
                          {isPurged ? (
                            <span className="badge badge-neutral">Superseded (metadata only)</span>
                          ) : (
                            <span className={`badge ${r.isActivePublished ? 'badge-success' : 'badge-peach'}`}>
                              {r.isActivePublished ? 'Active Published' : r.status}
                            </span>
                          )}
                        </td>
                        <td>
                          {isPurged ? (
                            <span className="stat-subtext">Purged</span>
                          ) : (
                            <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap', alignItems: 'center' }}>
                              <label className="btn btn-secondary" style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem', cursor: 'pointer' }}>
                                {hasDotNet ? '✓ .NET ZIP' : '+ .NET ZIP (opt)'}
                                <input type="file" accept=".zip" className="sr-only" onChange={(e) => { const f = e.target.files?.[0]; if (f) void handleUploadPackageToRev(r.id, f, 'dotnet'); e.target.value = ''; }} />
                              </label>
                              <label className="btn btn-secondary" style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem', cursor: 'pointer' }}>
                                {hasPython ? '✓ Python ZIP' : '+ Python ZIP (opt)'}
                                <input type="file" accept=".zip" className="sr-only" onChange={(e) => { const f = e.target.files?.[0]; if (f) void handleUploadPackageToRev(r.id, f, 'python'); e.target.value = ''; }} />
                              </label>
                              {r.hasSourceMarkdown ? (
                                <a
                                  href={getSourceMarkdownDownloadUrl(r.id)}
                                  className="btn btn-secondary"
                                  style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                  download
                                >
                                  <Download size={12} /> Source .md
                                </a>
                              ) : null}
                            </div>
                          )}
                        </td>
                        <td>{new Date(r.updatedAtUtc).toLocaleString()}</td>
                        <td>
                          {isPurged ? (
                            <span className="stat-subtext">Metadata only</span>
                          ) : (
                            <div style={{ display: 'flex', gap: '0.35rem', flexWrap: 'wrap' }}>
                              {!r.isActivePublished ? (
                                <button type="button" className="btn btn-primary" disabled={busyId === r.id} onClick={() => void handlePublish(r.id)}>
                                  <Send size={13} /> Publish
                                </button>
                              ) : (
                                <button type="button" className="btn btn-secondary" disabled={busyId === r.id} onClick={() => void handleUnpublish(r.id)}>
                                  Unpublish
                                </button>
                              )}
                            </div>
                          )}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </div>
        )}
      </Modal>

      {/* Safe Delete Content Modal */}
      <Modal open={Boolean(deleteTarget)} title={deleteTarget ? `Delete Project Content — ${deleteTarget.title}` : 'Delete Content'} onClose={() => !deleting && setDeleteTarget(null)}>
        {deleteImpact && deleteTarget ? (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
            <div className="validation-panel">
              <strong style={{ color: 'var(--color-danger)' }}>Will remove:</strong>
              <ul className="validation-list errors">{deleteImpact.willRemove.map((x, i) => <li key={i}>{x}</li>)}</ul>
            </div>
            <div className="validation-panel">
              <strong style={{ color: 'var(--color-success)' }}>Will preserve ({deleteImpact.affectedLearners} learner(s)):</strong>
              <ul className="validation-list">{deleteImpact.willPreserve.map((x, i) => <li key={i}>{x}</li>)}</ul>
            </div>
            <div className="admin-form-field">
              <label htmlFor="pdel-reason">Administrative reason (required)</label>
              <textarea id="pdel-reason" className="input-field" rows={2} value={deleteReason} onChange={(e) => setDeleteReason(e.target.value)} />
            </div>
            <div className="admin-form-field">
              <label htmlFor="pdel-confirm">Type <strong>{deleteTarget.title}</strong> to confirm:</label>
              <input id="pdel-confirm" className="input-field" value={confirmTitle} onChange={(e) => setConfirmTitle(e.target.value)} />
            </div>
            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem' }}>
              <button type="button" className="btn btn-secondary" onClick={() => setDeleteTarget(null)}>Cancel</button>
              <button
                type="button"
                className="btn btn-primary"
                style={{ backgroundColor: 'var(--color-danger)', borderColor: 'var(--color-danger)' }}
                disabled={deleting || !deleteReason.trim() || confirmTitle.trim().toLowerCase() !== deleteTarget.title.trim().toLowerCase()}
                onClick={() => void handleConfirmDelete()}
              >
                <Trash2 size={14} /> {deleting ? 'Deleting...' : 'Delete Content & Preserve History'}
              </button>
            </div>
          </div>
        ) : <LoadingState label="Loading impact preview..." />}
      </Modal>
    </div>
  );
}
