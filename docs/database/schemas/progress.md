# Progress and sharing

Schema `progress` · REQ-020 · REQ-021 · REQ-022 · REQ-034 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `measurements` | `customer_id uuid`, `metric text`, `value numeric`, `unit text`, `measured_at instant` | Record original units. |
| `photos` | `customer_id uuid`, `object_key text`, `taken_at instant` | Private files with audited access. |
| `goals` | `customer_id uuid`, `metric text`, `target numeric`, `unit text`, `due_on date?` | Validate measurable targets. |
| `sharing_choices` | `customer_id uuid`, `trainer_id uuid`, `scope text`, `granted_at instant`, `revoked_at instant?` | Allow supported scopes only. Exclude clinical reports. |

## Relationships

```mermaid
erDiagram
    users__customer_profiles ||--o{ measurements : customer_id
    users__customer_profiles ||--o{ photos : customer_id
    users__customer_profiles ||--o{ goals : customer_id
    users__customer_profiles ||--o{ sharing_choices : customer_id
    workforce__trainer_profiles ||--o{ sharing_choices : trainer_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `measurements.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `photos.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `goals.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `sharing_choices.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `sharing_choices.trainer_id` | [`workforce.trainer_profiles`](workforce.md) | Module reference |
