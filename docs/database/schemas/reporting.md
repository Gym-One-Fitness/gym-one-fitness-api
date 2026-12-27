# Operational reporting

Schema `reporting` · REQ-036 · REQ-071 · REQ-076 · [Catalogue](../README.md)

## Tables

Apply [common columns and types](../conventions.md) to every row below. A trailing `?` marks a nullable field.

| Table | Additional columns | Rules |
| --- | --- | --- |
| `daily_metrics` | `day date`, `metric text`, `value numeric`, `refreshed_at instant` | Unique day and metric. Rebuild from approved sources. |
| `attendance_by_hour` | `hour_start instant`, `visits int`, `refreshed_at instant` | Unique hour. Aggregate without member identifiers. Exclude clinical data. |
