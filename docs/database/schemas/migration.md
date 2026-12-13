# Temporary imports

Schema `migration` · DAT-006 · DAT-007 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `import_runs` | `source text`, `snapshot_ref text`, `dry_run boolean`, `status text`, `started_at instant`, `finished_at instant?` | Record source and checkpoint. Dry runs cannot change live records. |
| `source_records` | `run_id uuid`, `record_type text`, `legacy_id text`, `digest text`, `status text` | Unique source row per run. Keep raw exports separately under restricted access. |
| `legacy_id_mappings` | `source text`, `record_type text`, `legacy_id text`, `target_id uuid` | Unique source, type and legacy ID across reruns. |
| `validation_errors` | `source_record_id uuid`, `code text`, `resolved_at instant?` | Quarantine uncertain records without copying personal details. |
| `reconciliation_results` | `run_id uuid`, `metric text`, `expected numeric`, `actual numeric` | Reconcile per currency and service. Investigate differences before handover. |

## Relationships

```mermaid
erDiagram
    import_runs ||--o{ source_records : run_id
    source_records ||--o{ validation_errors : source_record_id
    import_runs ||--o{ reconciliation_results : run_id
```

A double underscore separates an external schema from its table. The reference list includes self-references.

| Column | Target primary key | Relationship |
| --- | --- | --- |
| `source_records.run_id` | [`import_runs`](migration.md) | Foreign key |
| `validation_errors.source_record_id` | [`source_records`](migration.md) | Foreign key |
| `reconciliation_results.run_id` | [`import_runs`](migration.md) | Foreign key |
