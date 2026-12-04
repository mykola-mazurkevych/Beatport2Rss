# ADR 0001: API Versioning

## Status

Accepted

## Context

The API may need to support different versions of its contract as it evolves.
Putting a version in the URL would change the path used to identify a resource
when the API contract changes.

## Decision

Versioned API endpoints use the `Api-Version` request header rather than a
version in the URL. This keeps resource URLs stable across API versions while
allowing the contract to evolve.

Currently, v1 is the only declared version and is selected when the header is
omitted. The RSS endpoint is registered separately from the versioned endpoint
groups. The RSS endpoint is not versioned: RSS readers use a stable feed URL
and the RSS format independently of the API version, without requiring an API
version header.

## Alternatives

URL path versioning makes the version visible in links and easier to test, but
creates different paths for the same resource across API versions. We prefer
stable resource paths.

## Consequences

- Clients and API documentation must make the version header discoverable.
- Requests are less straightforward to test or inspect using only a URL.
- Versioned responses include `Vary: Api-Version` so HTTP caches distinguish
  versions, including requests without the header. If ASP.NET Core output
  caching is introduced, its cache key must also vary by `Api-Version`.
- Changing the default version can affect clients that omit the header and
  requires a separate compatibility decision.
