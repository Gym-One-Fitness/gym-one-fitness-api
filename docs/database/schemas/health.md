# Private reports and assessments

Schema `health` · REQ-019 · REQ-030 · REQ-033 · PRI-006 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `assessments` | `customer_id uuid`, `assessed_at instant`, `kind text` | Restrict access independently of coaching assessments. |
| `reports` | `customer_id uuid`, `booking_id uuid?`, `source text`, `status text` | Check customer and appointment together. Distinguish personal uploads from issued reports. |
| `report_versions` | `report_id uuid`, `revision int`, `object_key text`, `released_at instant?`, `superseded_at instant?` | Unique revision per report and private object key. Keep corrections traceable. |
| `biomarkers` | `code text`, `name text` | Unique code within the agreed coding system. |
| `biomarker_results` | `report_version_id uuid`, `biomarker_id uuid`, `value numeric?`, `result_text text?`, `unit text?` | Preserve source precision and qualifiers. Require a value or original text. |
| `reference_ranges` | `result_id uuid`, `lower_bound numeric?`, `upper_bound numeric?`, `description text?` | Retain the supplied range and original units. |
| `report_access_history` | `report_version_id uuid`, `actor_id uuid`, `occurred_at instant`, `outcome text` | Append access outcomes without results or download URLs. |
| `screening_responses` | `customer_id uuid`, `form_version text`, `object_key text` | Private responses. Enforce separate purpose and retention. |

## Relationships

```mermaid
erDiagram
    users__customer_profiles ||--o{ assessments : customer_id
    users__customer_profiles ||--o{ reports : customer_id
    bookings__bookings |o--o{ reports : booking_id
    reports ||--o{ report_versions : report_id
    report_versions ||--o{ biomarker_results : report_version_id
    biomarkers ||--o{ biomarker_results : biomarker_id
    biomarker_results ||--o{ reference_ranges : result_id
    report_versions ||--o{ report_access_history : report_version_id
    users__users ||--o{ report_access_history : actor_id
    users__customer_profiles ||--o{ screening_responses : customer_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `assessments.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `reports.customer_id` | [`users.customer_profiles`](users.md) | Module reference |
| `reports.booking_id` | [`bookings.bookings`](bookings.md) | Module reference |
| `report_versions.report_id` | [`reports`](health.md) | Foreign key |
| `biomarker_results.report_version_id` | [`report_versions`](health.md) | Foreign key |
| `biomarker_results.biomarker_id` | [`biomarkers`](health.md) | Foreign key |
| `reference_ranges.result_id` | [`biomarker_results`](health.md) | Foreign key |
| `report_access_history.report_version_id` | [`report_versions`](health.md) | Foreign key |
| `report_access_history.actor_id` | [`users.users`](users.md) | Module reference |
| `screening_responses.customer_id` | [`users.customer_profiles`](users.md) | Module reference |

## Behaviour to verify

Only the authenticated owner may read their released provider report after fresh verification. A booking, staff role, trainer assignment or sharing preference grants no report access. No general report access grants are planned. Keep uploads separate from provider release. The authorised release process and lab format remain open.

Keep reports online only. Test two appointments for one owner, an unreleased revision and another customer’s record. Do not compare biomarker trends until units and methods are compatible.
