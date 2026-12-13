# Entry and visits

Schema `access_control` · REQ-011 · REQ-035 · MOB-005 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `membership_cards` | `customer_id uuid`, `expires_at instant`, `revoked_at instant?` | Recheck membership on arrival. Keep QR contents out of storage and logs. |
| `access_devices` | `device_ref text`, `status text` | Unique scanner reference. No device secrets. |
| `access_events` | `device_id uuid?`, `card_id uuid?`, `event_key text`, `occurred_at instant`, `outcome text` | Unique submission key. A rejection creates no visit. |
| `visits` | `customer_id uuid`, `entry_id uuid`, `arrived_at instant`, `departed_at instant?` | Unique accepted entry. Departure follows arrival. |
| `manual_check_ins` | `event_id uuid`, `actor_id uuid`, `reason_code text` | Unique event. Record the authorised staff member. |

## Relationships

```mermaid
erDiagram
    users__customer_profiles ||--o{ membership_cards : customer_id
    access_devices |o--o{ access_events : device_id
    membership_cards |o--o{ access_events : card_id
    users__customer_profiles ||--o{ visits : customer_id
    access_events ||--o| visits : entry_id
    access_events ||--o| manual_check_ins : event_id
    users__users ||--o{ manual_check_ins : actor_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `membership_cards.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `access_events.device_id` | [`access_devices`](access_control.md) | Foreign key |
| `access_events.card_id` | [`membership_cards`](access_control.md) | Foreign key |
| `visits.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `visits.entry_id` | [`access_events`](access_control.md) | Foreign key |
| `manual_check_ins.event_id` | [`access_events`](access_control.md) | Foreign key |
| `manual_check_ins.actor_id` | [`users.users`](users.md) | Module reference |

## Behaviour to verify

Reconcile an uncertain scan with reception before counting another visit. Show live occupancy only when departures are reliable. Define stale visit closure with staff before calculating occupancy.
