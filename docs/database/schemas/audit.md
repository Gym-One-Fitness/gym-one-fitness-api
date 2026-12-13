# Audit history

Schema `audit` · REQ-077 · SEC-005 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `events` | `actor_id uuid?`, `action text`, `record_type text`, `record_ref text`, `outcome text`, `occurred_at instant`, `correlation_id text` | Append only for runtime roles. Allow system actors. Record minimal references without payloads or sensitive values. |

## Relationships

```mermaid
erDiagram
    users__users |o--o{ events : actor_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `events.actor_id` | [`users.users`](users.md) | Module reference |
