# Gym One Fitness · API

The shared API will serve the Gym One Fitness mobile and web apps. It will manage memberships, bookings, check-ins, workout records and progress.

## v0.1 foundation

[API #3](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/3) provides a runnable API, IdentityServer host and worker. The Facilities module resolves the gym’s local date from an injected clock and a configured IANA time zone. It has no public HTTP route. [API #7](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/7) activates the identity host as an OIDC authority for one fictional account. [API #8](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/8) adds the protected Foundation account read. [API #10](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/10) adds [durable outbox delivery](#durable-outbox-delivery). The worker runs no business jobs. Use fictional data only.

### Start with Docker Compose

Use `dev` for the current Foundation code. Choose the check that answers your question:

| Question | Route | Evidence |
| --- | --- | --- |
| Can all three hosts reach their own stores? | Start Compose below, or run the [disposable smoke test](#stop-restart-and-reset). | Compose checks connectivity. The smoke test also checks role isolation and persistence of a marker. |
| Does a protected request return the correct account or refusal? | Run the [clean build and checks](#clean-build-and-checks) with Docker available. | Isolated PostgreSQL migrations and fixtures, a real HTTP pipeline, controlled tokens and the pinned contract. No existing Compose stack is needed. |
| Which schema does a host need? | Inspect the [migration inventory](docs/database/migrations.md#foundation-migrations) before [running hosts locally](#run-locally). | Context, target database, migration ID and separate seed requirements. |

For a first run, use the integration tests for the account journey. The stock Compose stack starts **empty** on a new volume. A green readiness probe only checks `SELECT 1`.

[API #4](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/4) runs the three hosts and PostgreSQL together. Install Docker with the Compose plugin, a POSIX shell and OpenSSL. On Windows use WSL. Run from the repository root with the Docker engine running. The images build the .NET projects, so this route needs no local SDK or database.

```sh
./deploy/local/init-secrets.sh
docker compose up --build --wait
docker compose ps
```

PostgreSQL initialises the [local databases and roles](deploy/local/init.sql) on an empty volume. The hosts wait until the database accepts TCP connections. Compose waits for the [readiness probes](Dockerfile). Only the three HTTP ports are published, all on loopback. The database stays inside the Compose network. The stack has no live integrations.

| Service | Readiness URL | Local store and runtime role |
| --- | --- | --- |
| `api` | http://127.0.0.1:5100/health/ready | `gym_one_fitness` · `gym_api` |
| `identity` | http://127.0.0.1:5101/health/ready | `gym_one_identity` · `gym_identity` |
| `worker` | http://127.0.0.1:5102/health/ready | `gym_one_fitness` · `gym_worker` |

If a port is occupied, copy [.env.example](.env.example) to `.env` and change the port. When changing `IDENTITY_PORT`, also set `IDENTITY_ISSUER` to the matching origin so discovery and token issuers stay aligned. The example time zone is fictional configuration. Keep all credentials out of both files.

The [setup script](deploy/local/init-secrets.sh) generates five random credentials in the ignored, owner-only `.local/secrets` directory: the PostgreSQL bootstrap password, the three host database passfiles and the local identity web client secret. Compose mounts the bootstrap password only into PostgreSQL. Each host receives only its own credentials. The files are readable by the containers’ non-root users, so keep the parent directory private. Rerunning setup preserves a complete set, adds a missing web client secret to an older four-file set and rejects a partial set. Keep the files with the volume. If they are lost, restore them or reset the disposable environment.

The Compose identity host runs in `Development` with the local client redirects and generates an ephemeral signing key; it reads the web client secret from its mounted secret file and does not enable seeding automatically. The Compose API host also runs in `Development` so its local auth defaults load, with `Auth__Issuer` supplied from `IDENTITY_ISSUER` and internal metadata discovery from `Auth__MetadataAddress` at the Compose identity service. Apply both identity migrations (and set the guarded seed variables if fictional sign-in is needed) before using the OIDC endpoints; see [Identity authority](#identity-authority) and [Protected account read](#protected-account-read).

### Stop, restart and reset

- Run `docker compose down` to remove containers and keep the named data volume. Run `docker compose up --wait` to start again with retained data.
- Run `docker compose down --volumes` **only to discard all local database data**. To generate new credentials after discarding the volume, remove the five generated files in `.local/secrets` and repeat the start commands. Initialisation runs only with a fresh volume.

Run `./deploy/local/smoke.sh` with Docker, OpenSSL and curl for the [disposable smoke test](deploy/local/smoke.sh). It creates a separate project with temporary credentials and ports, checks both probes for every host and checks database access. It writes one fictional marker, recreates the containers and confirms the marker survived. It removes its containers, local images, volume and temporary secrets. The [Compose workflow](.github/workflows/compose.yml) runs the same check on pushes to `dev` and pull requests.

### Clean build and checks

Install the SDK pinned in [global.json](global.json) and run these commands from the repository root. Restore needs NuGet access. Unit, architecture and functional tests run without a database; integration tests use Testcontainers to start a disposable PostgreSQL 18.6 container and need Docker.

```sh
dotnet restore
dotnet format --verify-no-changes --no-restore
dotnet build --no-restore
dotnet test --no-build
```

The [development guide](docs/development.md#foundation-checks) describes the xUnit and ArchUnitNET checks. [Directory.Build.props](Directory.Build.props) enables nullable checks and warnings as errors. [Directory.Packages.props](Directory.Packages.props) pins direct dependencies.

After building, repeat the [account checks](docs/development.md#account-and-identity-checks) alone with:

```sh
dotnet test --no-build tests/Integration/GymOneFitness.IntegrationTests --filter 'FullyQualifiedName~Account'
```

For pull requests also run `node --test .github/scripts/check-pr.test.mjs`. Read the [engineering handoff](.github/ENGINEERING.md) and [repository instructions](AGENTS.md).

### Users persistence foundation

[API #5](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/5) adds the [Users module](src/Modules/GymOneFitness.Users) owning the `users` schema in the business database. The reviewed migration ID is `20261224153415_InitialCreate`; it creates `users.users` with `id`, `issuer`, `subject`, `status`, `created_at`, `updated_at` and `version`, a unique `(issuer, subject)` mapping and its own `users.__ef_migrations_history` table. The API and worker register the module. Neither runs this migration or the business seed on startup. The identity host has a separate opt-in seed.

`IUsersSeeder.SeedFictionalUserAsync(issuer)` requires the configured `Auth__Issuer` value. It inserts the fictional account `01a27100-0000-7000-8000-000000000001` mapped to that issuer and subject `fictional-foundation-user`; it rejects missing, relative, non-HTTP(S), whitespace, control-character, user-info, query or fragment values. The old placeholder issuer is not a default. Repeating the call with the same `(issuer, subject)` preserves the existing record without duplicates; changing the configured issuer for the same account fails the primary-key constraint instead of creating or overwriting another mapping. Sign-in credentials, MFA and sessions remain in the separate `gym_one_identity` database.

[UsersPersistenceTests](tests/Integration/GymOneFitness.IntegrationTests/UsersPersistenceTests.cs) uses Testcontainers PostgreSQL 18.6 to verify clean installation, repeated migration and seed execution, the unique mapping and failed-write rollback. These integration tests require Docker.

### Durable outbox delivery

The Worker polls `gym_one_fitness` using `ConnectionStrings__Worker`. A fresh Compose volume needs the [infrastructure migration](src/BuildingBlocks/GymOneFitness.Infrastructure/Outbox/Migrations/20261225190942_DurableOutbox.cs) and [role grants](deploy/local/outbox-grants.sql). The Worker waits for these while the health probe checks connectivity. Hosts never migrate on startup.

With the local Compose database running, use the .NET 10 SDK and `dotnet-ef` 10 to generate the SQL. Review it before applying it as the local bootstrap owner. The temporary file must be outside the repository.

```sh
script=$(mktemp)
dotnet ef migrations script --idempotent --project src/BuildingBlocks/GymOneFitness.Infrastructure --context OutboxDbContext --output "$script"
cat "$script"
docker compose exec -T postgres psql -X -v ON_ERROR_STOP=1 -U postgres -d gym_one_fitness < "$script"
docker compose exec -T postgres psql -X -v ON_ERROR_STOP=1 -U postgres -d gym_one_fitness < deploy/local/outbox-grants.sql
rm "$script"
```

`Outbox__BatchSize` defaults to 20, `Outbox__PollInterval` to `00:00:01`, `Outbox__Lease` to `00:00:30`, `Outbox__MaximumAttempts` to 5 and `Outbox__InitialBackoff` to `00:00:05`. Restart after changing settings. The production registry is empty: unknown events exhaust immediately. The [integration tests](tests/Integration/GymOneFitness.IntegrationTests/Outbox) supply the only handler and sink. Run `dotnet test --filter FullyQualifiedName~Outbox` with Docker. See [delivery and recovery](docs/persistence.md#foundation-outbox) and [role boundaries](docs/database/security.md#outbox-roles).

### Identity authority

[API #7](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/7) activates the identity host as a minimal OpenID Connect authority using Duende IdentityServer 8 and ASP.NET Core Identity for the fictional account. It keeps sign-in data in `gym_one_identity` and links the verified `(issuer, subject)` pair to the API #5 business mapping without a cross-database foreign key or email matching.

**Migrations:** apply both reviewed migrations before running the identity host. Identity tables live in schema `identity` with history table `identity.__ef_migrations_history`; Duende grants live in schema `operational` with history table `operational.__ef_migrations_history`.

| Context | Migration ID | Tables |
| --- | --- | --- |
| `IdentityDatabaseContext` | `20261224174043_InitialIdentity` | ASP.NET Core Identity tables in schema `identity` |
| `OperationalDatabaseContext` | `20261224174044_InitialOperational` | Duende persisted grants and operational tables in schema `operational` |

For an explicitly selected, disposable local database, use the EF Core 10 CLI and set `ConnectionStrings__Identity` through a protected source for the migration process. Verify the target and use a dedicated migration role. The Compose runtime accounts cannot create schemas and the database has no published host port. Run the commands one at a time from the repository root. Keep credentials out of command arguments.

```sh
dotnet ef database update --context GymOneFitness.IdentityServer.Data.IdentityDatabaseContext --project src/Hosts/GymOneFitness.IdentityServer --startup-project src/Hosts/GymOneFitness.IdentityServer
dotnet ef database update --context GymOneFitness.IdentityServer.Data.OperationalDatabaseContext --project src/Hosts/GymOneFitness.IdentityServer --startup-project src/Hosts/GymOneFitness.IdentityServer
```

**Configuration:** non-secret local defaults are in `appsettings.Development.json`: issuer `http://localhost:5101`, API scope and audience `gym.api`, mobile client `gym-mobile` with redirect `gymonefitness://oidc/callback` and signed-out redirect `gymonefitness://oidc/signed-out`, and web client `gym-web` with redirect `http://localhost:3000/oidc/callback` and signed-out redirect `http://localhost:3000/signed-out`. Environment variables override these using `Auth__Issuer`, `Auth__ApiScope`, `Auth__ApiAudience`, `Auth__Mobile__ClientId`, `Auth__Mobile__RedirectUris__0`, `Auth__Mobile__PostLogoutRedirectUris__0`, `Auth__Web__ClientId`, `Auth__Web__RedirectUris__0`, `Auth__Web__PostLogoutRedirectUris__0`. `Auth__WebClientSecret` supplies the confidential web secret or `Auth__WebClientSecretFile` points to a protected secret file; neither value may be committed. Outside `Development`, `Auth__Issuer` and web redirects must use HTTPS, `Auth__SigningCertificatePath` plus optional `Auth__SigningCertificatePassword` must provide a protected signing certificate, and `Auth__DataProtectionKeysPath` must point to an existing absolute directory for the persistent key ring. The key ring is encrypted with the signing certificate and must live outside ephemeral container storage. On Unix, the directory must be owned/readable/writable/executable by the runtime user and must not be writable by group or others. Only one signing certificate is supported: rotating to a different certificate makes existing encrypted Data Protection entries unreadable, so plan a protected backup and a fresh sign-in/reset of the old key ring rather than expecting automatic decryption with the new certificate. Production refuses to start with the development signing credential, and non-Development hosts refuse to start with a missing, non-directory or unsafely writable Data Protection path. Development uses an ephemeral signing key in memory and default local Data Protection storage unless a path is supplied. Never commit any key material or certificates.

**Tokens and sessions:** both clients use authorisation code with PKCE (`S256`), require the configured `gym.api` scope and receive 15-minute access tokens carrying issuer, subject `fictional-foundation-user`, role `Customer`, audience `gym.api` and scope `gym.api`. `offline_access` is optional; without it no refresh token is issued. Refresh tokens rotate once per use, expire after 30 days of inactivity and have a 90-day absolute limit. Replaying a consumed refresh token returns `invalid_grant` and revokes only the affected session’s refresh chain; other sessions and wrong-client attempts do not revoke it. Signing out through `/connect/endsession` reaches `/Account/Logout`, which revokes the current session’s grant chain and preserves other sessions. Local HTTP development uses `SameSite=Lax` sign-in cookies so the loopback browser flow works without HTTPS; outside `Development` sign-in cookies require HTTPS and `Secure`. Structured logs redact PKCE verifiers/challenges, authorization codes, tokens, passwords and client secrets.

**Seeding and local login:** seeding is disabled by default. Set `Seed__Enabled=true` in a non-production environment and provide `Seed__Password` of at least 15 characters; the seed creates the verified `fictional-foundation-user` account with only the `Customer` role, login username `fictional-foundation-user` and email `fictional-foundation-user@gymonefitness.example`. It uses one transaction, rolls back on failure, preserves an existing account with no duplicate on rerun and fails closed in Production or when the password is missing or short. The minimal local login form is at `/Account/Login` and receives its antiforgery token from that page; unregistered redirects, weak PKCE, wrong credentials and invalid return URLs are rejected without exposing secrets.

**Local run:** after applying both migrations, set `ConnectionStrings__Identity`, `Auth__WebClientSecret` (or `Auth__WebClientSecretFile`), and optionally `Seed__Enabled=true` with `Seed__Password` in the runtime environment, then run the identity host command under [Run locally](#run-locally). Do not put credentials in command arguments or commit them. Test redirects, certificates and shared keys belong to API #11.

[IdentityAuthorityTests](tests/Integration/GymOneFitness.IntegrationTests/IdentityAuthorityTests.cs), [IdentityPersistenceTests](tests/Integration/GymOneFitness.IntegrationTests/IdentityPersistenceTests.cs) and [IdentityDataProtectionTests](tests/Integration/GymOneFitness.IntegrationTests/IdentityDataProtectionTests.cs) use Testcontainers PostgreSQL 18.6 and HTTP tests to cover migrations, seeding, discovery, both client flows, invalid requests, token claims, refresh rotation/replay/lifetimes, restart persistence, local logout, browser-compatible local sign-in cookie attributes, persistent encrypted Data Protection keys and log/token redaction. Deployed URLs, production credentials and key rotation procedures remain outside the local integration suite.

### Test environment deployment

[API #11](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/11) adds the `.github/workflows/deploy-test.yml` workflow. Pushing an approved promotion to the protected `test` branch verifies the revision, builds three Linux images from the Dockerfile using `HOST=Api`, `HOST=IdentityServer` and `HOST=Worker`, and publishes tags `api-<sha>`, `identity-<sha>` and `worker-<sha>` to the repository's GitHub Container Registry package. The workflow then points Railway Test services `api`, `identity` and `worker` at those SHA-tagged images, waits for Railway deployment status, and polls the API and identity `/health/ready` endpoints for `Healthy`. The worker has no public domain; its readiness is checked by the configured Railway HTTP healthcheck `/health/ready`. This workflow does not compare image digests, run account or worker smoke tests, or perform automated rollback.

Configure a GitHub `test` environment secret named `RAILWAY_TOKEN` from a Railway project token scoped to the Test environment, restrict the environment to the `test` branch, and require the repository owner as a reviewer before deployment. Because Railway Hobby cannot pull private registry images, the GHCR package for this repository must be public; do not rely on private registry credentials on Hobby. The workflow never runs deployment jobs from pull requests or untrusted branches and pins actions to full commit SHAs. The deploy job uses a checked-in Python standard-library script that authenticates directly to Railway's GraphQL API with the project token header, verifies the token's Test project and environment scope, updates each service's image source, triggers deployment, checks deployment status and image metadata, and polls API and identity readiness. It installs no Railway CLI. To roll back, an owner repoints services to the previous verified SHA tag or Railway deployment after approval; no Production resource is changed. Database migrations, seed and recovery rehearsal remain separate controlled steps under API #11 and API #12; do not deploy a schema-dependent change without the matching migration evidence.

### Protected account read

[API #8](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/8) implements `GET /api/v1/account` (`getCurrentAccount`) for the approved minimal account contract pinned at docs commit `3df17fe32503405dbd25476b939d71742e11cf6c`. The API validates the bearer JWT through the configured authority using `Auth__Issuer` (required), `Auth__ApiScope` (default `gym.api`) and `Auth__ApiAudience` (default `gym.api`). Optional `Auth__MetadataAddress` overrides discovery metadata location for container networks while `Auth__Issuer` remains the exact external issuer; the Compose API sets it to the identity service’s internal discovery URL. Non-Development environments require absolute HTTPS issuer and metadata URLs; local Development defaults are in [appsettings.Development.json](src/Hosts/GymOneFitness.Api/appsettings.Development.json). API #7 access tokens carry the verified `Customer` role claim for the fictional seed.

| Result | Conditions and response |
| --- | --- |
| `200` | A valid API access token carries the `Customer` role and the verified `(iss, sub)` maps to an active user. The entire fictional response is `{"accountId":"01a27100-0000-7000-8000-000000000001"}`. |
| `401` | Missing or invalid access token, including an ID token or a failure of signature, issuer, audience, lifetime, subject or scope validation. Expect `AUTHENTICATION_REQUIRED` and `WWW-Authenticate: Bearer`. |
| `403` | Authentication succeeded but the `Customer` role or active mapping is missing. Expect the same `ACCOUNT_ACCESS_DENIED` response for each cause. |

All three responses use `Cache-Control: no-store`. Failures use `application/problem+json` with `type`, `title`, `status`, `code`, `detail` and `traceId`. Only the success body contains the account ID. Keep it out of errors and logs. Query parameters and request bodies cannot select the account. The emitted document at `/openapi/v1.json` is checked against the [pinned fixture](tests/Integration/GymOneFitness.IntegrationTests/Fixtures/README.md).

Apply the users migration, set `ConnectionStrings__Business` and `Auth__Issuer`, then run the API host. The local Compose API host runs in Development with `Auth__Issuer` set from `IDENTITY_ISSUER`. No durable security audit store is wired here: the API #9 audit trail remains in-memory and SEC-005 event coverage is a follow-up.

[AccountReadSuccessTests](tests/Integration/GymOneFitness.IntegrationTests/AccountReadSuccessTests.cs), [AccountReadAuthenticationTests](tests/Integration/GymOneFitness.IntegrationTests/AccountReadAuthenticationTests.cs), [AccountReadDenialTests](tests/Integration/GymOneFitness.IntegrationTests/AccountReadDenialTests.cs) and [AccountContractConformanceTests](tests/Integration/GymOneFitness.IntegrationTests/AccountContractConformanceTests.cs) use Testcontainers PostgreSQL 18.6 and the real bearer pipeline with controlled time to cover 200/401/403 responses, role and mapping denials, selectors, redaction, emitted OpenAPI and pinned contract agreement. [ApiAuthenticationConfigurationTests](tests/Functional/GymOneFitness.FunctionalTests/ApiAuthenticationConfigurationTests.cs) covers startup validation and bearer options. Mobile #5 and web #4 own generated clients and BFF cookies; staging TLS, deployed keys and client generation are out of scope.

### Run locally

To run without Compose, free the three ports and complete the build. Supply the connection settings below separately to each process. For identity, provide `Auth__WebClientSecret` or `Auth__WebClientSecretFile` even when seeding is off. The examples use Development on loopback and a fictional IANA time zone. Run each command in its own terminal. The API and worker reject missing or invalid zones on startup.

```sh
ASPNETCORE_ENVIRONMENT=Development Gym__TimeZone=Europe/London dotnet run --no-build --project src/Hosts/GymOneFitness.Api -- --urls http://127.0.0.1:5100
ASPNETCORE_ENVIRONMENT=Development dotnet run --no-build --project src/Hosts/GymOneFitness.IdentityServer -- --urls http://127.0.0.1:5101
ASPNETCORE_ENVIRONMENT=Development Gym__TimeZone=Europe/London dotnet run --no-build --project src/Hosts/GymOneFitness.Worker -- --urls http://127.0.0.1:5102
```

Keep the probes on a private network. Check each port using the following example for the API.

```sh
curl -i http://127.0.0.1:5100/health/live
curl -i http://127.0.0.1:5100/health/ready
```

| Probe | Expected result |
| --- | --- |
| `/health/live` | HTTP 200 and `Healthy` while the process can serve requests. No database access. |
| `/health/ready` | HTTP 200 and `Healthy` after a PostgreSQL `SELECT 1` succeeds. HTTP 503 and `Unhealthy` when the store is unconfigured or unavailable. The check has a three-second timeout. |

Supply a PostgreSQL connection string to each process through its own runtime secret source. Use `ConnectionStrings__Business` for the API, `ConnectionStrings__Identity` for identity and `ConnectionStrings__Worker` for the worker. Use separate credentials and keep identity data separate from business data. The identity store uses the agreed `gym_one_identity` layout and its readiness probe checks database connectivity. Never commit credentials or put them in command arguments.

### Troubleshooting

| Symptom | Safe next step |
| --- | --- |
| Host exits before it serves requests | Check the environment, required settings and connection string shape. Identity requires the confidential client secret; outside Development it also needs a protected signing certificate. Restart after correcting configuration. |
| Liveness is 200 and readiness is 503 | Check the correct host's database setting, network and runtime role. Missing connection settings leave the probe unhealthy. With the same configuration a restored connection can recover without restarting the process. |
| Readiness passes but a table is missing | Check the correct database and its [migration history](docs/database/migrations.md#foundation-migrations). Preserve the volume. Recreating containers will not apply migrations. |
| Login succeeds but the account read is refused | Distinguish `401` from `403` above. Check configuration and the two separate fixtures in isolation. The identity seed alone cannot populate `users.users`. Never paste tokens, connection strings or client secrets into a report. |

[API #9](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/9) adds the shared failure, logging and audit foundation. `GymOneFitness.Presentation` maps expected exceptions and unknown routes to RFC 9457 Problem Details with a stable `code` and `traceId`; unexpected failures return a safe message without exception details or stack traces. The API, identity and worker hosts write single-line JSON logs with trace scopes to stdout and omit exception messages and sensitive values. `IAuditTrail` keeps append-only, hash-chained security events with restricted reads for an authorised administrator holding `audit.read`; its current store remains in-memory pending a later audit persistence migration. No hosted logging provider is required.

## Planned implementation

- Build the API in C# with ASP.NET Core and enforce permissions and booking rules on the server. Duende IdentityServer and ASP.NET Core Identity provide the local Foundation authority; staging configuration follows in API #11.
- Enforce access by role and by record. For example, a trainer can only review progress for customers they are authorised to support.
- Confirm bookings against capacity and prevent duplicate bookings when requests are retried.
- Accept workouts recorded offline without counting the same session twice.

## API engineering guide

| Start here | What it covers |
| --- | --- |
| [Solution architecture](docs/architecture.md) | Project boundaries, domain modelling, vertical slices and direct handlers |
| [Database guide](docs/database/README.md) | Schema catalogue, relationships, indexing, access, migration and recovery |
| [Persistence and background work](docs/persistence.md) | Module schemas, atomic bookings, provider events, jobs and caching |
| [HTTP conventions](docs/http.md) | Versioning, request handling, error contracts and mobile retries |
| [Development and delivery](docs/development.md) | C# conventions, automated checks, test scenarios and releases |

The [decision register](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/tree/main/architecture-decisions) records the rationale. The account contract is published. Booking examples remain illustrative.

[Requirements](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/requirements.md) · [Technology plan](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/technology-planning.md) · [Shared API contracts](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/tree/main/contracts)

## Rights and permissions

All rights reserved. See [LICENSE](LICENSE). Commercial use and general
reuse require a separate written agreement with the relevant rights
holder. Third-party components retain their own terms. Public visibility
also remains subject to GitHub's platform terms.
