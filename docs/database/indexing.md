# Indexes and concurrent writes

[Database guide](README.md) · [Booking transactions](../persistence.md#booking-proof-of-concept)

## Initial candidates

| Query or invariant | Index or constraint |
| --- | --- |
| Resolve sign-in | Unique `users.users (issuer, subject)` and unique non-null linked profile user |
| Current memberships | `memberships.memberships (customer_id, status, start_date)` |
| Timetable | `bookings.sessions (service_id, lower(period))` for published sessions |
| Customer booking history | `bookings.bookings (customer_id, created_at, id)` |
| Reconcile a provider event | Unique `payments.provider_events (provider, provider_account, external_id)` |
| Billing history | `payments.invoices (customer_id, issued_at, id)` and `payments.payments (invoice_id)` |
| Arrival and workout histories | Customer then arrival or start time and ID on visits and workout sessions |
| Inbox | `notifications.notifications (user_id, created_at)` for unread rows |
| Claim pending work | `infrastructure.outbox_events (available_at, id)` for undelivered rows |

## Illustrative migration fragments

Agree the final active statuses before generating migrations. Confirm the host permits `btree_gist` and arrange installation through the migration role.

```sql
CREATE UNIQUE INDEX ux_active_booking
ON bookings.bookings (session_id, customer_id)
WHERE status IN ('held', 'confirmed');

ALTER TABLE bookings.resource_reservations
ADD CONSTRAINT no_overlapping_live_reservations
EXCLUDE USING gist (resource_id WITH =, period WITH &&)
WHERE (released_at IS NULL);
```

Use one resource row per exclusive physical unit. Apply the overlap constraint to resource reservations, never to individual attendees of a shared class. Enforce finite, non-empty half-open periods. Transition expired holds explicitly before reclaiming capacity. Use the same exclusion principle for effective membership periods.

## Verification

Under a transaction, increment the reserved count only when the session is open and the requested seats fit. Check affected row counts. Apply the same pattern to credit redemption. Roll back the entire operation on failure. Test two sessions overlapping by one minute, adjacent sessions, a released resource, and a trainer shared across service types.

Measure realistic reads and writes on fictional fixtures. Inspect query plans with `EXPLAIN (ANALYZE, BUFFERS)` in an isolated test database. Review redundant indexes and write cost before adding more. Defer partitioning and replicas until measurements justify them.
