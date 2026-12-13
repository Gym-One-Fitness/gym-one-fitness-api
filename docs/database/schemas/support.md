# Support and feedback

Schema `support` · REQ-062 · REQ-063 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `tickets` | `requester_id uuid`, `status text`, `subject text` | Restrict access to requester and authorised staff. |
| `replies` | `ticket_id uuid`, `author_id uuid`, `body text` | Order by creation time and ID. |
| `survey_responses` | `survey_version text`, `submitted_at instant`, `answer text` | Determine anonymity and retention before collection. |

## Relationships

```mermaid
erDiagram
    users__users ||--o{ tickets : requester_id
    tickets ||--o{ replies : ticket_id
    users__users ||--o{ replies : author_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `tickets.requester_id` | [`users.users`](users.md) | Module reference |
| `replies.ticket_id` | [`tickets`](support.md) | Foreign key |
| `replies.author_id` | [`users.users`](users.md) | Module reference |
