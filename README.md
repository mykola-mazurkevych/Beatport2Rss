# Beatport2Rss

Beatport2Rss is a .NET project for collecting Beatport releases for followed artists and labels and making these releases available as RSS feeds. The project is under active development: account, feed, and subscription management, scheduled collection, release processing, and scheduled RSS document generation are implemented.

## Current status

- **API:** versioned REST API for users and sessions, feeds, subscriptions, and tags.
- **Plans:** the public `/plans` page lists visible user plans and their limits using the anonymous, cursor-paginated `GET /user-plans` API. Hidden plans are not returned; pricing is not yet available.
- **Collector:** scheduled worker that retrieves releases from Beatport and publishes collected release events.
- **Builder:** processes release and management events, stores the corresponding data, generates RSS documents on a schedule, and removes stale releases.
- **Token interceptor:** gRPC service used by workers to obtain Beatport access tokens.
- **RSS output:** the API exposes stored RSS documents at `/feeds/{slug}/rss`.

## API versioning

Versioned API endpoints accept the `Api-Version` request header, for example
`Api-Version: 1.0`. Version 1 is selected when the header is omitted. An
invalid or unsupported version returns 400 with a ProblemDetails response.
Clients should send the version they support explicitly. The former
`X-Api-Version` header is not used to select a version.

The RSS endpoint `/feeds/{slug}/rss` is not versioned and does not require the
header. See [ADR 0001](docs/adr/0001-api-versioning.md) for the reasoning.

## Architecture

```mermaid
flowchart LR
    Clients --> API
    API --> PostgreSQL
    API --> RabbitMQ
    RabbitMQ --> Collector
    Collector --> Beatport
    Collector -- gRPC token --> Interceptor
    Collector --> PostgreSQL
    Collector --> RabbitMQ
    RabbitMQ --> Builder
    Builder --> PostgreSQL
    API -- gRPC RSS fetch --> Builder
```

The API and workers use PostgreSQL for persistence and RabbitMQ for asynchronous integration events. The collector calls Beatport and obtains access tokens through the interceptor service. The builder processes collected releases and API events.

## Technology

- .NET 11 / C# 15
- ASP.NET Core minimal APIs
- PostgreSQL and Entity Framework Core
- RabbitMQ and Wolverine
- Quartz scheduled jobs
- Docker Compose

## Legacy importer

Run `dotnet run --project tools/src/Beatport2Rss.Importer` and provide the legacy SQL Server
connection string and source and destination user IDs when prompted. Use a read-only account
for the legacy database. The importer uses the API application commands and needs
`ConnectionStrings:ApiDbContext`, `RabbitMQOptions`, `EmailConfirmationOptions`, and `PersistentSessionOptions` through
the shared .NET user secrets or environment variables. The API database account needs write
access to the API and Wolverine messaging schemas.

Feeds, tags, subscriptions, and their relationships are imported for the specified user.
Already-existing feeds, tags, and relationships are ignored when the API reports a conflict.
Existing feeds and tags are matched by name; new ones receive API-generated slugs.
Subscription creation is asynchronous and requires the Collector and RabbitMQ to be running.
The importer does not wait for subscriptions to appear: relationships whose subscriptions are
not yet available in the API are reported and can be imported by running the tool again.
Other command errors are reported. The importer does not check Builder or Collector projections.

## Run with Docker Compose

Prerequisites: Docker with the Compose plugin and valid Beatport credentials.

From the repository root, create and edit the local environment file:

```powershell
Set-Location docker
Copy-Item .env.example .env
```

Update `docker/.env` with your Beatport credentials and secure values for the database, RabbitMQ, JWT, and Resend settings. Do not commit this file; local `.env` files are ignored by Git.

Set `REFRESH_TOKEN_ROTATION_KEY` to a separate secret from `JWT_SIGNING_KEY`. Generate 32 random bytes per environment and encode them as hex or Base64. All API instances must share the same rotation key across restarts so retries produce the same refresh token. Outside Compose, use `RefreshTokenOptions__RotationKey`.

