# Workout plans and offline logs

Schema `workouts` · REQ-003 · REQ-004 · REQ-013 · REQ-026 · OFF-002 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `exercise_categories` | `name text` | Unique category name. |
| `exercises` | `category_id uuid`, `name text`, `instructions text`, `archived_at instant?` | Preserve references when archived. |
| `muscle_groups` | `name text` | Unique name. |
| `exercise_muscle_groups` | `exercise_id uuid`, `group_id uuid` | Unique pair. |
| `workout_plans` | `owner_id uuid`, `title text`, `is_template boolean` | Check publication and assignment separately. |
| `workout_plan_versions` | `plan_id uuid`, `revision int`, `published_at instant?` | Unique revision per plan. Freeze published versions. |
| `workout_plan_days` | `plan_version_id uuid`, `position int` | Unique ordered day within a version. |
| `planned_exercises` | `day_id uuid`, `exercise_id uuid`, `position int`, `sets int`, `target_reps int?`, `rest_seconds int?` | Positive counts and non-negative rest. |
| `workout_sessions` | `customer_id uuid`, `day_id uuid?`, `client_entry_id uuid`, `started_at instant`, `ended_at instant?` | Unique customer and client entry. Allow unplanned workouts. |
| `workout_exercises` | `session_id uuid`, `exercise_id uuid`, `position int`, `name_snapshot text` | Unique position. Preserve historical labels. |
| `workout_sets` | `workout_exercise_id uuid`, `client_entry_id uuid`, `reps int?`, `weight_kg numeric(9,3)?`, `duration_seconds int?` | Unique entry per logged exercise. Validate metrics by exercise. |
| `personal_records` | `customer_id uuid`, `set_id uuid`, `metric text` | Recompute after corrections. Confirm ownership. |

## Relationships

```mermaid
erDiagram
    exercise_categories ||--o{ exercises : category_id
    exercises ||--o{ exercise_muscle_groups : exercise_id
    muscle_groups ||--o{ exercise_muscle_groups : group_id
    users__users ||--o{ workout_plans : owner_id
    workout_plans ||--o{ workout_plan_versions : plan_id
    workout_plan_versions ||--o{ workout_plan_days : plan_version_id
    workout_plan_days ||--o{ planned_exercises : day_id
    exercises ||--o{ planned_exercises : exercise_id
    users__customer_profiles ||--o{ workout_sessions : customer_id
    workout_plan_days |o--o{ workout_sessions : day_id
    workout_sessions ||--o{ workout_exercises : session_id
    exercises ||--o{ workout_exercises : exercise_id
    workout_exercises ||--o{ workout_sets : workout_exercise_id
    users__customer_profiles ||--o{ personal_records : customer_id
    workout_sets ||--o{ personal_records : set_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `exercises.category_id` | [`exercise_categories`](workouts.md) | Foreign key |
| `exercise_muscle_groups.exercise_id` | [`exercises`](workouts.md) | Foreign key |
| `exercise_muscle_groups.group_id` | [`muscle_groups`](workouts.md) | Foreign key |
| `workout_plans.owner_id` | [`users.users`](users.md) | Module reference |
| `workout_plan_versions.plan_id` | [`workout_plans`](workouts.md) | Foreign key |
| `workout_plan_days.plan_version_id` | [`workout_plan_versions`](workouts.md) | Foreign key |
| `planned_exercises.day_id` | [`workout_plan_days`](workouts.md) | Foreign key |
| `planned_exercises.exercise_id` | [`exercises`](workouts.md) | Foreign key |
| `workout_sessions.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `workout_sessions.day_id` | [`workout_plan_days`](workouts.md) | Foreign key |
| `workout_exercises.session_id` | [`workout_sessions`](workouts.md) | Foreign key |
| `workout_exercises.exercise_id` | [`exercises`](workouts.md) | Foreign key |
| `workout_sets.workout_exercise_id` | [`workout_exercises`](workouts.md) | Foreign key |
| `personal_records.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `personal_records.set_id` | [`workout_sets`](workouts.md) | Foreign key |

## Behaviour to verify

Use stable client-generated IDs across restarts for all nested edits. Check current user and permissions on reconnect. Replay identical uploads once. A changed payload against an old version returns a conflict for resolution. Keep plan targets pinned to the original published version.
