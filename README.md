# Gym One Fitness · API

The shared API will serve the Gym One Fitness mobile and web apps. It will manage memberships, bookings, check-ins, workout records and progress.

## v0.1 foundation

[API #3](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/3) provides a runnable API, IdentityServer host and worker. All three expose only operational health probes. The Facilities module resolves the gym’s local date from an injected clock and a configured IANA time zone. It has no public HTTP route.

Docker Compose, EF Core migrations, Duende sign-in, account reads and durable jobs follow in separate tickets. The identity host does not issue tokens. The worker runs no business jobs. Use fictional data only.

### Clean build and checks

Install the SDK pinned in [global.json](global.json) and run these commands from the repository root. Restore needs NuGet access. The tests run without a database.

```sh
dotnet restore
dotnet format --verify-no-changes --no-restore
dotnet build --no-restore
dotnet test --no-build
```

The [development guide](docs/development.md#foundation-checks) describes the xUnit and ArchUnitNET checks. [Directory.Build.props](Directory.Build.props) enables nullable checks and warnings as errors. [Directory.Packages.props](Directory.Packages.props) pins direct dependencies.

### Run locally

After building, run each command in its own terminal. The sample time zone is a development fixture. Set `Gym__TimeZone` to the gym’s confirmed IANA identifier before deployment. The API and worker reject missing or invalid zones on startup.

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

Supply a PostgreSQL connection string to each process through its own runtime secret source. Use `ConnectionStrings__Business` for the API, `ConnectionStrings__Identity` for identity and `ConnectionStrings__Worker` for the worker. Use separate credentials and keep identity data separate from business data. The identity probe is provisional pending agreement on identity storage. Never commit credentials or put them in command arguments.

Leave a setting unset to start without the dependency. A malformed connection string or one missing the host or database fails startup. Restart after changing configuration. An already configured store can recover without a process restart. Readiness currently verifies database connectivity only.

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
