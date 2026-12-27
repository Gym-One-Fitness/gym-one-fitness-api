# Service catalogue

Schema `services` · REQ-018 · REQ-043 · REQ-050 · REQ-051 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `service_categories` | `name text` | Unique category name. |
| `services` | `category_id uuid`, `name text`, `duration_minutes int`, `active boolean` | Positive duration. Disable new sales without erasing history. |
| `service_prices` | `service_id uuid`, `amount money`, `currency currency`, `valid_period daterange` | Non-negative price. No overlapping default prices per service and currency. |
| `service_packages` | `name text`, `price money`, `currency currency`, `validity_days int` | Positive validity. Snapshot purchase terms before issuing credits. |
| `package_items` | `package_id uuid`, `service_id uuid`, `quantity int` | Positive units per service. |
| `resource_requirements` | `service_id uuid`, `resource_kind text`, `quantity int` | Positive count. Allocate matching units when scheduling. |
| `eligibility_rules` | `service_id uuid`, `rule_code text`, `effective_period daterange` | Allow only supported policy codes. |
| `preparation_instructions` | `service_id uuid`, `revision int`, `body text`, `approved_at instant?` | Show approved instructions only. |
| `reviews` | `booking_id uuid`, `rating smallint`, `visibility text` | One review per completed appointment from its owner. |

## Relationships

```mermaid
erDiagram
    service_categories ||--o{ services : category_id
    services ||--o{ service_prices : service_id
    service_packages ||--o{ package_items : package_id
    services ||--o{ package_items : service_id
    services ||--o{ resource_requirements : service_id
    services ||--o{ eligibility_rules : service_id
    services ||--o{ preparation_instructions : service_id
    bookings__bookings ||--o| reviews : booking_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `services.category_id` | [`service_categories`](services.md) | Foreign key |
| `service_prices.service_id` | [`services`](services.md) | Foreign key |
| `package_items.package_id` | [`service_packages`](services.md) | Foreign key |
| `package_items.service_id` | [`services`](services.md) | Foreign key |
| `resource_requirements.service_id` | [`services`](services.md) | Foreign key |
| `eligibility_rules.service_id` | [`services`](services.md) | Foreign key |
| `preparation_instructions.service_id` | [`services`](services.md) | Foreign key |
| `reviews.booking_id` | [`bookings.bookings`](bookings.md) | Module reference |
