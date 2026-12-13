# Shop and vouchers

Schema `commerce` · REQ-067 · REQ-068 · REQ-069 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `products` | `sku text`, `title text`, `price money`, `currency currency` | Unique SKU. |
| `orders` | `customer_id uuid`, `invoice_id uuid?`, `status text` | Invoice and customer must match. |
| `order_items` | `order_id uuid`, `product_id uuid`, `quantity int`, `price money`, `currency currency` | Positive units. Snapshot agreed prices. |
| `discount_codes` | `code text`, `valid_period daterange` | Unique code. Enforce eligibility before applying. |
| `vouchers` | `code_hash text`, `currency currency`, `expires_at instant?` | Unique hash. Hide redeemable values. |
| `voucher_entries` | `voucher_id uuid`, `delta money`, `operation_key text` | Append once per operation. Guard available funds atomically. |

## Relationships

```mermaid
erDiagram
    users__customer_profiles ||--o{ orders : customer_id
    payments__invoices |o--o{ orders : invoice_id
    orders ||--o{ order_items : order_id
    products ||--o{ order_items : product_id
    vouchers ||--o{ voucher_entries : voucher_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `orders.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `orders.invoice_id` | [`payments.invoices`](payments.md) | Module reference |
| `order_items.order_id` | [`orders`](commerce.md) | Foreign key |
| `order_items.product_id` | [`products`](commerce.md) | Foreign key |
| `voucher_entries.voucher_id` | [`vouchers`](commerce.md) | Foreign key |
