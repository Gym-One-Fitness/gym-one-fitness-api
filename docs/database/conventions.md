# Schema conventions

[Database guide](README.md) · [Relationships](relationships.md)

## Reading the catalogue

Use lowercase snake_case names and plural tables except for the single gym configuration. Every application-owned business table has an application-generated UUIDv7 primary key `id uuid` and `created_at timestamptz`. Mutable rows additionally have `updated_at timestamptz` and `version bigint`, initially 1 and incremented on every successful update. Append-only entries use compensating records. Framework-managed identity tables follow their provider mappings.

The catalogue omits these common columns. All listed fields are required unless suffixed with `?`. The following aliases describe PostgreSQL storage.

| Alias | Storage and meaning |
| --- | --- |
| `instant` | `timestamptz` representing a UTC instant. Store the IANA zone separately for local schedules. |
| `money` | `numeric(19,4)` with explicit currency on the row or inherited from the parent. Apply agreed rounding at invoice and provider boundaries. |
| `currency` | `char(3)` validated against supported ISO 4217 codes. |
| `date`, `time` | Local calendar date or local time of day. Resolve missing and ambiguous daylight-saving times before publishing. |
| `daterange`, `tstzrange` | Non-empty intervals with inclusive start and exclusive end. Allow adjacent appointments. Require finite bounds for reservations. |
| `jsonb` | Small versioned integration payloads. Use typed columns for balances, eligibility and relationships. |

Use explicit allowed values for statuses and check transitions in domain code. Use named primary keys, unique constraints, foreign keys and checks. Verify expected versions in update predicates and reject stale writes. For immutable terms, insert a new revision and audit who authorised it.

## Retention and removal

Archive catalogue entries. End memberships and cancel bookings through their lifecycle. Keep financial changes traceable through adjustments. Process account deletion separately from cancellation. Remove or anonymise identifiers according to approved retention rules while preserving required history. Purge temporary imports, expired proofs and private files when due. Record completion across replicas, exports and restored systems. Confirm retention periods by purpose before production.
