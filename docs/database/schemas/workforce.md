# Staff and trainers

Schema `workforce` · REQ-012 · REQ-073 · AUTH-006 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `staff_profiles` | `user_id uuid`, `display_name text`, `status text` | Unique user. Employment details alone confer no permissions. |
| `trainer_profiles` | `user_id uuid`, `biography text`, `published boolean` | Unique user. Expose only approved profile fields. |
| `invitations` | `issuer_id uuid`, `recipient text`, `role text`, `token_hash text`, `expires_at instant`, `accepted_by uuid?`, `revoked_at instant?` | Unique token hash. Accept once for the verified recipient, after MFA. Reissue invalidates the prior invitation. |
| `qualifications` | `trainer_id uuid`, `title text`, `valid_until date?` | Check expiry before showing a current credential. |
| `specialisations` | `trainer_id uuid`, `name text` | Unique trainer and name. |
| `working_hours` | `trainer_id uuid`, `weekday smallint`, `starts_at time`, `ends_at time` | Local gym time. Split overnight shifts by day. |
| `availability_exceptions` | `trainer_id uuid`, `period tstzrange`, `available boolean` | Resolve exceptions before publishing a slot. |
| `trainer_assignments` | `trainer_id uuid`, `customer_id uuid`, `active_period tstzrange` | Prevent duplicate overlapping assignments for a pair. Recheck current sharing on every read. |

## Relationships

```mermaid
erDiagram
    users__users ||--o| staff_profiles : user_id
    users__users ||--o| trainer_profiles : user_id
    users__users ||--o{ invitations : issuer_id
    users__users |o--o{ invitations : accepted_by
    trainer_profiles ||--o{ qualifications : trainer_id
    trainer_profiles ||--o{ specialisations : trainer_id
    trainer_profiles ||--o{ working_hours : trainer_id
    trainer_profiles ||--o{ availability_exceptions : trainer_id
    trainer_profiles ||--o{ trainer_assignments : trainer_id
    users__customer_profiles ||--o{ trainer_assignments : customer_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `staff_profiles.user_id` | [`users.users`](users.md) | Module reference |
| `trainer_profiles.user_id` | [`users.users`](users.md) | Module reference |
| `invitations.issuer_id` | [`users.users`](users.md) | Module reference |
| `invitations.accepted_by` | [`users.users`](users.md) | Module reference |
| `qualifications.trainer_id` | [`trainer_profiles`](workforce.md) | Foreign key |
| `specialisations.trainer_id` | [`trainer_profiles`](workforce.md) | Foreign key |
| `working_hours.trainer_id` | [`trainer_profiles`](workforce.md) | Foreign key |
| `availability_exceptions.trainer_id` | [`trainer_profiles`](workforce.md) | Foreign key |
| `trainer_assignments.trainer_id` | [`trainer_profiles`](workforce.md) | Foreign key |
| `trainer_assignments.customer_id` | [`users.customer_profiles`](users.md) | Module reference |

## Behaviour to verify

An administrator with fresh authentication issues invitations. Activation must be retry-safe across the identity and business stores. Keep access pending until the grant is confirmed. On revocation deny access immediately and reconcile any incomplete changes.
