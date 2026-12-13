# Development and delivery standards

These are agreed standards for implementation. The repository currently contains planning documents only.

## C# and repository conventions

- Pin the SDK in `global.json`. Centralise package versions in `Directory.Packages.props` and common settings in `Directory.Build.props`. Enable nullable reference types and treat compiler warnings as errors.
- Enforce formatting with `.editorconfig`. Use file-scoped namespaces, constructor injection, asynchronous I/O and cancellation tokens. Inject TimeProvider for time-dependent rules.
- Bind strongly typed configuration and validate it at startup. Keep credentials in runtime secret stores. Use fictional fixtures and isolated test integrations.
- Keep endpoints thin and business behaviour in the [owning module](architecture.md). Use structured logging with correlation IDs. Separate operational telemetry from the audit trail for access, financial and administrative changes. Exclude tokens, QR values, health records and unnecessary personal details.
- Measure request latency, errors, outbox delays and failed jobs. Plan alerts, backup restoration exercises and controlled feature rollouts before live migration.

## Test plan

| Layer and tools | Required evidence |
| --- | --- |
| Unit · xUnit | Freeze dates, membership transitions, eligibility, prices and credit rules, including boundary times. |
| Integration · Testcontainers and PostgreSQL | Run migrations and the [booking proof](persistence.md#booking-proof-of-concept). Repeat and reorder provider events. Interrupt an import and resume without duplicate records. |
| Functional · WebApplicationFactory | Exercise HTTP authorisation and Problem Details. Deny a former trainer, another member’s report request and a check-in after suspension. Verify repeated workout uploads and booking retries. |
| Architecture · ArchUnitNET | Reject domain references to ASP.NET Core, EF Core and provider SDKs. Reject module cycles, references to hosts and cross-module use of internals. |
| Contract · OpenAPI compatibility checks | Compare the schema with the supported baseline, regenerate both clients and exercise older mobile versions against new data. |
| Resilience · Worker integration tests | Interrupt a job after delivery, repeat the event and verify recovery without a second business effect. |
| Performance · k6 | Exercise simultaneous arrival scans, sign-ins and class bookings. Agree peak load and response targets with the gym. |
| End to end · Playwright and mobile automation | Verify staff onboarding, member booking, roster visibility and offline workout recovery across the client repositories. |

## Changes and releases

Use Conventional Commits. As a solo developer, push verified work directly to `dev`. Feature branches and pull requests are optional for development. Promote approved changes to `test` for validation, then to `main` for production. Keep release checks on the promotion path. Plan GitHub Actions to run the following stages.

1. Check formatting, restore, build and run relevant test suites. Scan for exposed secrets and vulnerable dependencies. Check OpenAPI compatibility.
2. Validate migrations against a clean database and a representative prior schema. Review destructive changes and test recovery. Keep older clients and the prior application release compatible during rollout.
3. Build Docker images and deploy automatically to staging. Run smoke tests and exercise affected cross-client journeys. Run load tests before changes affecting capacity.
4. Promote tested artefacts through a controlled production release. Verify service health, background work and reconciliation. Stop or roll back on unexpected behaviour.

The pipeline, branch rules, environments and operational dashboards still need to be configured. Hosting, secrets infrastructure, recovery targets and the mobile automation tool remain open.
