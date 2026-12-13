# Membership contracts and credits

Schema `memberships` · REQ-009 · REQ-037 · REQ-040 · REQ-044 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `membership_plans` | `code text`, `name text`, `archived_at instant?` | Unique stable code. Archive to stop new sales. |
| `membership_plan_versions` | `plan_id uuid`, `revision int`, `sale_period daterange`, `price money`, `currency currency`, `billing_interval text` | Unique plan and revision. Non-negative price. Published terms are immutable. Prevent overlapping sale periods for the same offer. |
| `membership_plan_benefits` | `plan_version_id uuid`, `service_id uuid`, `quantity int?`, `reset_interval text` | Unique version and service. Positive quantity or null for unlimited access. |
| `memberships` | `customer_id uuid`, `status text`, `start_date date`, `end_date date?` | End is exclusive and later than start. Lock the membership for competing lifecycle changes. |
| `membership_periods` | `membership_id uuid`, `plan_version_id uuid`, `effective_period daterange`, `agreed_price money`, `currency currency` | Prevent overlapping periods per membership. Preserve the contracted price and terms. |
| `membership_freezes` | `membership_id uuid`, `period daterange`, `status text`, `billing_effect text`, `allowance_effect text` | No overlapping approved freezes. Present the effects before confirmation. |
| `membership_changes` | `membership_id uuid`, `new_version_id uuid`, `effective_on date`, `status text` | Apply an approved change once by splitting the current period. |
| `membership_cancellations` | `membership_id uuid`, `requested_at instant`, `effective_on date`, `status text` | One pending cancellation per membership. Keep historical terms. |
| `membership_entitlements` | `period_id uuid`, `benefit_id uuid`, `valid_period daterange` | Benefit must belong to the period’s plan version. Check eligibility at the service date. |
| `credit_allocations` | `customer_id uuid`, `service_id uuid`, `entitlement_id uuid?`, `purchase_item_id uuid?`, `valid_period daterange`, `remaining int` | Non-negative balance. Identify the membership allowance, package purchase or authorised promotional source. |
| `credit_transactions` | `allocation_id uuid`, `booking_id uuid?`, `operation_key text`, `delta int`, `reason text`, `reverses_id uuid?` | Unique operation key per allocation. Non-zero signed units. Append compensations and prevent duplicate reversal. |
| `guest_passes` | `membership_id uuid`, `expires_at instant`, `used_at instant?` | Redeem once before expiry. |
| `referrals` | `referrer_id uuid`, `referred_id uuid`, `status text` | Disallow self-referral and duplicate reward grants. |

## Relationships

```mermaid
erDiagram
    membership_plans ||--o{ membership_plan_versions : plan_id
    membership_plan_versions ||--o{ membership_plan_benefits : plan_version_id
    services__services ||--o{ membership_plan_benefits : service_id
    users__customer_profiles ||--o{ memberships : customer_id
    memberships ||--o{ membership_periods : membership_id
    membership_plan_versions ||--o{ membership_periods : plan_version_id
    memberships ||--o{ membership_freezes : membership_id
    memberships ||--o{ membership_changes : membership_id
    membership_plan_versions ||--o{ membership_changes : new_version_id
    memberships ||--o{ membership_cancellations : membership_id
    membership_periods ||--o{ membership_entitlements : period_id
    membership_plan_benefits ||--o{ membership_entitlements : benefit_id
    users__customer_profiles ||--o{ credit_allocations : customer_id
    services__services ||--o{ credit_allocations : service_id
    membership_entitlements |o--o{ credit_allocations : entitlement_id
    payments__invoice_items |o--o{ credit_allocations : purchase_item_id
    credit_allocations ||--o{ credit_transactions : allocation_id
    bookings__bookings |o--o{ credit_transactions : booking_id
    memberships ||--o{ guest_passes : membership_id
    users__customer_profiles ||--o{ referrals : referrer_id
    users__customer_profiles ||--o{ referrals : referred_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `membership_plan_versions.plan_id` | [`membership_plans`](memberships.md) | Foreign key |
| `membership_plan_benefits.plan_version_id` | [`membership_plan_versions`](memberships.md) | Foreign key |
| `membership_plan_benefits.service_id` | [`services.services`](services.md) | Module reference |
| `memberships.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `membership_periods.membership_id` | [`memberships`](memberships.md) | Foreign key |
| `membership_periods.plan_version_id` | [`membership_plan_versions`](memberships.md) | Foreign key |
| `membership_freezes.membership_id` | [`memberships`](memberships.md) | Foreign key |
| `membership_changes.membership_id` | [`memberships`](memberships.md) | Foreign key |
| `membership_changes.new_version_id` | [`membership_plan_versions`](memberships.md) | Foreign key |
| `membership_cancellations.membership_id` | [`memberships`](memberships.md) | Foreign key |
| `membership_entitlements.period_id` | [`membership_periods`](memberships.md) | Foreign key |
| `membership_entitlements.benefit_id` | [`membership_plan_benefits`](memberships.md) | Foreign key |
| `credit_allocations.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `credit_allocations.service_id` | [`services.services`](services.md) | Module reference |
| `credit_allocations.entitlement_id` | [`membership_entitlements`](memberships.md) | Foreign key |
| `credit_allocations.purchase_item_id` | [`payments.invoice_items`](payments.md) | Module reference |
| `credit_transactions.allocation_id` | [`credit_allocations`](memberships.md) | Foreign key |
| `credit_transactions.booking_id` | [`bookings.bookings`](bookings.md) | Module reference |
| `credit_transactions.reverses_id` | [`credit_transactions`](memberships.md) | Foreign key |
| `guest_passes.membership_id` | [`memberships`](memberships.md) | Foreign key |
| `referrals.referrer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `referrals.referred_id` | [`users.customer_profiles`](users.md) | Module reference |

## Behaviour to verify

The effective period selects the plan version. Avoid copying a second current plan pointer onto the membership. For a fictional January upgrade from £30 to £35 on 15 January, close the old period at 15 January and open the new one that day. A catalogue price change alone never alters either agreement. Decide proration and notice rules before billing.

For a ten-session package, post +10, then −1 for each of two bookings and +1 for an eligible cancellation. The balance is nine. Update the guarded remaining count and append its ledger entry in one transaction. Reconcile the count against the signed sum. Test duplicate refunds, expired credits and two simultaneous spends of the last credit.
