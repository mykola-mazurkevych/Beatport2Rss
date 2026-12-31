# Beatport2Rss technical context

Beatport2Rss is a .NET project for collecting Beatport releases for followed artists and labels and making these releases available as RSS feeds. The project is under active development: account, feed, and subscription management, scheduled collection, release processing, and scheduled RSS document generation are implemented.

For local setup and validation commands, see the [README](README.md). For service upgrades and operational procedures, see [Operations](docs/operations.md).

## Current status

- **API:** versioned REST API for users and sessions, feeds, subscriptions, and tags.
- **Plans:** the public `/plans` page lists visible user plans and their limits using the anonymous, cursor-paginated `GET /user-plans` API. Hidden plans are not returned; pricing is not yet available.
- **Collector:** scheduled worker that retrieves releases from Beatport and publishes collected release events.
- **Builder:** processes release and management events, stores the corresponding data, generates RSS documents on a schedule, and removes stale releases.
- **Token interceptor:** gRPC service used by the API and Collector to obtain Beatport access tokens.
- **RSS output:** the API exposes stored RSS documents at `/feeds/{slug}/rss`.

## Architecture

```mermaid
flowchart LR
    Clients --> API
    API --> PostgreSQL
    API --> RabbitMQ
    API -- catalog search --> Beatport
    API -- gRPC token --> Interceptor
    RabbitMQ --> Collector
    Collector --> Beatport
    Collector -- gRPC token --> Interceptor
    Collector --> PostgreSQL
    Collector --> RabbitMQ
    RabbitMQ --> Builder
    Builder --> PostgreSQL
    API -- gRPC RSS fetch --> Builder
```

The API and workers use PostgreSQL for persistence and RabbitMQ for asynchronous integration events. The API searches the Beatport catalog and Collector retrieves releases from Beatport. Both obtain access tokens through the interceptor service. The builder processes collected releases and API events.

## Technology

- .NET 11 / C# 15
- ASP.NET Core minimal APIs
- PostgreSQL and Entity Framework Core
- RabbitMQ and Wolverine
- Quartz scheduled jobs
- Docker Compose

## Repository layout

| Path | Contents |
| --- | --- |
| `api/` | REST API, application/domain logic, persistence, and tests |
| `web/` | Standalone Blazor frontend |
| `services/collector/` | Beatport release collection worker |
| `services/builder/` | Release and feed-related event processing worker |
| `services/interceptor/` | Beatport token interception gRPC service |
| `common/` | Shared domain, Beatport client, persistence, and messaging components |
| `tools/` | Database migrator and source generator |
| `docker/` | Docker Compose configuration and environment template |

## Pagination

The v1 API returns JSON arrays for paginated lists. Both pagination modes
accept an optional `size`, default to 20 items, and clamp the requested size to
the range 1 to 100.

| Routes | Query parameters | Navigation headers |
| --- | --- | --- |
| `GET /feeds`, `GET /feeds/{slug}/subscriptions`, `GET /tags`, `GET /user-plans` | `size`, `next`, `previous` | `X-Page-Next`, `X-Page-Previous` when available |
| `GET /subscriptions` | `size`, `pageNumber` | `X-Page-Number` |

Both modes return `X-Page-Size` (effective page size),
`X-Page-Items-Count` (items in the response), `X-Page-Total-Items-Count`
(total matching items), and `X-Page-Total-Count` (total pages). OpenAPI
describes the parameters and headers for each route.

For local lists, omit the cursor on the first request. Pass the value of
`X-Page-Next` as `next` or `X-Page-Previous` as `previous` on subsequent
requests with the same filters and size. The API maps `CursorPaginationRequest`
to `CursorPaginationParameters`. The EF `ICursorPageBuilder` orders by creation
time and then ID and returns a `CursorPage<T>` with `CursorPageInfo`. API
Infrastructure calls `AddPagination()` and supplies the JSON configuration used
by the cursor encoder.

