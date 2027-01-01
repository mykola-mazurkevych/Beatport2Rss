# Operations

## PostgreSQL upgrade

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

## RabbitMQ upgrade

RabbitMQ uses a fixed hostname and a persistent volume so its node data remains available when the container is recreated. If an existing volume was created with a different hostname, back up and migrate its RabbitMQ data before switching to the fixed hostname; changing the hostname alone starts a different node.

When upgrading an existing RabbitMQ 3.13 volume, do not start it directly with the 4.4 image. Stop publishers and consumers, back up the stopped broker's data, and follow the supported upgrade path through RabbitMQ 4.2 before 4.4. Check broker health and enable all stable feature flags before each upgrade, preserving the hostname and volume. RabbitMQ 3.13 with Khepri enabled requires a different migration strategy. See the [RabbitMQ upgrade guide](https://www.rabbitmq.com/docs/upgrade) and [Erlang compatibility matrix](https://www.rabbitmq.com/docs/which-erlang). Downgrading an upgraded volume is not a supported rollback; keep a verified backup.

## Wolverine startup

Collector, Builder, and API share the Wolverine host configuration. It explicitly sets the Production profile to `TypeLoadMode.Dynamic`, so Wolverine compiles handlers at runtime. Development uses Wolverine's default dynamic mode. The shared project references `WolverineFx.RuntimeCompilation`, which is included in each host's published output. The standard Release publish requires neither a handler generation step nor an SDK in the runtime image.

On a disposable Compose deployment with a configured `docker/.env`, rebuild and check all three hosts from the repository root:

```powershell
docker compose --project-directory docker up -d --build --wait --wait-timeout 180 collector builder api
docker compose --project-directory docker ps -a collector builder api
docker compose --project-directory docker logs --tail 400 collector builder api
```

Confirm the three hosts stay healthy across consecutive health checks and Wolverine starts without missing prebuilt types or runtime compiler errors. With a feed subscription that has a new Beatport release, let the Collector job run. Trace the release's Beatport ID from Collector through the `ReleaseCollected` event to a matching new row in `builder."Releases"`.

## Tracing

The optional Compose tracing override sends spans from API, Web, Collector, Builder, and Interceptor to Jaeger over OTLP/gRPC. The Jaeger UI listens on `127.0.0.1:16686`, and OTLP stays on the Compose network. API, Collector, and Builder also export Wolverine messaging and Quartz job spans.

Set `OTEL_SERVICE_NAME` in an application's environment to override its name in Jaeger. An unset, empty, or whitespace-only value uses the host default. The defaults are `beatport2rss-api`, `beatport2rss-web`, `beatport2rss-collector`, `beatport2rss-builder`, and `beatport2rss-interceptor`.

Jaeger stores spans in Badger on the `jaeger-data` volume. Set `JAEGER_TRACE_RETENTION` in `docker/.env` to change the default of `168h` for new spans. From the `docker` directory, apply the setting with:

```powershell
docker compose -f docker-compose.yml -f docker-compose.tracing.yml up -d --force-recreate jaeger
```

Keep the volume when recreating containers. The volume is local to the Docker host. To turn off local tracing, stop Jaeger with the same pair of Compose files, then run `docker compose up -d` with the base file to remove the tracing environment from the application containers.

For an external OTLP receiver, set `OTEL_EXPORTER_OTLP_ENDPOINT` and `OTEL_EXPORTER_OTLP_PROTOCOL` in each application's environment. Use `grpc` for an OTLP/gRPC endpoint, or `http/protobuf` for OTLP/HTTP. With HTTP, the exporter appends `/v1/traces` to the generic endpoint. The trace-specific settings `OTEL_EXPORTER_OTLP_TRACES_ENDPOINT` and `OTEL_EXPORTER_OTLP_TRACES_PROTOCOL` override their generic counterparts independently. For a trace-specific HTTP endpoint, supply the full URL including its trace path. Export is disabled when both endpoints are empty. The one-shot migrators have no tracing registration.

To verify tracing, request an existing feed's RSS URL and look for API and Builder spans in the same trace. After Collector finds a new release, open the `Quartz.Job.Execute` trace for `CollectReleasesJob`. Follow `QueueReleaseCollectionCommand` and `CollectReleasesCommand` through the `ReleaseCollected` send spans to `ReleaseCollectedHandler` and `CreateReleaseCommand` in Builder. Save a trace ID, recreate Jaeger using the command above, and look up the same ID. To check application availability with the tracing backend unavailable, stop only Jaeger and repeat an application request.

HTTP spans use route templates where available. Web's email confirmation client uses the API route template even when `ApiBaseUrl` includes a path prefix. Health probes are filtered, and raw URLs, query strings, request headers, and bodies are excluded. Wolverine keeps failed handler spans with their error status while omitting exception events. Spans from other sources that carry exception events with potentially sensitive details are filtered before export. Keep the email confirmation redaction requirements in mind when adding instrumentation or using an external receiver.

## Redis operations

