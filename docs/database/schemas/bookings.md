# Schedules and reservations

Schema `bookings` · REQ-010 · REQ-045 · REQ-046 · REQ-048 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `schedules` | `service_id uuid`, `recurrence text`, `zone text` | Expand recurrence into dated sessions in the configured zone. |
| `sessions` | `service_id uuid`, `schedule_id uuid?`, `period tstzrange`, `capacity int`, `reserved_count int`, `status text` | Positive capacity. Reserved count between zero and capacity includes pending holds. |
| `booking_series` | `customer_id uuid`, `recurrence text` | Show an outcome for every requested date. |
| `bookings` | `session_id uuid`, `customer_id uuid`, `series_id uuid?`, `status text`, `hold_until instant?` | One active booking per customer and session. Pending holds need an expiry. |
| `booking_participants` | `booking_id uuid`, `customer_id uuid` | Unique participant per booking. Count each place once if group bookings are enabled. |
| `resource_reservations` | `session_id uuid`, `resource_id uuid`, `period tstzrange`, `released_at instant?` | Exclude overlapping unreleased periods per exclusive resource. |
| `waiting_list_entries` | `session_id uuid`, `customer_id uuid`, `joined_at instant`, `offer_until instant?`, `status text` | One live entry per pair. Order by join time then ID. |
| `booking_cancellations` | `booking_id uuid`, `cancelled_at instant`, `reason_code text` | One final cancellation per booking. Apply refund policy once. |
| `booking_status_history` | `booking_id uuid`, `status text`, `changed_at instant` | Append every transition. |
| `attendance` | `booking_id uuid`, `customer_id uuid`, `outcome text` | Unique attendee per booking. Keep class attendance separate from gym entry. |

## Relationships

```mermaid
erDiagram
    services__services ||--o{ schedules : service_id
    services__services ||--o{ sessions : service_id
    schedules |o--o{ sessions : schedule_id
    users__customer_profiles ||--o{ booking_series : customer_id
    sessions ||--o{ bookings : session_id
    users__customer_profiles ||--o{ bookings : customer_id
    booking_series |o--o{ bookings : series_id
    bookings ||--o{ booking_participants : booking_id
    users__customer_profiles ||--o{ booking_participants : customer_id
    sessions ||--o{ resource_reservations : session_id
    facilities__resources ||--o{ resource_reservations : resource_id
    sessions ||--o{ waiting_list_entries : session_id
    users__customer_profiles ||--o{ waiting_list_entries : customer_id
    bookings ||--o| booking_cancellations : booking_id
    bookings ||--o{ booking_status_history : booking_id
    bookings ||--o{ attendance : booking_id
    users__customer_profiles ||--o{ attendance : customer_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `schedules.service_id` | [`services.services`](services.md) | Module reference |
| `sessions.service_id` | [`services.services`](services.md) | Module reference |
| `sessions.schedule_id` | [`schedules`](bookings.md) | Foreign key |
| `booking_series.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `bookings.session_id` | [`sessions`](bookings.md) | Foreign key |
| `bookings.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `bookings.series_id` | [`booking_series`](bookings.md) | Foreign key |
| `booking_participants.booking_id` | [`bookings`](bookings.md) | Foreign key |
| `booking_participants.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `resource_reservations.session_id` | [`sessions`](bookings.md) | Foreign key |
| `resource_reservations.resource_id` | [`facilities.resources`](facilities.md) | Module reference |
| `waiting_list_entries.session_id` | [`sessions`](bookings.md) | Foreign key |
| `waiting_list_entries.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `booking_cancellations.booking_id` | [`bookings`](bookings.md) | Foreign key |
| `booking_status_history.booking_id` | [`bookings`](bookings.md) | Foreign key |
| `attendance.booking_id` | [`bookings`](bookings.md) | Foreign key |
| `attendance.customer_id` | [`users.customer_profiles`](users.md) | Module reference |

## Behaviour to verify

Reserve the trainer or room once for the session. Multiple attendees consume seats within that session. Include preparation and turnaround in the resource period. For a move, lock both sessions in stable ID order and commit release and acquisition together. Preserve the original booking on failure.

Check capacity, eligibility and credits again when accepting a waiting-list offer. Expire a hold once under lock. Reconcile late payments against the released hold before granting a place or issuing a refund.
