# Community

Schema `community` · REQ-055 · REQ-056 · REQ-057 · REQ-058 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `connections` | `requester_id uuid`, `recipient_id uuid`, `status text` | No self-connections. One relationship per unordered pair. |
| `posts` | `author_id uuid`, `audience text`, `body text` | Recheck visibility after changes to connections. |
| `events` | `session_id uuid`, `title text` | Use the booking module for capacity and registration. |
| `polls` | `question text`, `closes_at instant` | Close voting on expiry. |
| `votes` | `poll_id uuid`, `user_id uuid`, `choice text` | One vote per person per poll. |

## Relationships

```mermaid
erDiagram
    users__users ||--o{ connections : requester_id
    users__users ||--o{ connections : recipient_id
    users__users ||--o{ posts : author_id
    bookings__sessions ||--o{ events : session_id
    polls ||--o{ votes : poll_id
    users__users ||--o{ votes : user_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `connections.requester_id` | [`users.users`](users.md) | Module reference |
| `connections.recipient_id` | [`users.users`](users.md) | Module reference |
| `posts.author_id` | [`users.users`](users.md) | Module reference |
| `events.session_id` | [`bookings.sessions`](bookings.md) | Module reference |
| `votes.poll_id` | [`polls`](community.md) | Foreign key |
| `votes.user_id` | [`users.users`](users.md) | Module reference |