For local setup, see [Redis password](../README.md#redis-password).

Compose reads `REDIS_PASSWORD` from `.env` and mounts it as a secret. Redis uses the mounted value to generate an ACL entry. Restrict access to the plaintext `.env` file and avoid sharing output from `docker compose config --environment`, which can expose its values. In production, inject `REDIS_PASSWORD` into Compose from the deployment secret store. Supply the same password to authorized clients through their configuration secret provider, using `RedisOptions__Password` for an environment variable. Recreate Redis and restart clients when rotating the shared password. The bundled Redis listens on `redis:6379` on the internal `redis-internal` network with no host port. Attach consuming Compose services to that network and retain any networks they already need. For a production Redis endpoint across hosts, use private connectivity and a TLS-enabled endpoint with `RedisOptions__UseTls=true`.

`REDIS_MAXMEMORY` defaults to `128mb` and `REDIS_CONTAINER_MEMORY` defaults to `512m`. Size the Redis limit for peak live entries and keep additional container memory for allocator overhead, buffers, and copy-on-write during AOF rewrites. Redis rejects writes that would exceed its configured limit under `noeviction`. Monitor memory usage, rejected writes, and available disk space.

The `redis-data` volume persists AOF data across container restarts and replacements. Redis restarts unless explicitly stopped. The once-per-second fsync policy can lose roughly the last second of writes after a crash. For a consistent offline backup, stop Redis and snapshot the entire volume, including the AOF manifest and its files, then start Redis again. To recover, restore a known-good snapshot to a replacement volume while Redis is stopped, point the deployment at that volume, start Redis, and verify health and expected keys before resuming traffic. Avoid removing the data volume during ordinary teardown.

### Redis lock operations

All workers coordinating on the same resource must use the same Redis database,
scope, and logical key. Use separate Redis databases or deployments for separate
environments. Keep lock keys on a Redis deployment with `noeviction`. If using
restricted ACLs, allow the StackExchange.Redis lock operations for the
`lock:*` key pattern, including conditional writes and scripting for owner-checked
renewal and release.

A Redis restart, restored snapshot, or failover can discard lock state. During
an outage an acquisition can fail after Redis applied the write. The provider
attempts owner-checked cleanup and the lease TTL bounds the life of any
unconfirmed key. Monitor Redis failures and lease loss alongside contention. Configure a common
wait budget across hosts with the required `RedisDistributedLockOptions:AcquisitionTimeout`
setting.

Lease loss signals the caller to stop work. Cancellation is cooperative, and a
paused or disconnected worker may resume after another worker acquires the
same key. Use database concurrency controls, such as an optimistic concurrency
token or a conditional update, wherever a stale worker could commit changes.
Use idempotency for retried external side effects.

## Email delivery

Email confirmation delivery is disabled by default. Configure these API options through the corresponding Compose variables:

| Option | Environment variable | Purpose |
| --- | --- | --- |
| `IsEnabled` | `EMAIL_CONFIRMATION_IS_ENABLED` | Enable confirmation creation and delivery. |
| `LifetimeInHours` | `EMAIL_CONFIRMATION_LIFETIME_IN_HOURS` | Link lifetime, from 24 to 168 hours inclusive. |
| `From` | `EMAIL_CONFIRMATION_FROM` | Sender address on a domain verified with Resend. |
| `Uri` | `EMAIL_CONFIRMATION_URI` | Public absolute HTTP(S) URL of the web page, ending in `/confirm-email`, without the ID, credentials, query, or fragment. |

Supply a valid `RESEND_API_TOKEN` and verify the sender domain with Resend before enabling delivery. Even when delivery is disabled, the options must pass validation. For local use, the public URI must be reachable by the email recipient; a Compose service name is not a public address. The sender appends the confirmation ID to produce `/confirm-email/{id}`. API Infrastructure registers the Resend delivery provider from `Common.Email.Resend`. The provider renders subject, HTML, and plain-text content from Scriban templates embedded in API Application under `EmailTemplates/Confirmation/`; no provider-managed template is required.

Confirmation IDs are secret link credentials: restrict access to confirmation records, message storage, backups, dead letters, and provider idempotency keys. Configure external access logs and telemetry to redact the full `/email-confirmations/{id}` and `/confirm-email/{id}` paths, and do not enable provider link tracking.

## Legacy importer

Run `dotnet run --project tools/src/Beatport2Rss.Importer` and provide the legacy SQL Server
connection string and source and destination user IDs when prompted. Use a read-only account
for the legacy database. The importer uses the API application commands and needs
`ConnectionStrings:ApiDbContext`, `RabbitMQOptions`, and `EmailConfirmationOptions` through
the shared .NET user secrets or environment variables. The API database account needs write
access to the API and Wolverine messaging schemas.

Feeds, tags, subscriptions, and their relationships are imported for the specified user.
Already-existing feeds, tags, and relationships are ignored when the API reports a conflict.
Existing feeds and tags are matched by name; new ones receive API-generated slugs.
Subscription creation is asynchronous and requires the Collector and RabbitMQ to be running.
The importer does not wait for subscriptions to appear: relationships whose subscriptions are
not yet available in the API are reported and can be imported by running the tool again.
Other command errors are reported. The importer does not check Builder or Collector projections.
