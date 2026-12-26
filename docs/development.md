# Development and delivery standards

Use the [clean build commands](../README.md#clean-build-and-checks) with the pinned SDK. The .NET foundation checks run locally. The [Compose smoke test](../README.md#stop-restart-and-reset) also runs in GitHub Actions. The broader test plan and delivery pipeline below describe work to add as features arrive.

## Foundation checks

- [Unit tests](../tests/Unit/GymOneFitness.UnitTests/GymDateTests.cs) exercise the Facilities query through its public contract with a fixed clock. Check winter and summer dates and invalid time zone settings.
- [Functional tests](../tests/Functional/GymOneFitness.FunctionalTests/HealthTests.cs) run each host with WebApplicationFactory. They check store isolation, safe probe responses during an outage and startup configuration validation.
- [Architecture tests](../tests/Architecture/GymOneFitness.ArchitectureTests/ModuleTests.cs) discover projects under `src/Modules/*/*.csproj`. Match the project name, assembly and root namespace, and keep every module type under that root namespace so the architecture rules cover it. Only the registration class and types under `Contracts` may be public. Domain types can depend on their own domain and System types. Cross-module references must use contracts. Keep modules acyclic and independent of hosts.

Run `dotnet test --no-build --filter FullyQualifiedName~DomainRuleDetectsAnHttpDependency` after a Debug build to reproduce the negative check. The [invalid fixture](../tests/Architecture/GymOneFitness.ArchitectureTests/ForbiddenDependency.cs) depends on ASP.NET Core’s `HttpContext`. The test passes only when the production domain rule reports that dependency as a violation.

For an outage exercise, configure each host with a disposable PostgreSQL store and run the [local probes](../README.md#run-locally) before starting the database, while it is running and after stopping it. Expect liveness to stay at 200 while readiness changes from 503 to 200 and back to 503. Keep live services out of this exercise.

### Account and identity checks

Run the full suite with Docker running. [Integration fixtures](../tests/Integration/GymOneFitness.IntegrationTests) own their PostgreSQL containers. Keep local application databases out of the test setup.

| Question | Evidence in the suite |
| --- | --- |
| Are migrations and seeds repeatable? | `UsersPersistenceTests` and `IdentityPersistenceTests` check the separate schemas, repeat execution and rollback after a failed write. Changing the issuer must leave the original business row intact. |
| Can the authority issue and revoke credentials? | `IdentityAuthorityTests` exercises discovery, both code flows, bad redirects and PKCE, refresh rotation, replay, host restart and session-specific logout. |
| Can an invalid caller learn anything about a business account? | `AccountReadAuthenticationTests` verifies 401 before a store query. `AccountReadDenialTests` checks that wrong roles, missing records and suspended mappings receive the same 403 refusal fields apart from the request trace ID. |
| Does the authorised response match the client contract? | `AccountReadSuccessTests` and `AccountContractConformanceTests` check the opaque ID, ignored selectors, headers, failure bodies and emitted document against the [fixture](../tests/Integration/GymOneFitness.IntegrationTests/Fixtures/README.md). |

The [API test host](../tests/Integration/GymOneFitness.IntegrationTests/AccountApiTestSupport.cs) uses controlled signing keys, issuer metadata and time. The authority suite exercises Duende separately. Record a real client callback and account read in Foundation Test before claiming end-to-end compatibility.

## C# and repository conventions

- Pin the SDK in `global.json`. Centralise package versions in `Directory.Packages.props` and common settings in `Directory.Build.props`. Enable nullable reference types and treat compiler warnings as errors.
- Enforce formatting with `.editorconfig`. Use file-scoped namespaces, constructor injection, asynchronous I/O and cancellation tokens. Inject TimeProvider for time-dependent rules.
- Bind strongly typed configuration and validate it at startup. Keep credentials in runtime secret stores. Use fictional fixtures and isolated test integrations.
- Keep endpoints thin and business behaviour in the [owning module](architecture.md). Use structured logging with correlation IDs. Separate operational telemetry from the audit trail for access, financial and administrative changes. Exclude tokens, QR values, health records and unnecessary personal details.
- Hosts register `AddRedactedStructuredLogging` and write single-line JSON logs to stdout. Each request runs under `RequestTraceMiddleware`, scoped by `TraceId`; background work uses `TraceContext.BeginBackgroundOperation`. Sensitive state keys and token, QR, health or message patterns are replaced with `[REDACTED]`. Exception logging records type and redacted stack trace only, never the exception message. Keep sensitive data out of message templates even when the redactor catches common shapes.
- `IAuditTrail` appends immutable, SHA-256 hash-chained records with actor, action, target, time, outcome, redacted reason and trace reference. There is no runtime edit or delete operation; callers receive snapshots. Reads require an authenticated `Administrator` principal with the `audit.read` permission; denials log without returning history, and `VerifyIntegrityAsync` logs a critical tamper alert when stored records fail verification. The current store is in-memory pending a later audit persistence migration.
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

Use Conventional Commits on one issue branch per ticket. Follow the [engineering handoff](../.github/ENGINEERING.md). [Quality](../.github/workflows/quality.yml) and [Compose](../.github/workflows/compose.yml) run on pull requests and pushes to `dev`. The [engineering workflow](../.github/workflows/engineering.yml) checks metadata separately. Check the [release policy and implementation gaps](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/docs/release-manifests.md#implementation-status) before any promotion. If the checker cannot represent the approved path, stop and record the mismatch. Production promotion to `main` needs explicit owner approval.

The complete delivery plan also calls for these checks:

1. Check formatting, restore, build and run relevant test suites. Scan for exposed secrets and vulnerable dependencies. Check OpenAPI compatibility.
2. Validate migrations against a clean database and a representative prior schema. Review destructive changes and test recovery. Keep older clients and the prior application release compatible during rollout.
3. Build Docker images and deploy automatically to Test from the protected `test` branch using the verified revision workflow in [the README](../README.md#test-environment-deployment). The `test` environment requires owner approval, and deployment checks readiness rather than full smoke tests; run smoke tests and exercise affected cross-client journeys separately. Run load tests before changes affecting capacity.
4. Promote tested artefacts through a controlled production release. Verify service health, background work and reconciliation. Stop or roll back on unexpected behaviour.

The full delivery pipeline, branch rules, environments and operational dashboards still need to be configured. Hosting, secrets infrastructure, recovery targets and the mobile automation tool remain open.
