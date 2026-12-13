# Nutrition and wellness

Schema `nutrition` · REQ-028 · REQ-032 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `meals` | `customer_id uuid`, `consumed_at instant`, `name text` | Private by default. |
| `meal_items` | `meal_id uuid`, `food text`, `kcal numeric`, `protein_g numeric`, `carbs_g numeric`, `fat_g numeric` | Non-negative quantities. |
| `journal_entries` | `customer_id uuid`, `day date`, `notes text` | Protect wellness notes separately from programme sharing. |

## Relationships

```mermaid
erDiagram
    users__customer_profiles ||--o{ meals : customer_id
    meals ||--o{ meal_items : meal_id
    users__customer_profiles ||--o{ journal_entries : customer_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `meals.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `meal_items.meal_id` | [`meals`](nutrition.md) | Foreign key |
| `journal_entries.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
