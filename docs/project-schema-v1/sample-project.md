---
formatVersion: "1.0"
title: "Local RAG Q&A Assistant"
shortDescription: "Complete valid Tagged Markdown reference fixture demonstrating dual-language (.NET and Python) guide-only AI Project Lab authoring."
category: "RAG Engineering"
difficulty: beginner
estimatedHours: 6
tags: [rag, ollama, embeddings, local-ai]
technologies: [Ollama, React, Docker, PostgreSQL, pgvector]
hasZeroCostPath: true
objectives:
  - "Ingest plain-text synthetic documents into a local pgvector store."
  - "Retrieve top-k relevant chunks and generate grounded answers with citations."
  - "Expose a clean HTTP API consumed by a React frontend."
requirements:
  functional:
    - "Upload synthetic Markdown or plain-text documents."
    - "Ask a natural-language question and return grounded citations."
  nonFunctional:
    - "Zero mandatory paid API keys."
    - "Runs locally on standard developer hardware."
dotnetSummary: "ASP.NET Core Minimal API with xUnit tests and a React frontend."
pythonSummary: "FastAPI backend with pytest tests and a React frontend."
---

<!-- @section: overview -->

# Project Overview

Build a complete, zero-cost Retrieval-Augmented Generation (RAG) assistant locally using open-weight models via Ollama and PostgreSQL with `pgvector`.

<!-- @section: prerequisites -->

# Prerequisite Knowledge

## AI & RAG Fundamentals
- **Embeddings**: Numeric vector representations of text meaning used for semantic similarity.
- **Chunking**: Splitting large documents into retrieval-sized windows to balance recall and context length.

## Backend Fundamentals
- **REST APIs**: Designing clean HTTP endpoints with structured JSON responses and validation.

<!-- @section: cost-guide -->

# Zero-Cost Implementation Guide

This project runs 100% locally with no paid API keys required.

| Tool | Tier | Local Alternative | Notes |
| --- | --- | --- | --- |
| Ollama | open-source | Ollama local daemon | Free local inference |
| PostgreSQL + pgvector | open-source | Docker container | Zero licensing cost |

<!-- @section: implementation-dotnet | part: environmentSetup -->

Install .NET 10 SDK, Node.js 20+, Docker Desktop, and Ollama.

<!-- @section: implementation-python | part: environmentSetup -->

Install Python 3.12+, Node.js 20+, Docker Desktop, and Ollama.

<!-- @resource: sample-docs | name: Synthetic FAQ Dataset | description: Safe synthetic documents for local ingestion. | kind: dataset -->

<!-- @milestone: architecture | scope: common | phase: Design | estimatedMinutes: 20 -->

# System Architecture

Understand the end-to-end RAG request flow before writing code.

<!-- @task: design-data-flow -->

## Review System Architecture

The application separates **document ingestion** from **question answering**.

```mermaid
flowchart LR
  User["React UI"] --> API["API (.NET or Python)"]
  API --> DB["pgvector"]
  API --> LLM["Ollama"]
```

<!-- @callout: Note on Structural Tags | tone: info -->
Directives inside fenced code blocks are preserved verbatim and never parsed:

```markdown
<!-- @milestone: example-only | scope: common -->
```

<!-- @milestone: retrieval-dotnet | scope: dotnet | phase: Development | estimatedMinutes: 45 -->

# Build the .NET Minimal API

<!-- @task: dotnet-health -->

## Create Health and Query Endpoints

Implement the minimal health check endpoint in `Program.cs`.

```csharp fileName=Program.cs
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
```

<!-- @expected-output: Expected JSON Response -->
```json
{ "status": "ok" }
```

<!-- @milestone: retrieval-python | scope: python | phase: Development | estimatedMinutes: 45 -->

# Build the FastAPI Service

<!-- @task: python-health -->

## Create Health and Query Endpoints

Implement the minimal health check endpoint in `main.py`.

```python fileName=main.py
from fastapi import FastAPI
app = FastAPI()

@app.get("/health")
def health():
    return {"status": "ok"}
```

<!-- @expected-output: Expected JSON Response -->
```json
{"status":"ok"}
```

<!-- @milestone: verification-and-security | scope: common | phase: Quality & Security | estimatedMinutes: 30 -->

# Security, Testing & Verification

<!-- @task: verify-local-stack -->

## Local Verification Checklist

<!-- @checklist: Verification Checks -->
- Confirm Ollama responds on localhost.
- Verify database migrations and vector index exist.
- Confirm uploaded documents reject unsafe file types and oversized payloads.

<!-- @milestone: independent-challenge | scope: common | phase: Extension -->

# Independent Challenge

<!-- @task: challenge-citations | optional: true -->

## Add Page-Number Citations

<!-- @challenge: Return Source Citations with Chunk Indices -->
Extend the query response to include the source filename and chunk index for each citation.
Requirements:
- Include `source` and `chunkIndex` fields in every citation object.
Constraints:
- Do not call any paid external API.
Hints:
- Store chunk metadata alongside the embedding vector.
Solution:
Add a `metadata jsonb` column and project it into your response DTO.
