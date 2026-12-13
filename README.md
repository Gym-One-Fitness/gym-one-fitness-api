# Gym One Fitness · API

The shared API will serve the Gym One Fitness mobile and web apps. It will manage memberships, bookings, check-ins, workout records and progress.

## Planned implementation

- Build the API in C# with ASP.NET Core. Use Duende IdentityServer for sign-in and token issuance.
- Enforce access by role and by record. For example, a trainer can only review progress for customers they are authorised to support.
- Confirm bookings against capacity and prevent duplicate bookings when requests are retried.
- Accept workouts recorded offline without counting the same session twice.

**Planning status** — The design targets one Gym One Fitness gym. PostgreSQL, EF Core and Npgsql are agreed for business data. Hosting remains open. There is no runnable API, build pipeline or test suite yet.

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
