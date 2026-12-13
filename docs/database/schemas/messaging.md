# Trainer messaging

Schema `messaging` · REQ-059 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `conversations` | `assignment_id uuid`, `closed_at instant?` | Check the current assignment before sending. |
| `messages` | `conversation_id uuid`, `sender_id uuid`, `body text`, `sent_at instant` | Only authorised participants. Keep content out of logs. |

## Relationships

```mermaid
erDiagram
    workforce__trainer_assignments ||--o{ conversations : assignment_id
    conversations ||--o{ messages : conversation_id
    users__users ||--o{ messages : sender_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `conversations.assignment_id` | [`workforce.trainer_assignments`](workforce.md) | Module reference |
| `messages.conversation_id` | [`conversations`](messaging.md) | Foreign key |
| `messages.sender_id` | [`users.users`](users.md) | Module reference |