### RSS generation

Set `RSS_FEED_WEBSITE` to the public absolute HTTP(S) website URL used by the RSS channel link. The local default is `http://localhost:8081/`; update it when changing `WEB_PORT` or deploying publicly. Do not use the internal Compose service address.

Compose passes this value to Builder as `RssFeedOptions__Website`. Outside Docker, configure `RssFeedOptions:Website` through configuration or that environment variable; development settings provide the same local default. Missing or invalid production configuration prevents startup.

`BUILDER_BUILD_RSS_FEED_CRON` controls the Quartz job that dispatches document generation for all feeds (hourly by default). The per-feed handler creates or updates the stored XML; changes become visible after a successful generation. `BUILDER_DELETE_STALE_RELEASES_CRON` controls release cleanup separately.

### Email confirmation

Email confirmation delivery is disabled by default. Configure these API options through the corresponding Compose variables:

| Option | Environment variable | Purpose |
| --- | --- | --- |
| `IsEnabled` | `EMAIL_CONFIRMATION_IS_ENABLED` | Enable confirmation creation and delivery. |
| `LifetimeInHours` | `EMAIL_CONFIRMATION_LIFETIME_IN_HOURS` | Link lifetime, from 24 to 168 hours inclusive. |
| `From` | `EMAIL_CONFIRMATION_FROM` | Sender address on a domain verified with Resend. |
| `Uri` | `EMAIL_CONFIRMATION_URI` | Public absolute HTTP(S) URL of the web page, ending in `/confirm-email`, without the ID, credentials, query, or fragment. |

Supply a valid `RESEND_API_TOKEN` and verify the sender domain with Resend before enabling delivery. Even when delivery is disabled, the options must pass validation. For local use, the public URI must be reachable by the email recipient; a Compose service name is not a public address. The sender appends the confirmation ID to produce `/confirm-email/{id}`. Subject, HTML, and plain-text content come from Scriban templates embedded in API Application under `EmailTemplates/Confirmation/`; no provider-managed template is required.

The current API and web behavior is:

- New users start as `Pending`; normal operations guarded by user status allow both `Pending` and `Active`, while `Inactive` is forbidden by those guards.
- When delivery is enabled, user creation requests a confirmation asynchronously. Anonymous `GET /email-confirmations/{id}` returns the ID and `isExpired`/`isConfirmed` flags, or 404 if not found.
- Authenticated `POST /email-confirmations` takes no body and uses the caller's user ID, not a supplied user ID. A 202 means the new confirmation and delivery event were durably accepted, not that email was delivered. Disabled delivery returns 422; a missing user returns 404. Each request creates a fresh link without invalidating earlier unexpired links.
- The localized `/confirm-email/{id}` page checks the link with GET after becoming interactive; opening it does not confirm anything. An explicit button click sends anonymous `PUT /email-confirmations/{id}` with `{"isConfirmed":true}` and receives 204 on success. Missing, false, or invalid `isConfirmed`, an invalid or expired link, a deleted owner, or a changed email is rejected. A previously confirmed link returns 409 and does not enqueue another event.
- PUT saves `ConfirmedAt` and a durable `EmailConfirmed` outbox event together through the Wolverine unit of work; it does not directly change user status. PostgreSQL's system `xmin` column detects concurrent writes to the same confirmation, but does not detect an email change after the ownership check. The consumer invokes the existing user-status command through Mediator. Its current email comparison uses case-insensitive `EmailAddress` equality. The user's `xmin` token prevents stale user writes, and Wolverine retries concurrency failures against the current state. The consumer currently does not inspect the command's result, so failed results also complete without retry; result handling is deferred. Exceptions from command execution propagate directly to Wolverine. Manual status updates do not mark email confirmations as verified. Mapping `xmin` uses an existing PostgreSQL system column and requires no new database column.

