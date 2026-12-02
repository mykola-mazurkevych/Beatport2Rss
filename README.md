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

Email confirmation is disabled by default. Its lifetime must be between 24 and 168 hours. Set `EMAIL_CONFIRMATION_FROM` to a sender address on a domain verified with your email provider and `EMAIL_CONFIRMATION_URI` to the public confirmation page URI without the ID. The ID is appended to the URI. The `/confirm-email/{id}` page is currently a placeholder and cannot confirm an email address. The subject, HTML, and plain-text content are rendered from Scriban templates embedded in API Application; no provider-managed template is required. Template resources are stored under `EmailTemplates/<name>/`, where `<name>` is the email data type name without the `EmailData` suffix.

Start the services in the same terminal:

```powershell
docker compose up --build
```

Compose starts PostgreSQL, RabbitMQ, the token interceptor, separate API, Builder, and Collector migrators, the API and workers, and the standalone web frontend. Each migrator runs after PostgreSQL is healthy and applies migrations only to its service's database. The API and workers wait for their own migrator to finish successfully, so a migration failure in one service does not block the others.

RabbitMQ uses a fixed hostname and a persistent volume so its node data remains available when the container is recreated. If an existing volume was created with a different hostname, back up and migrate its RabbitMQ data before switching to the fixed hostname; changing the hostname alone starts a different node.

Database view definitions are versioned SQL resources: keep existing versions unchanged and reference the appropriate versions in migration `Up` and `Down` methods. Version `v00` drops the view.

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

The frontend starts independently of the API and other backend services. The confirmation page uses the server-side `ApiBaseUrl` (default `http://localhost:5162`); with Compose the web service listens on `http://localhost:8081` and calls the API at `http://api:8080`. It shows a retryable error if the API is unavailable.

## Email confirmation

Registration always creates a Pending account. Email confirmation is disabled by default; keep it disabled until the confirmation link is implemented. Its application settings are:

| API setting | Compose variable | Purpose |
| --- | --- | --- |
| `ResendOptions__ApiToken` | `RESEND_API_TOKEN` | Valid Resend API key. Keep it in API user secrets, environment or a secret manager, never in the web container. |
| `EmailConfirmationOptions__IsEnabled` | `EMAIL_CONFIRMATION_IS_ENABLED` | Enables confirmation creation, delivery, and submission. |
| `EmailConfirmationOptions__LifetimeInHours` | `EMAIL_CONFIRMATION_LIFETIME_IN_HOURS` | Confirmation lifetime, from 24 to 168 hours inclusive. |
| `EmailConfirmationOptions__TemplateName` | `EMAIL_CONFIRMATION_TEMPLATE_NAME` | Resend template name or ID. |

The current sender passes `hours`, `expiresAt`, and `confirmationLink` to the Resend template. The link is currently empty.

When confirmation is disabled (the default), no new confirmation or delivery work is generated and confirmations cannot be submitted, although existing confirmation state can still be read. An authenticated user with the `admin` role can use `PUT /users/{id}/activation` to activate **another** user regardless of whether email delivery is enabled. Activation changes account status only; it does not create or confirm an email confirmation and is not proof of email ownership. Role issuance is not implemented yet, so the endpoint is not currently usable with the application's tokens.

Opening a confirmation email link only reads state; the recipient must press **Confirm email**. The API does not sign the recipient in. Expiry does not change account status; a completed confirmation can still be acknowledged, but cannot reactivate a user deactivated after confirmation. `UserCreated` and `EmailConfirmationCreated` are routed through RabbitMQ; the latter triggers `SendEmailConfirmationCommand`. The lifetime starts when the confirmation is created. Replayed events can create multiple confirmations and send multiple emails. The delivery command skips expired or confirmed records and uses a stable Resend idempotency key; this does not guarantee exactly-once delivery. Confirmation IDs are secret link credentials: restrict access to the confirmation table, Wolverine message tables, backups, dead letters, and provider idempotency keys. Configure external access logs and telemetry to omit/redact the full `/email-confirmations/{id}` path and `/confirm-email` query string. Do not enable provider link tracking for these capability URLs.

Confirming the address locks the user while checking the confirmation, then saves the confirmation and an `EmailConfirmed` event together. Concurrent requests for the same confirmation do not enqueue another event. Activation is asynchronous: the event handler invokes `UpdateUserStatusCommand` through Mediator, which activates the user only if the account is still Pending and the current email address exactly matches the confirmed address.

The new delivery messages do not have an envelope expiry; if processing is delayed, they remain queued until handled, but expired confirmations are not sent.

**Database handoff:** EF migrations for `api."EmailConfirmations"` and `api."vwEmailConfirmations"` are included. Existing hash-based links cannot be converted to the new ID-based links and must be reissued. The delivery queue uses the existing `api_messaging` Wolverine storage.

The landing page and the `/register` and `/login` informational placeholders run independently of the API and other backend services. Use the shared language switch to choose English or Ukrainian; the choice is remembered in the browser.

## Build and tests

Install the .NET 11 SDK, then run these commands from the repository root:

```powershell
dotnet restore Beatport2Rss.slnx
dotnet test Beatport2Rss.slnx
```

The confirmation and activation integration tests also run against PostgreSQL when `EMAIL_CONFIRMATION_TEST_POSTGRES` is set to a local test-server connection string with permission to create and drop a disposable database. No real emails or Resend credentials are needed for tests.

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
