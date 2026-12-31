# Beatport2Rss

Beatport2Rss is a .NET project for collecting Beatport releases for followed artists and labels and making these releases available as RSS feeds. It includes account, feed, and subscription management, scheduled collection, release processing, and scheduled RSS document generation.

**Development status:** Beatport2Rss is under active development. Breaking changes may occur before the first release.

## Run with Docker Compose

Prerequisites: Docker with the Compose plugin and valid Beatport credentials.

The standard Compose stack runs API, Web, Builder, Collector, and Interceptor in the .NET `Development` environment. Use a deployment-specific Compose override to set `DOTNET_ENVIRONMENT` for other environments.

From the repository root, create and edit the local environment file:

```powershell
Set-Location docker
Copy-Item .env.example .env
```

Update `docker/.env` with your Beatport credentials and secure values for the database, RabbitMQ, JWT, and Resend settings. Do not commit this file; local `.env` files are ignored by Git.

Set `REFRESH_TOKEN_ROTATION_KEY` to a separate secret from `JWT_SIGNING_KEY`. Generate 32 random bytes per environment and encode them as hex or Base64. All API instances must share the same rotation key across restarts so retries produce the same refresh token. Outside Compose, use `RefreshTokenOptions__RotationKey`.

Set `RSS_FEED_WEBSITE` to the public absolute HTTP(S) website URL used by the RSS channel link. The local default is `http://localhost:8081/`; update it when changing `WEB_PORT` or deploying publicly. Do not use the internal Compose service address.

For optional email confirmation, see [Email delivery](docs/operations.md#email-delivery). Before starting the stack, [set the Redis password](#redis-password). For existing installations, check the [PostgreSQL](docs/operations.md#postgresql-upgrade) and [RabbitMQ](docs/operations.md#rabbitmq-upgrade) upgrade procedures before starting the updated stack.

```powershell
docker compose up --build
```

By default, the API is available at `http://localhost:8080` and its development API reference at `http://localhost:8080/scalar`. RabbitMQ management is available at `http://localhost:15672`. Ports and service settings can be changed in `docker/.env`.

Stop the services with:

```powershell
docker compose down
```

### Run with tracing

From the `docker` directory, add the tracing override when starting the stack.

```powershell
docker compose -f docker-compose.yml -f docker-compose.tracing.yml up -d --build
```

Open [Jaeger](http://localhost:16686) after making a request. The default trace retention is seven days. See [Tracing operations](docs/operations.md#tracing) for retention, external OTLP endpoints, and verification.

## Frontend

After sign-in, `/app` opens My Feeds at `/app/feeds`. Create a feed by entering
a name, then open its page to rename or delete it and copy its RSS URL.
When renaming a feed, choose whether to keep its RSS URL or regenerate the slug. The RSS document becomes available
after Builder generates it.

Set Web's `PublicRssBaseUrl` to the public API base URL that feed readers can
reach. Compose reads `PUBLIC_RSS_BASE_URL` and defaults to
`http://localhost:<API_PORT>`. When running Web directly, the setting defaults
to `ApiBaseUrl`.

The signed-in menu also links to Public Feeds (`/app/feeds/public`), Tags (`/app/tags`), and
Subscriptions (`/app/subscriptions`). Tags supports creating, renaming, and deleting your own tags, with name search and cursor pagination. If a page becomes empty after tags are removed, the list returns to the first page.

In Subscriptions, select Artist or Label, enter a Beatport name, and search.
Each new search starts on page 1. Use Previous and Next to browse the results.
If a page becomes empty as results change, use Previous to return to earlier
results. Select Request subscription next to a result to queue it for background processing.

The Blazor frontend is located in `web/src/Beatport2Rss.Web` and is also included in the normal full-stack Compose startup. To run only the web service, use the commands below from the `docker` directory:

```powershell
docker compose up -d --build web
docker compose ps web
docker compose logs web
```

Browse to `http://localhost:8081` by default. Set `WEB_PORT` in `docker/.env` to use a different host port; the container continues to listen on port 8080. If you need a local Compose environment file, create one from the template with `Copy-Item .env.example .env`.

Set `REDIS_PASSWORD` as described in [Redis password](#redis-password). Starting `web` also starts Redis. The API, database and messaging services start separately. Rebuild the frontend after making changes with:

```powershell
docker compose up -d --build web
```

Stop only the frontend with:

```powershell
docker compose stop web
```

For local development without Docker, configure a reachable Redis instance using the [Redis integration settings](CONTEXT.md#redis-integration). Run the HTTPS profile from the repository root:

```powershell
dotnet run --project .\web\src\Beatport2Rss.Web\Beatport2Rss.Web.csproj --launch-profile https
```

Registration, email confirmation and sign-in require the API. Compose sets `ApiBaseUrl` to `http://api:8080`. Outside Compose it defaults to `http://localhost:5162`. This address is separate from the public `EMAIL_CONFIRMATION_URI`.

## Build and tests

Install the .NET 11 SDK and start Docker, then run these commands from the repository root:

```powershell
dotnet restore Beatport2Rss.slnx
dotnet build Beatport2Rss.slnx --configuration Debug --no-restore
dotnet test --solution Beatport2Rss.slnx --configuration Debug --no-build
```

GitHub Actions runs all three commands for pull requests targeting `main`. Pushes to `main` restore dependencies and build in Release without running tests.

## Redis password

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

See [Redis operations](docs/operations.md#redis-operations) for secret handling, rotation, and recovery.

## Project documentation

- [Technical context](CONTEXT.md) covers architecture, domain behavior, and the repository layout.
- [Agent instructions](AGENTS.md) cover rules for working in the repository.
- [Operations](docs/operations.md) covers service upgrades, Redis, email delivery, and the legacy importer.
- [Architecture decision records](docs/adr/) explain API versioning, result mapping, refresh-token rotation, and SQL views for read models.
