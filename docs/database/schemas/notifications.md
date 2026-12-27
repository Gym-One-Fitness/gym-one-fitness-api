# Notifications and announcements

Schema `notifications` · REQ-015 · REQ-060 · REQ-061 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `announcements` | `audience text`, `body text`, `published_at instant?` | Restrict publication to authorised staff. |
| `notifications` | `user_id uuid`, `event_key text`, `template text`, `read_at instant?` | Unique recipient and event. Exclude sensitive content. |
| `deliveries` | `notification_id uuid`, `channel text`, `status text`, `attempts int` | One logical delivery per channel. Retry with the same key. |

## Relationships

```mermaid
erDiagram
    users__users ||--o{ notifications : user_id
    notifications ||--o{ deliveries : notification_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `notifications.user_id` | [`users.users`](users.md) | Module reference |
| `deliveries.notification_id` | [`notifications`](notifications.md) | Foreign key |
