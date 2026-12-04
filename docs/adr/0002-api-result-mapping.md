# ADR 0002: API Result Mapping

## Status

Accepted

## Context

Application handlers return FluentResults without depending on HTTP. API
endpoints must translate these outcomes into HTTP responses and describe those
responses in OpenAPI.

## Decision

API endpoints use the centralized result mapping to convert FluentResults into
`IResult`. Endpoints provide their success response, while the shared mapper
handles expected errors as ProblemDetails and maps `Result.NotModified` to
304 without a body. Unrecognized errors are logged and mapped to a generic
500 response.

`TypedResults` may be used where appropriate; this decision does not require
rewriting existing endpoints to use them.

## Alternatives

Endpoints could return `TypedResults` and declare their possible outcomes with
`Results<T1, T2, ...>`. These types can provide OpenAPI metadata, but would
require changes to the centralized mapping and do not automatically describe
every possible status, header, or framework-generated response.

## Consequences

- HTTP mapping remains consistent and outside the application layer.
- Endpoint signatures returning `IResult` do not enumerate all possible HTTP
  responses. OpenAPI response metadata must be maintained explicitly.
- OpenAPI contract and result-mapping tests help detect discrepancies between
  the documented and actual behavior.
- Framework-generated responses can differ from mapped application errors,
  including having an empty body; they must be documented separately.
