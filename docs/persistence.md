# Persistence and background work

See the [database guide](database/README.md) for the proposed schemas, constraints and recovery exercises.

## Data ownership

Use PostgreSQL with Entity Framework Core and Npgsql. Each persistent business module owns a schema, DbContext, migrations and migration history table within the shared business database. Review migrations together before deployment. The [Foundation inventory](database/migrations.md#foundation-migrations) shows the separate identity store and the business contexts. The booking proof and caching sections below describe future work; the [Foundation outbox](#foundation-outbox) describes the implemented delivery proof.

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

## Foundation outbox

For APP-008, ADR-0012 and ADR-0014, pass the open business `NpgsqlTransaction` to `OutboxWriter.EnqueueAsync` and commit only after both writes succeed. Use small JSON objects containing only the fields required by the approved handler. Exclude credentials, clinical data and unnecessary personal details. No HTTP endpoint enqueues events. Hangfire evaluation remains with API #11.

The Worker claims due rows using `FOR UPDATE SKIP LOCKED` and a fresh lease token per batch. Each delivery locks its row again, checks the consumer marker and token, then validates the payload against the registered type. A newer token invalidates stale work. An active transaction holds the row lock through commit even if its lease expires. The local effect, marker and acknowledgement commit together. Cancelling before commit rolls them back; another worker can reclaim the event after expiry. A replay recognises the existing marker. This guarantee covers local PostgreSQL writes only.

Attempts count committed outcomes. A failed handler rolls back to a savepoint. Timeouts and transient Npgsql exceptions retry after `initial backoff × 2^(attempt − 1)` plus up to one second of jitter until the configured limit. Unknown types, invalid payloads and other handler failures exhaust immediately. A lost database transaction leaves the lease for recovery. A store outage cannot consume an attempt without a commit.

### Investigation and recovery

For SEC-012 and SEC-014, correlate structured logs by trace ID and event ID. Logs include the registered type (or `unregistered`), attempt, outcome and safe classification. Meter `GymOneFitness.Outbox` counts `outbox.delivered` and `outbox.exhausted`. The Worker emits an error on first exhaustion. Logs and counters are process-local; a stop immediately after commit can interrupt reporting. PostgreSQL is authoritative. Use a restricted operations account to inspect without reading payloads:

```sql
SELECT id, attempts, exhausted_at, last_error, version
FROM infrastructure.outbox_events WHERE exhausted_at IS NOT NULL;
```

Keep exhausted events for investigation. Before an authorised replay, correct the cause and confirm that the handler and payload are approved. In one transaction lock the row by ID, verify its recorded version, exhaustion, absence of delivery and absence of any marker or effect. Stop and reconcile any discrepancy. Record the original evidence, then clear exhaustion and error, reset attempts, set availability and update time to now and increment the version. Preserve the original ID and all markers. No automated replay, external calls or retention job is provided.

For rollback stop producers and workers, preserve pending rows and markers and revert the application first. Leave the additive tables in place while work remains. Only on an empty disposable store can the provisioning owner revert `OutboxDbContext` to migration `0`; its down migration drops both tables. Restore a verified backup before resuming if data was lost. Reapply the [migration and grants](../README.md#durable-outbox-delivery) before restarting delivery.

## Caching

Start with in-memory caching for exercise and service catalogues, plan descriptions and opening hours. Use short lifetimes for leaderboards and displayed availability. Recheck actual capacity, eligibility and payment state against authoritative records. Exclude health reports from shared caches. Consider Redis when measured demand or coordination across instances warrants it.
