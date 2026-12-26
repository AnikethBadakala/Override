# OVERRIDE — Reference Library Guide

## Overview

The **Reference Library** is a dedicated, read-only library for original Markdown learning materials (such as technical manuals, cheat sheets, and reference guides) converted externally from PDF, HTML, or other source documents.

- Completely independent from the generated **Knowledge Library** and **AI Project Lab**.
- No AI rewriting, summarization, restructuring, or lesson schema conversion.
- No progress tracking, bookmarks, personal notes, XP, or assessments.

## Administrator Upload Workflow (`Admin → Reference Management`)

1. Click **Upload Markdown** (create or select a category first via **Categories**).
2. Enter the **Document Title**.
3. Select a **Category**.
4. Optionally add a **Short Description** and comma-separated **Tags**.
5. Upload a `.md` or `.markdown` file (max **5 MB** / ~4M characters).
6. Review automatic validation results (encoding, size, extension, and non-blocking security notices).
7. Click **Preview Rendered** to verify formatting.
8. **Save as Draft** or **Save & Publish**.

Updating an existing document via the edit button preserves its document ID and never creates duplicates. Deleting a document requires explicit confirmation and removes it from all listings, searches, and direct learner URLs.

## Supported Markdown Rendering & Limitations

Supported via `react-markdown` + `remark-gfm` + `rehype-sanitize` + `MermaidDiagram`:
- Heading hierarchy (`#` through `######`)
- Paragraphs, bold/italic, lists, task lists, blockquotes
- GFM tables (scroll horizontally inside their own container)
- Fenced code blocks with language label, horizontal scroll, and **Copy** button
- Fenced `mermaid` diagrams rendered via OVERRIDE's strict-security `MermaidDiagram` component
- Safe links (`http:`, `https:`, `mailto:`, relative/anchor links)

### Rendering Limitations
- Markdown cannot guarantee pixel-identical reproduction of original PDF or HTML page layouts, pagination, custom CSS, or embedded scripts.
- PDF-to-Markdown and HTML-to-Markdown conversion must be performed externally. Original PDF/HTML files are not uploaded or stored in OVERRIDE.

## Image & Security Policy

- **Allowed image sources:** `https://`, `http://`, safe relative paths, and raster base64 data URIs (`data:image/png|jpeg|jpg|gif|webp;base64,...`).
- **Blocked image sources:** `data:image/svg+xml` and `javascript:` URLs are blocked and replaced with a graceful fallback indicator.
- Unavailable/broken images show a clean fallback label instead of breaking layout.
- Raw `<script>`, `<style>`, `<iframe>`, `<object>`, `<embed>`, and inline HTML event handlers (`onclick`, `onerror`, etc.) are stripped safely during rendering.
- The backend never automatically fetches external image URLs.

## Upload Limits

| Constraint | Limit |
|---|---|
| Allowed extensions | `.md`, `.markdown` |
| Max file size | 5 MB (5,242,880 bytes) |
| Max content length | 4,000,000 characters |
| Max title length | 250 characters |
| Max description length | 1,000 characters |
| Max tags per document | 20 (each max 50 chars) |

## Ownership Safety

Reference documents are shared application content. All user foreign keys (`UploadedByUserId`, `UpdatedByUserId`, `PublishedByUserId`) are nullable with `ON DELETE SET NULL`, so resetting or deleting an administrator account never deletes shared reference documents.