The authenticated `PUT /users/current/status` endpoint is temporary and **for testing only, not production-safe**. Its body requires both `isActive` and `emailAddress`, for example `{"isActive":true,"emailAddress":"user@example.test"}`. The email is validated and must match the current address without regard to case. Both this endpoint and the confirmation consumer use the same user-status command. The HTTP endpoint returns 404 for a missing user, 422 for an email mismatch or an already-matching `IsActive` value, and 400 for invalid or missing email. Manual status changes still do not confirm an email. Account, reminder, and resend UI, resend throttling, admin management ([#122](https://github.com/mykola-mazurkevych/Beatport2Rss/issues/122)), and reverification after changing an email address are deferred.

`Inactive` transition rules are deferred to [#125](https://github.com/mykola-mazurkevych/Beatport2Rss/issues/125). The current handler compares `IsActive`, so it permits `Inactive -> Active` and treats `Pending -> Inactive` as already applied. In particular, protection against delayed confirmation reactivating an inactive account is not currently implemented. A repeated PUT does not enqueue a new event, but an event from the first confirmation can still arrive after deactivation.

The `xmin` mapping protects EF user and confirmation writes. A stale synchronous update fails with a concurrency error instead of overwriting a concurrent edit. The mapping must also be recorded in the EF model snapshot through a migration, even though no physical `xmin` column needs to be added.

Confirmation IDs are secret link credentials: restrict access to confirmation records, message storage, backups, dead letters, and provider idempotency keys. Configure external access logs and telemetry to redact the full `/email-confirmations/{id}` and `/confirm-email/{id}` paths, and do not enable provider link tracking.

Before starting the stack for the first time, set the Redis password using the instructions in [Redis and distributed caching](#redis-and-distributed-caching). For an existing PostgreSQL 18.7 installation, complete the PostgreSQL upgrade below before starting the stack.

```powershell
docker compose up --build
```

Compose starts PostgreSQL, Redis, RabbitMQ, the token interceptor, separate API, Builder, and Collector migrators, the three backend application services, and the standalone web frontend. Each migrator runs after PostgreSQL is healthy and applies migrations only to its service's database. The API and workers wait for their own migrator to finish successfully, so a migration failure in one service does not block the others.

Outbound gRPC calls use per-client `GrpcOptions:<client>:DefaultTimeout`: 5 minutes for token acquisition and 10 seconds for RSS. Per-method overrides can be configured under `GrpcOptions:<client>:Timeouts`. In Compose, `INTERCEPTOR_GRPC_TIMEOUT` and `RSS_GRPC_TIMEOUT` override the respective defaults. Cancellation tokens are also propagated independently.

Compose defines the application health checks; images run without Compose do not have built-in checks. The Collector health endpoint on port 5003 checks host liveness, not database, broker, or job readiness.

The application and migrator images run as the non-root .NET `app` user. The interceptor still launches Chromium with its sandbox disabled.

PostgreSQL is pinned to 19.0. For an existing 18.7 Compose installation, migrate the cluster before starting the updated stack. The application migrators apply schema changes after PostgreSQL starts. Use the following sequence for a dump and restore. See the [PostgreSQL 19 upgrade guide](https://www.postgresql.org/docs/19/upgrading.html).

Run the upgrade from the `docker` directory using the included Compose overrides.

- `postgres-18.yml` selects 18.7 and mounts the existing `beatport2rss_postgresql-data` volume. Confirm the volume name with `docker inspect postgresql` and set `POSTGRES_18_VOLUME` if your installation uses a different name.
- The base Compose configuration selects the separate `beatport2rss_postgresql-19-data` volume. Confirm that the target volume is fresh before restoring. Keep the same `POSTGRES_19_VOLUME` value for subsequent starts if you customized it.
- `postgres-restore.yml` is used only for initial setup. Set `POSTGRES_UPGRADE_USER` to a temporary superuser name absent from the source cluster and set `POSTGRES_UPGRADE_PASSWORD` to a unique password in your shell environment.

Stop the application services and suspend any external database writers. Start 18.7 on its existing volume and dump the cluster, including all databases and roles. Run the following in PowerShell 7.3 or newer, first setting `$PSNativeCommandArgumentPassing = 'Standard'`, and stop if any command fails. Use a protected backup location outside the repository in place of `BACKUP_PATH` because the dump can contain password hashes and application data.

```powershell
docker compose stop api builder collector
docker compose -f docker-compose.yml -f postgres-18.yml up -d --wait postgres
$sourceUser = docker compose exec -T postgres printenv POSTGRES_USER
if (-not $sourceUser) { $sourceUser = 'postgres' }
docker compose exec -T -e 'PGOPTIONS=-c standard_conforming_strings=on' postgres pg_dumpall -U $sourceUser -f /tmp/postgres-18.sql
docker cp postgresql:/tmp/postgres-18.sql BACKUP_PATH
docker compose -f docker-compose.yml -f postgres-18.yml stop postgres
```

Start only PostgreSQL 19.0 on the new volume and restore the dump before starting any application migrators. The `docker cp` steps preserve the dump encoding across PowerShell versions.

```powershell
docker compose -f docker-compose.yml -f postgres-restore.yml up -d --wait postgres
docker cp BACKUP_PATH postgresql:/tmp/postgres-18.sql
docker compose exec -T postgres psql -X -v ON_ERROR_STOP=1 -U $env:POSTGRES_UPGRADE_USER -d postgres -f /tmp/postgres-18.sql
```

Verify the restored databases, roles, and representative data. Using a restored superuser, disable login for the temporary restore role. Start the stack with `docker compose up -d --build` and verify that all three application migrators complete and the services can read and write data.

Keep the original 18.7 volume and verified dump until the upgrade is accepted. To roll back before accepting writes on 19.0, stop the stack and start it again with `docker compose -f docker-compose.yml -f postgres-18.yml up -d`. Account for any writes made on 19.0 before rolling back after cutover.

RabbitMQ uses a fixed hostname and a persistent volume so its node data remains available when the container is recreated. If an existing volume was created with a different hostname, back up and migrate its RabbitMQ data before switching to the fixed hostname; changing the hostname alone starts a different node.

When upgrading an existing RabbitMQ 3.13 volume, do not start it directly with the 4.4 image. Stop publishers and consumers, back up the stopped broker's data, and follow the supported upgrade path through RabbitMQ 4.2 before 4.4. Check broker health and enable all stable feature flags before each upgrade, preserving the hostname and volume. RabbitMQ 3.13 with Khepri enabled requires a different migration strategy. See the [RabbitMQ upgrade guide](https://www.rabbitmq.com/docs/upgrade) and [Erlang compatibility matrix](https://www.rabbitmq.com/docs/which-erlang). Downgrading an upgraded volume is not a supported rollback; keep a verified backup.

Database view definitions are versioned SQL resources: keep existing versions unchanged and reference the appropriate versions in migration `Up` and `Down` methods. Version `v00` drops the view.

When applying the user-plan schema change, the migration inserts both built-in plans using the stable IDs in `UserPlanIds`, then assigns every existing user the Demo plan before making `Users.UserPlanId` required. Preserve all existing user data. The application seeder runs after migrations and idempotently ensures both plans exist.

The user-plan query model requires `api.vwUserPlans`. Add a migration that uses `CreateView<ApiDbContext>("vwUserPlans")` in `Up` and `DropView<ApiDbContext>("vwUserPlans")` in `Down` before deploying the updated API.

By default, the API is available at `http://localhost:8080` and its development API reference at `http://localhost:8080/scalar`. RabbitMQ management is available at `http://localhost:15672`. Ports and service settings can be changed in `docker/.env`.

Stop the services with:

```powershell
docker compose down
```

## Frontend

The Blazor frontend is located in `web/src/Beatport2Rss.Web` and is also included in the normal full-stack Compose startup. To run only the web service, use the commands below from the `docker` directory:

```powershell
docker compose up -d --build web
docker compose ps web
docker compose logs web
```

Browse to `http://localhost:8081` by default. Set `WEB_PORT` in `docker/.env` to use a different host port; the container continues to listen on port 8080. If you need a local Compose environment file, create one from the template with `Copy-Item .env.example .env`.

Set `REDIS_PASSWORD` as described in [Redis and distributed caching](#redis-and-distributed-caching). Starting `web` also starts Redis. The API, database and messaging services start separately. Rebuild the frontend after making changes with:

```powershell
docker compose up -d --build web
```

Stop only the frontend with:

```powershell
docker compose stop web
```

For local development without Docker, configure a reachable Redis instance using the `RedisOptions` settings below. Run the HTTPS profile from the repository root:

```powershell
dotnet run --project .\web\src\Beatport2Rss.Web\Beatport2Rss.Web.csproj --launch-profile https
```

Registration, email confirmation and sign-in require the API. Compose sets `ApiBaseUrl` to `http://api:8080`. Outside Compose it defaults to `http://localhost:5162`. This address is separate from the public `EMAIL_CONFIRMATION_URI`.

### Web sessions

Serve Web over HTTPS for the Secure, HttpOnly sign-in cookie. Sign in at `/login` to access `/app`. The default is a browser-session cookie, which some browsers may restore. Selecting **Remember me** keeps the cookie across browser restarts. Web expires a persistent session at the earlier of its configured inactivity deadline and absolute expiration. Automatic token refresh and prefetch requests leave the inactivity deadline unchanged. The API also caps the persistent session's credentials at the absolute expiration.

Web stores protected authentication tickets and API tokens in Redis. Compose persists the Data Protection key ring in the `web-keys` volume mounted at `/keys`. Keep both the Redis data and the key ring when replacing the Web container. Restrict access to the key volume and use encrypted storage in production. Losing the ticket or the keys invalidates the Web session.

Set both required API settings, `PersistentSessionOptions:IdleTimeoutInDays` and `PersistentSessionOptions:AbsoluteLifetimeInDays`. For Compose, set `PERSISTENT_SESSION_IDLE_TIMEOUT_IN_DAYS` and `PERSISTENT_SESSION_ABSOLUTE_LIFETIME_IN_DAYS`. The example environment file uses 30 and 90 days. The API supplies the idle timeout and absolute expiration to Web during sign-in. Configuration changes apply to new persistent sessions.

Run one Web instance at a time. Each request checks whether the access token needs renewal. Web serializes refreshes locally and re-reads the ticket before rotating tokens. Multiple instances require distributed coordination (#155). Logout removes the local ticket and requests revocation of the current API session.

## Build and tests

Install the .NET 11 SDK and start Docker, then run these commands from the repository root:

```powershell
dotnet restore Beatport2Rss.slnx
dotnet build Beatport2Rss.slnx --configuration Debug --no-restore
dotnet test --solution Beatport2Rss.slnx --configuration Debug --no-build
```

GitHub Actions runs all three commands for pull requests targeting `main`. Pushes to `main` restore dependencies and build in Release without running tests.

## Redis and distributed caching

Generate a random `REDIS_PASSWORD` for `docker/.env`. It must contain at least 32 ASCII letters, digits, hyphens, or underscores. From the `docker` directory, this PowerShell example fills in a missing or blank entry without printing the generated value.

```powershell
$localEnv = Get-Content -LiteralPath .env -Raw
if ($localEnv -notmatch '(?m)^REDIS_PASSWORD=') {
    $localEnv = $localEnv.TrimEnd() + "`nREDIS_PASSWORD="
}
if ($localEnv -match '(?m)^REDIS_PASSWORD=\r?$') {
    $redisPassword = [Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $localEnv -replace '(?m)^REDIS_PASSWORD=(?=\r?$)', "REDIS_PASSWORD=$redisPassword" |
        Set-Content -LiteralPath .env -NoNewline
    Remove-Variable redisPassword
}
Remove-Variable localEnv
docker compose up -d --wait redis
```

Compose reads `REDIS_PASSWORD` from `.env` and mounts it as a secret. Redis uses the mounted value to generate an ACL entry. Restrict access to the plaintext `.env` file and avoid sharing output from `docker compose config --environment`, which can expose its values. In production, inject `REDIS_PASSWORD` into Compose from the deployment secret store. Supply the same password to authorized clients through their configuration secret provider, using `RedisOptions__Password` for an environment variable. Recreate Redis and restart clients when rotating the shared password. The bundled Redis listens on `redis:6379` on the internal `redis-internal` network with no host port. Attach consuming Compose services to that network and retain any networks they already need. For a production Redis endpoint across hosts, use private connectivity and a TLS-enabled endpoint with `RedisOptions__UseTls=true`.

`REDIS_MAXMEMORY` defaults to `128mb` and `REDIS_CONTAINER_MEMORY` defaults to `512m`. Size the Redis limit for peak live entries and keep additional container memory for allocator overhead, buffers, and copy-on-write during AOF rewrites. Redis rejects writes that would exceed its configured limit under `noeviction`. Monitor memory usage, rejected writes, and available disk space.

The `redis-data` volume persists AOF data across container restarts and replacements. Redis restarts unless explicitly stopped. The once-per-second fsync policy can lose roughly the last second of writes after a crash. For a consistent offline backup, stop Redis and snapshot the entire volume, including the AOF manifest and its files, then start Redis again. To recover, restore a known-good snapshot to a replacement volume while Redis is stopped, point the deployment at that volume, start Redis, and verify health and expected keys before resuming traffic. Avoid removing the data volume during ordinary teardown.

Reference `Beatport2Rss.Common.Redis` and configure `RedisOptions:Host`, `RedisOptions:Port`, `RedisOptions:KeyPrefix`, and the password. The Compose `x-redis-client` template maps `REDIS_HOST`, `REDIS_PORT`, `REDIS_USER`, `REDIS_USE_TLS`, and `REDIS_KEY_PREFIX` to .NET configuration and mounts the password at `/run/secrets/RedisOptions__Password`. A consuming host can load that secret with `builder.Configuration.AddKeyPerFile("/run/secrets", optional: false)`. The bundled server uses the Redis `default` user and listens without TLS on `REDIS_PORT`. Use a prefix such as `production:web:`. Replicas share the same prefix and database, while other environments and services use distinct prefixes. Prefixes separate keys by convention. Use separate Redis deployments or ACLs where access must be isolated.

Set `RedisOptions:ConnectTimeoutMilliseconds`, `RedisOptions:SyncTimeoutMilliseconds`, and `RedisOptions:AsyncTimeoutMilliseconds` to tune connection, synchronous command, and asynchronous command timeouts. Each defaults to 2000 milliseconds and must be positive. `RedisOptions:ConnectRetry` controls retries during the initial connection and defaults to 0. For environment variables, use `__` in place of `:`, for example `RedisOptions__ConnectTimeoutMilliseconds=3000`.

```csharp
using Beatport2Rss.Common.Redis;
using Microsoft.Extensions.Caching.Distributed;

builder.Services.AddBeatport2RssRedis(builder.Configuration);
// In a consuming service, inject IDistributedCache as cache.
await cache.SetStringAsync("example", "value", new DistributedCacheEntryOptions
{
    AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1),
    SlidingExpiration = TimeSpan.FromMinutes(10)
}, cancellationToken);
```

The entry expires after ten idle minutes or one hour from creation, whichever comes first. Reads and refreshes renew sliding expiration within the absolute limit. A missing or expired entry returns null. Redis failures throw. The `redis` health check is tagged `ready` and probes Redis using the shared authenticated connection. Leave `Microsoft.AspNetCore.Caching.StackExchangeRedis.UseForceReconnect` at its default of false so StackExchange.Redis can reconnect the shared multiplexer. Enabling that switch allows the cache provider to dispose the connection while other consumers still use it.

Run the Redis unit and integration test projects under `common/tests`. The integration tests require Docker and start disposable Redis containers.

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
