# Database architecture

[Database guide](README.md) · [Module design](../architecture.md)

## Proposed deployment

Use a PostgreSQL server per environment with two databases. Run PostgreSQL locally in Docker Compose and in integration tests with Testcontainers. Use the same major version and required extensions across environments. Evaluate Azure Database for PostgreSQL Flexible Server in UK South under the [hosting proposal](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/architecture-decisions/0009-cloud-hosting.md). Confirm supported versions, cost, capacity and recovery before selecting the host.

```mermaid
flowchart LR
    A[IdentityServer] --> I[(gym_one_identity)]
    B[Business API] --> D[(gym_one_fitness)]
    W[Worker] --> D
    M[Migration tool] --> D
    B --> F[Private object storage]
    W --> F
```

The worker only accesses files required by its assigned jobs. Separate databases isolate credentials and schema changes but share server capacity, failure and recovery. Use one configured gym. Add neither tenant routing nor replicated per-branch schemas. Store report files and photos in private object storage and keep opaque keys in the owning schema.

## Ownership and atomicity

Each business module owns one schema, DbContext, EF migrations and history table. The host composes each operation. A module writes only through its own persistence code. Use a common connection and transaction for the booking, credit and outbox changes, as described in the [persistence guide](../persistence.md). This requires a runtime database role with the necessary rights across participating schemas. Module boundaries inside that process also rely on code review and architecture tests.

Never hold a transaction open across a provider request. Persist intent, dispatch after commit and reconcile the result. Use the same approach for changes spanning identity and business databases. Track pending work and deny privileged access until confirmation. Keep reporting projections rebuildable.

## Decisions before the first migration

Confirm the identity provider mappings and subject format, gym time zone, package versions and extension availability. Agree membership overlap, cancellations, grace periods and freeze effects with the gym. Validate scanner integration, the source of health results and GoCardless account ownership separately. Avoid embedding unknown policies as irreversible database constraints.