Subscription search uses `OffsetPaginationRequest` and `OffsetPaginationParameters`.
The API translates `pageNumber` and `size` to Beatport's `page` and `per_page`
and returns an `OffsetPage<T>` with `OffsetPageInfo`. Each search requests one
page of artists or labels from Beatport. Collector uses the all-pages overload
for releases and deduplicates IDs before fetching release details.

## Domain model

An API user belongs to a user plan and owns feeds, tags, sessions, and email confirmations. A feed references subscriptions through feed-subscription relationships. Subscriptions represent followed Beatport artists or labels and can be associated with tags. Subscription requests are processed by Collector, which publishes an event consumed by API and Builder.

Authenticated `GET /feeds/{slug}/subscriptions` lists the saved subscriptions
attached to a feed owned by the caller. The response includes the subscription ID,
type, name, slug, Beatport URL, image URL, optional country, and `addedAt`.
Pagination uses the time the subscription was added to the feed, oldest first,
with subscription ID as the tie-breaker. An owned feed without subscriptions
returns `200` with an empty array and pagination headers. Missing feeds and
feeds owned by another user return `404`.

Authenticated `GET /subscriptions` searches the Beatport catalog by name. The
required `type` parameter accepts `Artist` or `Label`. Results contain `name`,
`type`, and `beatportId`. Pass `type` and `beatportId` to
`POST /subscriptions` to request a subscription.

Start with `GET /subscriptions?search=techno&type=Artist&size=20`, then request
`GET /subscriptions?search=techno&type=Artist&pageNumber=2&size=20` when
`X-Page-Total-Count` is at least 2. An omitted `pageNumber` or a value below 1
uses page 1. `X-Page-Number` reports the effective page number. Web starts
new searches on page 1, uses the numeric headers to enable Previous and Next,
and retries failed searches with the same filters and page number.

A successful empty Beatport page returns `200` with `[]` and the pagination
headers, including when the requested page is beyond the current results.
Web still offers Previous on an empty page after page 1. Missing or invalid
types and nonnumeric pagination parameters return `400`. Beatport failures
return `502`.

When applying the user-plan schema change, the migration inserts both built-in plans using the stable IDs in `UserPlanIds`, then assigns every existing user the Demo plan before making `Users.UserPlanId` required. Preserve all existing user data. The application seeder runs after migrations and idempotently ensures both plans exist.

Query repositories expose read models through application interfaces. The current PostgreSQL implementation maps those models to versioned SQL views, such as `api.vwUserPlans`. See [ADR 0004](docs/adr/0004-versioned-sql-views-for-read-models.md) for the CQRS separation and migration strategy.

## API versioning

Versioned API endpoints accept the `Api-Version` request header, for example
`Api-Version: 1.0`. Version 1 is selected when the header is omitted. An
invalid or unsupported version returns 400 with a ProblemDetails response.
Clients should send the version they support explicitly. The former
`X-Api-Version` header is not used to select a version.

The RSS endpoint `/feeds/{slug}/rss` is not versioned and does not require the
header. See [ADR 0001](docs/adr/0001-api-versioning.md) for the reasoning.

See [ADR 0002](docs/adr/0002-api-result-mapping.md) for API result mapping.

The authenticated `GET /tags` endpoint accepts an optional `search` parameter. It matches a literal substring of the tag name without regard to case before applying the existing `size`, `next`, and `previous` parameters. Start without a cursor when changing the search term. The list handler uses the shared `ISearchBuilder` to search the owner-scoped repository query before handing it to the page builder. The search builder supports string fields and value objects mapped to text columns. When a handler supplies several search fields, a match in any field includes the row.

## RSS generation

Compose passes this value to Builder as `RssFeedOptions__Website`. Outside Docker, configure `RssFeedOptions:Website` through configuration or that environment variable; development settings provide the same local default. Missing or invalid production configuration prevents startup.

