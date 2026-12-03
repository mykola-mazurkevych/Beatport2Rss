# Beatport2Rss

Beatport2Rss is a .NET project for collecting Beatport releases for followed artists and labels. Its goal is to make these releases available as RSS feeds. The project is under active development: account, feed, and subscription management, scheduled collection, and release processing are implemented, while RSS document generation is still in development.

## Current status

- **API:** versioned REST API for users and sessions, feeds, subscriptions, and tags.
- **Collector:** scheduled worker that retrieves releases from Beatport and publishes collected release events.
- **Builder:** processes release and management events and stores the corresponding data; it also removes stale releases.
- **Token interceptor:** gRPC service used by workers to obtain Beatport access tokens.
- **RSS output:** the API exposes stored RSS documents at `/feeds/{slug}/rss`; scheduled RSS document generation is still in development.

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

## Run with Docker Compose

Prerequisites: Docker with the Compose plugin and valid Beatport credentials.

From the repository root, create and edit the local environment file:

```powershell
Set-Location docker
Copy-Item .env.example .env
```

Update `docker/.env` with your Beatport credentials and secure values for the database, RabbitMQ, JWT, and Resend settings. Do not commit this file; local `.env` files are ignored by Git.

### Administrator configuration

Set `ADMIN_EMAIL_ADDRESS` in the local `docker/.env` file to the administrator account's email address. Compose passes it to the API as `Admin__EmailAddress`. For local development outside Compose, set `Admin__EmailAddress` in the API process environment; a `.env` file is not automatically loaded by the application. In deployment, set `Admin__EmailAddress` through the hosting environment. Leave it unset to prevent new administrator claims from being issued.

Create the account through normal registration and confirm its email before signing in as administrator. The configured address identifies an account; it is not an authentication credential. Confirmation must apply to the account's current email address. The confirmation-completion endpoint is being developed separately; until it is available, a newly registered account cannot complete this setup.

The configured administrator cannot change its own email address. To replace it, first register and confirm the replacement account, then change the configured address and refresh the replacement's session. Existing access tokens can retain their administrator claim until they expire; changing configuration does not immediately revoke them.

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
- The localized `/confirm-email/{id}` page checks the link with GET after becoming interactive; opening it does not confirm anything. An explicit button click sends `PUT /email-confirmations/{id}` with `{"confirmed":true}` and expects 204. **This PUT endpoint is not implemented in the current `main` API**, so the page cannot complete confirmation until the missing backend functionality is reconciled from the feature branch. Uncertain PUT outcomes require a status check before retrying.

The existing `PUT /users/current/status` endpoint is restricted to administrators and retains its existing active/inactive behavior. It updates account status only and does not confirm an email address. Account, reminder, and resend UI, resend throttling, and reverification after changing an email address are deferred.

Start the services in the same terminal:

```powershell
docker compose up --build
```

Compose starts PostgreSQL, RabbitMQ, the token interceptor, separate API, Builder, and Collector migrators, the three backend application services, and the standalone web frontend. Each migrator runs after PostgreSQL is healthy and applies migrations only to its service's database. The API and workers wait for their own migrator to finish successfully, so a migration failure in one service does not block the others.

RabbitMQ uses a fixed hostname and a persistent volume so its node data remains available when the container is recreated. If an existing volume was created with a different hostname, back up and migrate its RabbitMQ data before switching to the fixed hostname; changing the hostname alone starts a different node.

Database view definitions are versioned SQL resources: keep existing versions unchanged and reference the appropriate versions in migration `Up` and `Down` methods. Version `v00` drops the view.

The owner must add and apply an API database migration that creates `vwUserPlans` using `Persistence/Views/vwUserPlans.v01.sql` (and drops it using `v00` on rollback) before deploying the user-plan query repository.

When applying the user-plan schema change, the migration inserts both built-in plans using the stable IDs in `UserPlanIds`, then assigns every existing user the Demo plan before making `Users.UserPlanId` required. Preserve all existing user data. The application seeder runs after migrations and idempotently ensures both plans exist.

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

Starting only `web` does not start or require the API, database, messaging services, or valid Beatport credentials. Rebuild the frontend after making changes with:

```powershell
docker compose up -d --build web
```

Stop only the frontend with:

```powershell
docker compose stop web
```

For local development without Docker, run the web project from the repository root:

```powershell
dotnet run --project .\web\src\Beatport2Rss.Web\Beatport2Rss.Web.csproj
```

The frontend can start independently of the API, but confirmation link checks require it. Compose configures the web container's `ApiBaseUrl` as `http://api:8080`; outside Compose, configure `ApiBaseUrl` for your API (the default is `http://localhost:5162`). This internal API address is separate from the public `EMAIL_CONFIRMATION_URI`.
The `/register` page is an informational placeholder. Use the shared language switch to choose English or Ukrainian; the choice is remembered in the browser.

## Build and tests

Install the .NET 11 SDK, then run these commands from the repository root:

```powershell
dotnet restore Beatport2Rss.slnx
dotnet test Beatport2Rss.slnx
```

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
