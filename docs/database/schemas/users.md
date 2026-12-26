# Users and membership claims

Schema `users` · REQ-007 · REQ-008 · AUTH-006 · DAT-003 · [Catalogue](../README.md)

The [first business migration](../migrations.md#foundation-migrations) creates only `users.users` from this catalogue. [UserConfiguration](../../../src/Modules/GymOneFitness.Users/Infrastructure/Persistence/UserConfiguration.cs) enforces a unique, non-blank issuer and subject pair, `active` or `suspended` status and a positive version. Only an active mapping can yield the [account ID](../../../README.md#protected-account-read). Profiles, claims and the remaining relationships are planned.

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `users` | `issuer text`, `subject text`, `status text` | Unique (issuer, subject). This links the account to the business user across sign-in methods. |
| `customer_profiles` | `user_id uuid?`, `display_name text`, `date_of_birth date?` | Unique linked user. Unclaimed imported customers have no user. Collect birth date only where required. |
| `membership_claims` | `user_id uuid`, `customer_id uuid`, `status text`, `expires_at instant`, `verified_at instant?` | Only one successful claim per customer. Check proof and expiry before linking. |
| `addresses` | `customer_id uuid`, `purpose text`, `address_lines text`, `postcode text`, `country_code char(2)` | Restrict to purposes that require an address. |
| `emergency_contacts` | `customer_id uuid`, `name text`, `phone text`, `relationship text?` | Restrict access and review stale contacts. |
| `preferences` | `user_id uuid`, `units text`, `locale text`, `theme text` | One row per user. Validate supported values. |
| `consent_records` | `user_id uuid`, `purpose text`, `document_version text`, `decision text`, `occurred_at instant` | Append decisions and withdrawals. Use the latest applicable decision per purpose. |
| `account_deletion_requests` | `user_id uuid`, `requested_at instant`, `status text`, `completed_at instant?` | One active request per user. Track completion across processors. |

## Relationships

```mermaid
erDiagram
    users |o--o| customer_profiles : user_id
    users ||--o{ membership_claims : user_id
    customer_profiles ||--o{ membership_claims : customer_id
    customer_profiles ||--o{ addresses : customer_id
    customer_profiles ||--o{ emergency_contacts : customer_id
    users ||--o| preferences : user_id
    users ||--o{ consent_records : user_id
    users ||--o{ account_deletion_requests : user_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `customer_profiles.user_id` | [`users`](users.md) | Foreign key |
| `membership_claims.user_id` | [`users`](users.md) | Foreign key |
| `membership_claims.customer_id` | [`customer_profiles`](users.md) | Foreign key |
| `addresses.customer_id` | [`customer_profiles`](users.md) | Foreign key |
| `emergency_contacts.customer_id` | [`customer_profiles`](users.md) | Foreign key |
| `preferences.user_id` | [`users`](users.md) | Foreign key |
| `consent_records.user_id` | [`users`](users.md) | Foreign key |
| `account_deletion_requests.user_id` | [`users`](users.md) | Foreign key |

## Behaviour to verify

A new customer can register and book an eligible paid service without a membership. Imported memberships reference the existing customer profile. After proof of control, atomically attach that profile to the user. If registration already created a second profile, stop for a verified merge and preserve both sets of references. Never infer a match from email, phone or name alone.

Test two accounts claiming one imported profile concurrently. Only one may link. A rejected claim grants no access. Closing a membership leaves the account intact.
