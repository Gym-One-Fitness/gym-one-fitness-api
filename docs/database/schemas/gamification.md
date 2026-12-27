# Challenges and achievements

Schema `gamification` · REQ-005 · REQ-006 · REQ-052 · REQ-053 · REQ-054 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `challenges` | `title text`, `period daterange`, `metric text` | Publish scoring rules before enrolment. |
| `participants` | `challenge_id uuid`, `customer_id uuid`, `score numeric`, `visible boolean` | Unique pair. Rank consenting participants only. |
| `achievements` | `customer_id uuid`, `code text`, `source_key text`, `earned_at instant` | Deduplicate awards by source. Derive streaks from eligible events. |
| `reward_entries` | `customer_id uuid`, `delta int`, `operation_key text` | Unique operation. Guard against overspending on redemption. |

## Relationships

```mermaid
erDiagram
    challenges ||--o{ participants : challenge_id
    users__customer_profiles ||--o{ participants : customer_id
    users__customer_profiles ||--o{ achievements : customer_id
    users__customer_profiles ||--o{ reward_entries : customer_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `participants.challenge_id` | [`challenges`](gamification.md) | Foreign key |
| `participants.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `achievements.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `reward_entries.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
