# ADR 0005: Optimistic concurrency with PostgreSQL xmin

## Status

Accepted

## Context

Concurrent requests can load the same entity and make decisions using different
versions of its state. For example, session activity can race with token
rotation or revocation. Entity Framework Core needs a way to detect that a
command read an older row version before saving its changes.

## Decision

Use PostgreSQL's system column `xmin` as an EF Core concurrency token on
entities whose writes depend on their previously read state. Map it through the
shared row-version configuration and record the mapping in the EF model
snapshot. PostgreSQL already supplies the column on every table.

With this mapping, EF adds the original row version to tracked updates and
deletes. A conflicting write or deletion raises
`DbUpdateConcurrencyException`. When the operation can be safely replayed,
reload the entity, evaluate the business rules again, and retry with a bounded
limit. Session commands use this approach for activity, token rotation, and
single-session deletion. A deleted session is treated as missing on retry.

## Benefits

- Normal EF queries can load the entity without acquiring an explicit row lock.
- PostgreSQL maintains the row version automatically without a schema column
  managed by the application.
- A stale command cannot overwrite a concurrent update through a tracked write.

## Limitations

- Contention adds database round trips and can exhaust the retry limit.
  Retries require a fresh read and must account for any side effects.
- `xmin` is PostgreSQL-specific. It is a row version for change detection and
  should stay inside persistence.
- Bulk writes and raw SQL do not automatically apply EF's tracked concurrency
  checks. The token also provides no guarantee across multiple rows or against
  inserts that occur after a query.
- EF Core has no built-in LINQ operator for PostgreSQL row locks. Use an explicit
  SQL query when a command must hold a row lock across multiple statements.
- Account deactivation uses a transaction and a lock on the user row to
  coordinate with concurrent session inserts. A session row version alone
  cannot provide that guarantee.
