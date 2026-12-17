# Agent instructions

Read the relevant sections of [CONTEXT.md](CONTEXT.md) before changing service boundaries, domain behavior, or integrations. Update the affected documentation alongside changes to behavior or configuration.

Use the [build and test commands](README.md#build-and-tests) to validate code changes. Follow the existing [architecture decisions](docs/adr/) for API versioning and result mapping.

## C# and project files

- Do not add XML documentation comments (`///`) to C# code unless explicitly requested.
- In `.csproj` files, put `InternalsVisibleTo`, `PackageReference`, and `ProjectReference` in separate `ItemGroup` blocks. Match the ordering in neighboring projects.

## Persistence changes

- Keep existing versioned SQL view resources intact. Reference the appropriate versions in EF migration `Up` and `Down` methods. Version `v00` drops the view. See [ADR 0004](docs/adr/0004-versioned-sql-views-for-read-models.md).

- Preserve existing user data and the stable IDs in `UserPlanIds` when changing plan migrations or seeding.

- Record changes to EF concurrency mappings in the model snapshot. PostgreSQL already provides the system `xmin` column.

## Email confirmation changes

- Keep confirmation updates and their outbox event atomic. Treat confirmation IDs as credentials and preserve path redaction. See [Email delivery](docs/operations.md#email-delivery).
