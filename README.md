# Gym One Fitness · API

The shared API will serve the Gym One Fitness mobile and web apps. It will manage memberships, bookings, check-ins, workout records and progress.

## v0.1 foundation

[API #3](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/3) provides a runnable API, IdentityServer host and worker. All three expose only operational health probes. The Facilities module resolves the gym’s local date from an injected clock and a configured IANA time zone. It has no public HTTP route.

EF Core persistence, shared error handling and audit foundations are in place. Duende sign-in, account reads and durable jobs follow in separate tickets. The identity host does not issue tokens. The worker runs no business jobs. Use fictional data only.

### Start with Docker Compose

[API #4](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/4) runs the three hosts and PostgreSQL together. Install Docker with the Compose plugin, a POSIX shell and OpenSSL. On Windows use WSL. Run from the repository root with the Docker engine running. The images build the .NET projects, so this route needs no local SDK or database.

```sh
./deploy/local/init-secrets.sh
docker compose up --build --wait
docker compose ps
```

PostgreSQL initialises the [local databases and roles](deploy/local/init.sql) on an empty volume. The hosts wait until the database accepts TCP connections. Compose waits for each host’s readiness probe. Only the three HTTP ports are published, all on loopback. The database stays inside the Compose network. The stack has no live integrations.

| Service | Readiness URL | Local store and runtime role |
| --- | --- | --- |
| `api` | http://127.0.0.1:5100/health/ready | `gym_one_fitness` · `gym_api` |
| `identity` | http://127.0.0.1:5101/health/ready | `gym_one_identity` · `gym_identity` |
| `worker` | http://127.0.0.1:5102/health/ready | `gym_one_fitness` · `gym_worker` |

If a port is occupied, copy [.env.example](.env.example) to `.env` and change the port. The example time zone is fictional configuration. Keep all credentials out of both files.

The [setup script](deploy/local/init-secrets.sh) generates four random credentials in the ignored, owner-only `.local/secrets` directory. Compose mounts the bootstrap password only into PostgreSQL. Each host receives only its own password file. The files are readable by the containers’ non-root users, so keep the parent directory private. Rerunning setup preserves a complete set and rejects a partial set. Keep the files with the volume. If they are lost, restore them or reset the disposable environment.

### Stop, restart and reset

- Run `docker compose down` to remove containers and keep the named data volume. Run `docker compose up --wait` to start again with retained data.
- Run `docker compose down --volumes` **only to discard all local database data**. To generate new credentials after discarding the volume, remove the four generated files in `.local/secrets` and repeat the start commands. Initialisation runs only with a fresh volume.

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

### Users persistence foundation

[API #5](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/5) adds the [Users module](src/Modules/GymOneFitness.Users) owning the `users` schema in the business database. The reviewed migration ID is `20261224153415_InitialCreate`; it creates `users.users` with `id`, `issuer`, `subject`, `status`, `created_at`, `updated_at` and `version`, a unique `(issuer, subject)` mapping and its own `users.__ef_migrations_history` table. The API and worker hosts compose the module. Hosts never migrate or seed automatically on startup.

`IUsersSeeder.SeedFictionalUserAsync(issuer)` requires the configured `Auth__Issuer` value. It inserts the fictional account `01a27100-0000-7000-8000-000000000001` mapped to that issuer and subject `fictional-foundation-user`; it rejects missing, relative, non-HTTP(S), whitespace, control-character, user-info, query or fragment values. The old placeholder issuer is not a default. Repeating the call with the same `(issuer, subject)` preserves the existing record without duplicates; changing the configured issuer for the same account fails the primary-key constraint instead of creating or overwriting another mapping. Sign-in credentials, MFA and sessions remain in the separate `gym_one_identity` database.

[UsersPersistenceTests](tests/Integration/GymOneFitness.IntegrationTests/UsersPersistenceTests.cs) uses Testcontainers PostgreSQL 18.6 to verify clean installation, repeated migration and seed execution, the unique mapping and failed-write rollback. These integration tests require Docker.

### Run locally

To run without Compose, stop any Compose stack using the same ports. After building, run each command in its own terminal. The sample time zone is a development fixture. Set `Gym__TimeZone` to the gym’s confirmed IANA identifier before deployment. The API and worker reject missing or invalid zones on startup.

```sh
Gym__TimeZone=Europe/London dotnet run --no-build --project src/Hosts/GymOneFitness.Api -- --urls http://127.0.0.1:5100
dotnet run --no-build --project src/Hosts/GymOneFitness.IdentityServer -- --urls http://127.0.0.1:5101
Gym__TimeZone=Europe/London dotnet run --no-build --project src/Hosts/GymOneFitness.Worker -- --urls http://127.0.0.1:5102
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

Supply a PostgreSQL connection string to each process through its own runtime secret source. Use `ConnectionStrings__Business` for the API, `ConnectionStrings__Identity` for identity and `ConnectionStrings__Worker` for the worker. Use separate credentials and keep identity data separate from business data. The identity probe verifies connectivity only; the identity store boundary is agreed as a separate `gym_one_identity` database, with identity schemas, sign-in integration and operational grants following in API #7 and #14. Never commit credentials or put them in command arguments.

Leave a setting unset to start without the dependency. A malformed connection string or one missing the host or database fails startup. Restart after changing configuration. An already configured store can recover without a process restart. Readiness currently verifies database connectivity only.

[API #9](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/9) adds the shared failure, logging and audit foundation. `GymOneFitness.Presentation` maps expected exceptions and unknown routes to RFC 9457 Problem Details with a stable `code` and `traceId`; unexpected failures return a safe message without exception details or stack traces. The API, identity and worker hosts write single-line JSON logs with trace scopes to stdout and omit exception messages and sensitive values. `IAuditTrail` keeps append-only, hash-chained security events with restricted reads for an authorised administrator holding `audit.read`; its current store remains in-memory pending a later audit persistence migration. No hosted logging provider is required.

## Planned implementation

- Build the API in C# with ASP.NET Core. Use Duende IdentityServer for sign-in and token issuance.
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

The [decision register](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/tree/main/architecture-decisions) records the rationale. Endpoint examples are illustrative until the shared contracts are published.

[Requirements](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/requirements.md) · [Technology plan](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/technology-planning.md) · [Shared API contracts](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/tree/main/contracts)

## Rights and permissions

All rights reserved. See [LICENSE](LICENSE). Commercial use and general
reuse require a separate written agreement with the relevant rights
holder. Third-party components retain their own terms. Public visibility
also remains subject to GitHub's platform terms.