`BUILDER_BUILD_RSS_FEED_CRON` controls the Quartz job that dispatches document generation for all feeds (hourly by default). The per-feed handler creates or updates the stored XML; changes become visible after a successful generation. `BUILDER_DELETE_STALE_RELEASES_CRON` controls release cleanup separately.

Builder stores the generated XML. The API retrieves it over gRPC when serving the public RSS endpoint.

## Email confirmation

API Application uses the contracts in `Common.Email` and owns the embedded confirmation templates. API Infrastructure registers the delivery provider from `Common.Email.Resend`.

For delivery settings and log redaction, see [Email delivery](docs/operations.md#email-delivery).

The current API and web behavior is:

- New users start as `Pending`; normal operations guarded by user status allow both `Pending` and `Active`, while `Inactive` is forbidden by those guards.
- When delivery is enabled, user creation requests a confirmation asynchronously. Anonymous `GET /email-confirmations/{id}` returns the ID and `isExpired`/`isConfirmed` flags, or 404 if not found.
- Authenticated `POST /email-confirmations` takes no body and uses the caller's user ID, not a supplied user ID. A 202 means the new confirmation and delivery event were durably accepted, not that email was delivered. Disabled delivery returns 422; a missing user returns 404. Each request creates a fresh link without invalidating earlier unexpired links.
- The localized `/confirm-email/{id}` page checks the link with GET after becoming interactive; opening it does not confirm anything. An explicit button click sends anonymous `PUT /email-confirmations/{id}` with `{"isConfirmed":true}` and receives 204 on success. Missing, false, or invalid `isConfirmed`, an invalid or expired link, a deleted owner, or a changed email is rejected. A previously confirmed link returns 409 and does not enqueue another event.
- PUT saves `ConfirmedAt` and a durable `EmailConfirmed` outbox event together through the Wolverine unit of work; it does not directly change user status. PostgreSQL's system `xmin` column detects concurrent writes to the same confirmation, but does not detect an email change after the ownership check. The consumer invokes the existing user-status command through Mediator. Its current email comparison uses case-insensitive `EmailAddress` equality. The user's `xmin` token prevents stale user writes, and Wolverine retries concurrency failures against the current state. The consumer currently does not inspect the command's result, so failed results also complete without retry; result handling is deferred. Exceptions from command execution propagate directly to Wolverine. Manual status updates do not mark email confirmations as verified. Mapping `xmin` uses an existing PostgreSQL system column and requires no new database column.

The authenticated `PUT /users/current/status` endpoint is temporary and **for testing only, not production-safe**. Its body requires both `isActive` and `emailAddress`, for example `{"isActive":true,"emailAddress":"user@example.test"}`. The email is validated and must match the current address without regard to case. Both this endpoint and the confirmation consumer use the same user-status command. The HTTP endpoint returns 404 for a missing user, 422 for an email mismatch or an already-matching `IsActive` value, and 400 for invalid or missing email. Manual status changes still do not confirm an email. Account, reminder, and resend UI, resend throttling, admin management ([#122](https://github.com/mykola-mazurkevych/Beatport2Rss/issues/122)), and reverification after changing an email address are deferred.

`Inactive` transition rules are deferred to [#125](https://github.com/mykola-mazurkevych/Beatport2Rss/issues/125). The current handler compares `IsActive`, so it permits `Inactive -> Active` and treats `Pending -> Inactive` as already applied. In particular, protection against delayed confirmation reactivating an inactive account is not currently implemented. A repeated PUT does not enqueue a new event, but an event from the first confirmation can still arrive after deactivation.

The `xmin` mapping protects EF user and confirmation writes. A stale synchronous update fails with a concurrency error instead of overwriting a concurrent edit. The mapping must also be recorded in the EF model snapshot through a migration, even though no physical `xmin` column needs to be added.

## Compose service behavior

The standard Compose file sets `DOTNET_ENVIRONMENT=Development` for API, Web, Builder, Collector, and Interceptor. The one-shot database migrators read configuration directly from environment variables and run without a .NET host environment.

Compose starts PostgreSQL, Redis, RabbitMQ, the token interceptor, separate API, Builder, and Collector migrators, the three backend application services, and the standalone web frontend. Each migrator runs after PostgreSQL is healthy and applies migrations only to its service's database. The API and workers wait for their own migrator to finish successfully, so a migration failure in one service does not block the others.

Outbound gRPC calls use per-client `GrpcOptions:<client>:DefaultTimeout`: 5 minutes for token acquisition and 10 seconds for RSS. Per-method overrides can be configured under `GrpcOptions:<client>:Timeouts`. In Compose, `INTERCEPTOR_GRPC_TIMEOUT` and `RSS_GRPC_TIMEOUT` override the respective defaults. Cancellation tokens are also propagated independently.

Compose defines the application health checks; images run without Compose do not have built-in checks. The Collector health endpoint on port 5003 checks host liveness, not database, broker, or job readiness.

The application and migrator images run as the non-root .NET `app` user. The interceptor still launches Chromium with its sandbox disabled.

Feed management uses the existing feed update endpoint and asks whether to keep the current RSS URL or regenerate the slug.

## Web sessions

The Web host owns cookies, routes, and the ASP.NET Core ticket-store adapter.
Web.Application coordinates ticket refresh and removal through interfaces implemented
by Web.Infrastructure, which owns protected Redis tickets, the session HTTP client,
and the in-process lock. Both libraries ship with the single Web host.

See [ADR 0003](docs/adr/0003-refresh-token-rotation.md) for refresh-token
rotation, retry behavior, and Web session coordination.


Serve Web over HTTPS for the Secure, HttpOnly browser-session cookie. Sign in at `/login` to access `/app`. Web stores protected authentication tickets and API tokens in Redis. Compose persists the Data Protection key ring in the `web-keys` volume mounted at `/keys`. Restrict access to this volume and use encrypted storage in production. Losing the keys invalidates existing tickets.

Run one Web instance at a time. Each request checks whether the access token needs renewal. Web serializes refreshes locally and re-reads the ticket before rotating tokens. Multiple instances require distributed coordination ([#155](https://github.com/mykola-mazurkevych/Beatport2Rss/issues/155)). Logout removes the local ticket and requests revocation of the current API session. The interactive Tags, Subscriptions, and feed management pages resolve the current ticket server-side for each API operation so they can use the latest access token and detect a removed ticket.

## Redis integration

Reference `Beatport2Rss.Common.Cache.Redis` and configure `RedisOptions:Host`, `RedisOptions:Port`, `RedisOptions:InstanceName`, and the password. The Compose `x-redis-client` template maps `REDIS_HOST`, `REDIS_PORT`, `REDIS_USER`, `REDIS_USE_TLS`, and `REDIS_KEY_PREFIX` to .NET configuration and mounts the password at `/run/secrets/RedisOptions__Password`. A consuming host can load that secret with `builder.Configuration.AddKeyPerFile("/run/secrets", optional: false)`. The bundled server uses the Redis `default` user and listens without TLS on `REDIS_PORT`. Set the cache instance name to a prefix such as `production:web:`. Replicas share the same prefix and database, while other environments and services use distinct prefixes. Prefixes separate keys by convention. Use separate Redis deployments or ACLs where access must be isolated.

Set `RedisOptions:ConnectTimeoutInMilliseconds`, `RedisOptions:SyncTimeoutInMilliseconds`, and `RedisOptions:AsyncTimeoutInMilliseconds` to tune connection, synchronous command, and asynchronous command timeouts. Each defaults to 2000 milliseconds and must be positive. `RedisOptions:ConnectRetry` controls retries during the initial connection and defaults to 0. For environment variables, use `__` in place of `:`, for example `RedisOptions__ConnectTimeoutInMilliseconds=3000`.

```csharp
using Beatport2Rss.Common.Cache.Redis;
using Microsoft.Extensions.Caching.Distributed;

builder.Services.AddRedisCache(builder.Configuration);
// In a consuming service, inject IDistributedCache as cache.
await cache.SetStringAsync("example", "value", new DistributedCacheEntryOptions
{
    AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1),
    SlidingExpiration = TimeSpan.FromMinutes(10)
}, cancellationToken);
```

The entry expires after ten idle minutes or one hour from creation, whichever comes first. Reads and refreshes renew sliding expiration within the absolute limit. A missing or expired entry returns null. Redis failures throw. The `redis` health check is tagged `ready` and probes Redis using the shared authenticated connection. Leave `Microsoft.AspNetCore.Caching.StackExchangeRedis.UseForceReconnect` at its default of false so StackExchange.Redis can reconnect the shared multiplexer. Enabling that switch allows the cache provider to dispose the connection while other consumers still use it.

Run the Redis unit and integration test projects under `common/tests`. The integration tests require Docker and start disposable Redis containers.

### Distributed locks

Reference `Beatport2Rss.Common.DistributedLock` from code that consumes leases and
`Beatport2Rss.Common.DistributedLock.Redis` from the host that configures Redis. For the setup below, the host also needs a project reference to `Beatport2Rss.Common.Cache.Redis`, which registers the shared Redis connection.

```csharp
using Beatport2Rss.Common.DistributedLock;
using Beatport2Rss.Common.DistributedLock.Redis;
using Beatport2Rss.Common.Cache.Redis;

builder.Services.AddRedisCache(builder.Configuration).AddRedisDistributedLock(builder.Configuration);
```

Inject `IDistributedLockProvider` and pass a stable, nonempty logical resource key:

```csharp
await using var lease = await locks.AcquireAsync(
    "feed:42",
    DistributedLockScope.Shared,
    leaseTtl: TimeSpan.FromSeconds(10),
    cancellationToken: cancellationToken);

using var work = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lease.LeaseLost);
await ProcessFeedAsync(work.Token);
```

For the resource `feed:42`, the service key is `lock:service:feed:42` and
the shared key is `lock:shared:feed:42`. Hosts using the same Redis database,
scope, and case-sensitive resource key contend for the same lock. For a
service-specific lock in a database shared by several services, include a
stable service name in the resource key. Environments use separate Redis
databases or deployments. `RedisOptions:InstanceName` prefixes cache keys only.

Set `RedisDistributedLockOptions:AcquisitionTimeout` for all lock acquisitions
in a host. This setting is required. For example, set
`RedisDistributedLockOptions__AcquisitionTimeout=00:00:02`. If confirmed
contention exhausts this budget, acquisition throws
`DistributedLockAcquisitionTimeoutException`. Cancellation and Redis failures,
including a command with an unconfirmed outcome, throw separately. The acquisition timeout must be
between 1 millisecond and 10 seconds. Configure the required TTL bounds with
`RedisDistributedLockOptions__MinLeaseTtl=00:00:00.001` and
`RedisDistributedLockOptions__MaxLeaseTtl=00:05:00`, for example. The provider
checks the whole-millisecond TTL against those bounds. Configure each bound as
a whole number of milliseconds from 1 to `int.MaxValue`. Choose a TTL with enough headroom for Redis command
latency and process scheduling. Renewal runs about every third of the TTL. When ownership
can no longer be confirmed, observe `LeaseLost` and stop protected work promptly.
Disposal waits for renewal to stop and attempts an owner-checked release. If
release fails, the exception propagates and Redis expires the key by TTL.
Use `await using` for asynchronous work. Synchronous `Dispose()` blocks until
the same cleanup completes. Dispose each lease from one owner. A repeated call
after cleanup has finished is a no-op, including after a failed release.
See [Redis lock operations](docs/operations.md#redis-lock-operations).
