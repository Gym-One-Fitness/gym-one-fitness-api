# Gym and resources

Schema `facilities` · REQ-041 · REQ-042 · REQ-074 · REQ-078 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `gym` | `name text`, `time_zone text` | Single configuration row. Confirm the IANA zone before generating sessions. |
| `opening_hours` | `gym_id uuid`, `weekday smallint`, `opens time`, `closes time` | Use local wall time and split overnight intervals. |
| `opening_exceptions` | `gym_id uuid`, `day date`, `closed boolean`, `opens time?`, `closes time?` | Exceptions override regular hours. |
| `resources` | `kind text`, `name text`, `trainer_id uuid?`, `active boolean` | One resource per exclusive unit. Unique trainer when present. |
| `rooms` | `resource_id uuid`, `capacity int` | Unique resource. Positive capacity. |
| `equipment` | `resource_id uuid`, `asset_tag text` | Unique resource and asset tag. |
| `maintenance_reports` | `resource_id uuid`, `reporter_id uuid`, `status text`, `description text` | Withdraw affected resources from new allocations and review existing bookings. |

## Relationships

```mermaid
erDiagram
    gym ||--o{ opening_hours : gym_id
    gym ||--o{ opening_exceptions : gym_id
    workforce__trainer_profiles |o--o{ resources : trainer_id
    resources ||--o| rooms : resource_id
    resources ||--o| equipment : resource_id
    resources ||--o{ maintenance_reports : resource_id
    users__users ||--o{ maintenance_reports : reporter_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `opening_hours.gym_id` | [`gym`](facilities.md) | Foreign key |
| `opening_exceptions.gym_id` | [`gym`](facilities.md) | Foreign key |
| `resources.trainer_id` | [`workforce.trainer_profiles`](workforce.md) | Module reference |
| `rooms.resource_id` | [`resources`](facilities.md) | Foreign key |
| `equipment.resource_id` | [`resources`](facilities.md) | Foreign key |
| `maintenance_reports.resource_id` | [`resources`](facilities.md) | Foreign key |
| `maintenance_reports.reporter_id` | [`users.users`](users.md) | Module reference |
