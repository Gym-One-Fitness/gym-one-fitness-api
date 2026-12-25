# Persistence and background work

See the [database guide](database/README.md) for the proposed schemas, constraints and recovery exercises.

## Data ownership

Use PostgreSQL with Entity Framework Core and Npgsql. Each persistent business module owns a schema, DbContext, migrations and migration history table within the shared business database. Review migrations together before deployment. The [Foundation inventory](database/migrations.md#foundation-migrations) shows the separate identity store and the first business context. The booking, outbox and caching sections below describe future work.

- Generate UUIDv7 identifiers for new application records. Keep provider and legacy identifiers in explicit mappings.
- Give monetary values an explicit decimal precision, scale and currency. Preserve historical prices and adjustments.
- Store instants in UTC. Resolve calendar rules using the gym’s configured IANA time zone. Test daylight-saving transitions with TimeProvider.
- Use optimistic concurrency for competing edits. Enforce uniqueness and capacity at write time with constraints and conditional updates. A prior availability read cannot reserve a place.
- Project reads directly into response models. Use dedicated repositories where aggregate persistence warrants them. Avoid generic CRUD wrappers. Consider SQL or Dapper for measured reporting bottlenecks.

## Booking proof of concept

Before rolling out the persistence pattern, prove this flow against real PostgreSQL with two concurrent customers and one remaining place.

1. Authenticate, authorise and claim the [request key](http.md#retries) within the operation. Check current eligibility and booking rules.
2. Have the coordinator open one database transaction. Enlist the participating module contexts on the same connection and transaction. Each module writes through its own interface.
3. Reserve capacity conditionally, debit the eligible credit once and save the confirmed booking, replayable outcome and outbox event. Roll back all writes on any failure.
4. Commit before acknowledging success. Deliver notifications afterwards. A timeout after commit followed by a retry must return the existing booking.

Verify one winner, one capacity conflict, one credit debit and one confirmation event. Inject a failure after the debit and verify that capacity and credit are restored together. Repeat with two bookings competing for the same remaining credit. If shared transactions prove impractical, revisit the module boundaries before implementing further workflows.

## Provider calls and jobs

Keep remote calls outside database transactions. For paid bookings, persist a pending reservation, correlate the provider request and reconcile the outcome before confirmation. Define expiry and recovery for late success so a charge cannot disappear after a reservation expires.

Verify GoCardless notifications and persist each provider event ID once before acknowledgement. Reconcile delayed or conflicting events with provider records. Keep one collection schedule per obligation during the [migration](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/docs/migration.md). Importing history must never trigger a charge.

Use a .NET Worker Service for outbox delivery, reminders, waiting lists, renewal jobs, reconciliation, exports and retention work. **Hangfire is preferred pending checks** on PostgreSQL storage compatibility, licensing and operating cost. Include worker capacity and availability in the hosting trial.

Workers can receive the same event more than once. Use stable event identifiers, idempotent consumers and provider idempotency keys where supported. Bound retries, surface exhausted jobs for investigation and reconcile uncertain external outcomes before replay. Test a crash after delivery but before acknowledgement.

## Caching

Start with in-memory caching for exercise and service catalogues, plan descriptions and opening hours. Use short lifetimes for leaderboards and displayed availability. Recheck actual capacity, eligibility and payment state against authoritative records. Exclude health reports from shared caches. Consider Redis when measured demand or coordination across instances warrants it.
