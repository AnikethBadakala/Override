---
formatVersion: "1.0"
title: "Entity Framework Core"
shortDescription: "Comprehensive guide to ORM fundamentals, DbContext lifecycle, querying, and production engineering in EF Core."
category: ".NET"
tags: [ef-core, orm, database, dotnet]
estimatedMinutes: 90
prerequisites: ["C# Basics", "SQL Fundamentals"]
relatedTopics: ["PostgreSQL Indexing"]
---

<!-- @chapter: foundations -->

# Foundations

Core concepts required to use EF Core effectively.

<!-- @concept: dbcontext -->

## DbContext

The primary session and unit-of-work abstraction in EF Core.

<!-- @section: dbcontext-description | label: Fundamental -->

### Description and Purpose

`DbContext` tracks entity state, translates LINQ queries into SQL, and persists changes atomically via `SaveChangesAsync`.

<!-- @section: dbcontext-lifecycle | label: Deep Dive -->

### Lifecycle and Internal Working

```mermaid
flowchart LR
  Create["Resolve Scoped DbContext"] --> Query["Query / Track Entities"]
  Query --> Modify["Mutate Properties"]
  Modify --> Save["SaveChangesAsync"]
  Save --> Dispose["Dispose at Request End"]
```

```csharp file=Program.cs
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));
```

<!-- @chapter: querying -->

# Querying

Writing fast, predictable queries with LINQ.

<!-- @section: projection-and-tracking | label: Practical -->

## Projection and No-Tracking Queries

Use `AsNoTracking()` and `Select(...)` projections for read-only endpoints to reduce memory overhead and SQL payload size.

```csharp
var summaries = await db.Orders
    .AsNoTracking()
    .Select(o => new { o.Id, o.Total })
    .ToListAsync(cancellationToken);
```

<!-- @chapter: production-engineering -->

# Production Engineering

Concurrency, transactions, and operational safeguards.

<!-- @section: concurrency-and-transactions | label: Production -->

## Concurrency and Transactions

Use optimistic concurrency tokens and explicit transaction boundaries for multi-step writes that must succeed or fail atomically.

<!-- @callout: Avoid Long Transactions | tone: warning -->
Keep database transactions short and avoid calling external HTTP APIs while holding locks.

<!-- @exercise: Add Optimistic Concurrency -->
Configure a row version / concurrency token on an entity and write a test asserting `DbUpdateConcurrencyException` on conflicting updates.
