# Source Package & Resource Upload Guide

## Deliverables

1. Project content file: **Tagged Markdown** (`.md` / `.markdown`, `formatVersion: "1.0"`) OR canonical **Project JSON** (`schemaVersion: "1.0"`), max **5 MB**.
2. **Optional** C#/.NET reference source code ZIP (max **15 MB**).
3. **Optional** Python reference source code ZIP (max **15 MB**).
4. **Optional** supporting resources (`.json`, `.csv`, `.txt`, `.md`, `.yaml`, `.yml`, `.xml`, `.sql`, `.env.example`, `.zip`, `.pdf`, max **10 MB** each).

### Optional Source Package Publishing

Source code ZIP packages are **optional**. Administrators may publish:
- Guide only (Tagged Markdown or JSON with no ZIPs)
- Guide with .NET ZIP only
- Guide with Python ZIP only
- Guide with both .NET and Python ZIPs
- Guide with optional supporting resources

Unavailable download options are hidden in the learner workspace. Optional ZIPs do **not** remove the requirement for meaningful .NET and Python implementation summaries in the project document.

When a project is imported via Tagged Markdown, the original `.md`/`.markdown` file is retained as a revision-associated `source_markdown` record accessible only to administrators for download.

## Persistence

Uploaded ZIPs and supporting resources are stored persistently in PostgreSQL (`override.project_package_blobs`) alongside metadata in `override.project_packages` (filename, content type, size, SHA-256 checksum, ZIP entry count). No ephemeral filesystem storage is relied upon, and no paid object storage service is required.

## Security Safeguards

- Magic-byte header verification (`PK\x03\x04` / `PK\x05\x06`) before reading archives.
- Read-only in-memory `ZipArchive` inspection — archives are **never** extracted onto the server filesystem.
- Rejects path traversal (`..`, leading `/` or `\`, drive letters), control characters, >2,000 entries, >100 MB uncompressed total size, or >100x compression ratio (ZIP bomb protection).
- Filename sanitization before storage and download.
- Authenticated download endpoint verifies published status (unless Admin) and sets `X-Content-Type-Options: nosniff` + `X-Package-SHA256` headers with attachment disposition.
- Malware scanning limitation: No antivirus daemon is bundled; administrators should scan packages prior to upload.
