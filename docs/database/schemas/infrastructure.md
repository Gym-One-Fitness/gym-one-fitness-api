# Reliable operations and configuration

Schema `infrastructure` · APP-008 · REQ-079 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `idempotency_keys` | `actor_id uuid`, `operation text`, `request_key text`, `request_hash text`, `outcome_ref text?`, `expires_at instant` | Unique actor, operation and key. Bind to the request hash. |
| `outbox_events` | `event_type text`, `aggregate_id uuid`, `payload jsonb`, `available_at instant`, `attempts int`, `locked_by text?`, `locked_until instant?`, `delivered_at instant?`, `exhausted_at instant?`, `last_error text?` | Commit with business writes. Pair the lease fields. A row can be leased, delivered or exhausted at most once at a time. Store only a sanitised error classification (64 characters maximum). |
| `processed_events` | `consumer text`, `event_id uuid`, `processed_at instant` | Unique consumer and event. Save with local outcome. |
| `feature_flags` | `name text`, `enabled boolean` | Unique key. Audit changes. Never override authorisation. |
| `content_pages` | `slug text`, `revision int`, `body text`, `published_at instant?` | Unique slug and revision. Provisional home for managed content pending CMS selection. |

Migration `20261225190942_DurableOutbox` implements only the two event tables and the partial pending index on `(available_at, id)`. The writer generates UUIDv7 event IDs. PostgreSQL 18 supplies the marker UUIDv7 and timestamps so the worker needs insert access only to the unique pair. The shared docs catalogue needs a follow-up for the lease, exhaustion and error fields.

## Relationships

```mermaid
erDiagram
    users__users ||--o{ idempotency_keys : actor_id
    outbox_events ||--o{ processed_events : event_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `idempotency_keys.actor_id` | [`users.users`](users.md) | Module reference |
| `processed_events.event_id` | `infrastructure.outbox_events.id` | Foreign key |
