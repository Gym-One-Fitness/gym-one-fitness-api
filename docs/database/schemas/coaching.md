# Coaching

Schema `coaching` · REQ-012 · REQ-025 · REQ-027 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `programme_assignments` | `assignment_id uuid`, `plan_version_id uuid`, `active_period daterange` | Check assignment and publishing rights independently. |
| `assessments` | `assignment_id uuid`, `assessed_at instant`, `notes text` | Recheck sharing before reads. Exclude clinical reports. |

## Relationships

```mermaid
erDiagram
    workforce__trainer_assignments ||--o{ programme_assignments : assignment_id
    workouts__workout_plan_versions ||--o{ programme_assignments : plan_version_id
    workforce__trainer_assignments ||--o{ assessments : assignment_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `programme_assignments.assignment_id` | [`workforce.trainer_assignments`](workforce.md) | Module reference |
| `programme_assignments.plan_version_id` | [`workouts.workout_plan_versions`](workouts.md) | Module reference |
| `assessments.assignment_id` | [`workforce.trainer_assignments`](workforce.md) | Module reference |
