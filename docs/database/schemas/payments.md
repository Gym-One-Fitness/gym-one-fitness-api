# Payments and reconciliation

Schema `payments` · REQ-064 · REQ-065 · REQ-066 · REQ-070 · DAT-007 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `customers` | `customer_id uuid`, `provider text`, `provider_account text`, `external_id text` | Unique provider, merchant account and external ID. Customer mapping is independent of membership. |
| `payment_mandates` | `payer_id uuid`, `external_id text`, `status text` | Unique provider mandate within its account. Store references only. |
| `subscriptions` | `membership_id uuid`, `mandate_id uuid`, `obligation_key text`, `external_id text?`, `amount money`, `currency currency`, `next_due date?`, `status text` | Only one active scheduler per obligation. Reconcile provider schedules before enabling collections. |
| `invoices` | `customer_id uuid`, `invoice_number text`, `issued_at instant`, `currency currency`, `total money`, `status text` | Unique number. Freeze issued line values. Verify total against lines. |
| `invoice_items` | `invoice_id uuid`, `description text`, `quantity int`, `unit_price money`, `booking_id uuid?`, `package_id uuid?` | Positive quantity. Use the invoice currency and preserve the agreed description. |
| `payments` | `invoice_id uuid`, `subscription_id uuid?`, `amount money`, `currency currency`, `status text`, `operation_key text` | Unique operation key. Positive amount and matching currency. Subscription optional for one-off payments. |
| `payment_attempts` | `payment_id uuid`, `provider text`, `provider_account text`, `external_id text?`, `attempt_no int`, `status text`, `attempted_at instant` | Unique payment and attempt number. Unique provider reference per account when assigned. |
| `refunds` | `payment_id uuid`, `amount money`, `operation_key text`, `external_id text?`, `status text` | Unique operation key. Reserve against captured funds under lock including pending refunds. |
| `adjustments` | `invoice_id uuid`, `amount money`, `reason text`, `actor_id uuid` | Non-zero signed amount. Append a correction instead of rewriting issued amounts. |
| `provider_events` | `provider text`, `provider_account text`, `external_id text`, `resource_ref text`, `event_type text`, `occurred_at instant`, `received_at instant`, `processed_at instant?` | Unique provider, account and event identifier. Verify before recording. Fetch authoritative status on uncertain ordering. |
| `reconciliation_runs` | `provider text`, `provider_account text`, `started_at instant`, `finished_at instant?`, `mismatch_count int`, `status text` | Record outstanding discrepancies and block unresolved handover. |
| `reconciliation_items` | `run_id uuid`, `resource_ref text`, `reason_code text`, `resolved_at instant?` | One issue per resource and reason in each run. |

## Relationships

```mermaid
erDiagram
    users__customer_profiles ||--o{ customers : customer_id
    customers ||--o{ payment_mandates : payer_id
    memberships__memberships ||--o{ subscriptions : membership_id
    payment_mandates ||--o{ subscriptions : mandate_id
    users__customer_profiles ||--o{ invoices : customer_id
    invoices ||--o{ invoice_items : invoice_id
    bookings__bookings |o--o{ invoice_items : booking_id
    services__service_packages |o--o{ invoice_items : package_id
    invoices ||--o{ payments : invoice_id
    subscriptions |o--o{ payments : subscription_id
    payments ||--o{ payment_attempts : payment_id
    payments ||--o{ refunds : payment_id
    invoices ||--o{ adjustments : invoice_id
    users__users ||--o{ adjustments : actor_id
    reconciliation_runs ||--o{ reconciliation_items : run_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `customers.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `payment_mandates.payer_id` | [`customers`](payments.md) | Foreign key |
| `subscriptions.membership_id` | [`memberships.memberships`](memberships.md) | Module reference |
| `subscriptions.mandate_id` | [`payment_mandates`](payments.md) | Foreign key |
| `invoices.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `invoice_items.invoice_id` | [`invoices`](payments.md) | Foreign key |
| `invoice_items.booking_id` | [`bookings.bookings`](bookings.md) | Module reference |
| `invoice_items.package_id` | [`services.service_packages`](services.md) | Module reference |
| `payments.invoice_id` | [`invoices`](payments.md) | Foreign key |
| `payments.subscription_id` | [`subscriptions`](payments.md) | Foreign key |
| `payment_attempts.payment_id` | [`payments`](payments.md) | Foreign key |
| `refunds.payment_id` | [`payments`](payments.md) | Foreign key |
| `adjustments.invoice_id` | [`invoices`](payments.md) | Foreign key |
| `adjustments.actor_id` | [`users.users`](users.md) | Module reference |
| `reconciliation_items.run_id` | [`reconciliation_runs`](payments.md) | Foreign key |

## Behaviour to verify

GoCardless collects recurring memberships. A mandate authorises collection, a subscription schedules it, an invoice documents what is owed and a payment tracks settlement. Never treat mandate creation as payment. Confirm account control and the current scheduler before cutover.

Persist a verified event durably before acknowledgement. Deduplicate delivery separately from the payment operation. A delayed failure must trigger reconciliation before changing a later confirmed result. Keep provider calls outside database transactions. Test a missing response after submission, duplicate events and two refund requests exceeding the captured total.
