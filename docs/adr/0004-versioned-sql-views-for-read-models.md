# ADR 0004: Versioned SQL Views for CQRS Read Models

## Status

Accepted

## Context

The application separates reads from writes using CQRS. Write repositories
persist domain state. Query repositories expose read models and query
operations through application interfaces, keeping the choice of data source
in infrastructure. Reads currently use PostgreSQL, but a query implementation
could use another source, such as Elasticsearch or blob storage.

## Decision

Use PostgreSQL views as the current projection mechanism for SQL-backed read
models. Define each projection as a view in infrastructure and map the EF Core
query model to that view. Query handlers depend on repository contracts that
expose application read models and operations without naming PostgreSQL, EF
Core, or a view.

Embed view definitions as versioned SQL resources. Keep versions referenced by
existing migrations intact. The initial migration creates the view with
`v01` and drops it with `v00` on rollback. A migration that changes a view
applies the new definition in `Up` and restores the preceding definition in
`Down`.

## Alternatives

- Project directly from write-side tables in query repositories. This can
  preserve the application interface, but places the projection in repository
  code and ties that implementation directly to the write schema.
- Maintain separate read tables or an external read store. This provides a
  separate storage model and requires a way to build, synchronize, and recover
  the projections.

## Consequences

- Read and write models have separate contracts even when they use the same
  PostgreSQL database. A view still depends on its underlying tables, so
  migrations must account for those dependencies when changing the schema.
- A migration can reproduce the view definition it originally applied. Editing
  an old resource could give a fresh database a different definition from an
  existing database at the same migration version.
- Some query interfaces return `IQueryable<T>`. An alternative source must
  support the filtering, ordering, and pagination composed by callers. If it
  cannot, the interface may need explicit query operations before the source
  can be replaced.
