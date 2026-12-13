# Schema changes and ClubManager imports

[Database guide](README.md) · [Migration plan](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/docs/migration.md)

## EF Core schema releases

1. Give each DbContext its own schema and migration history table. Place configurations and migrations under the module’s Infrastructure/Persistence directory. Track provider-managed identity migrations separately.
2. Generate a reviewed SQL script or migration bundle. Check extension permissions, locks, dependencies and any data loss. Add new fields compatibly, backfill in bounded batches, verify counts, then tighten constraints. Remove old fields only after older applications stop using them.
3. In CI, migrate an empty database and a representative previous version with fictional data using Testcontainers. Verify schema ownership, foreign keys, constraints and concurrent booking behaviour. Test both the previous and new application release during rollout.
4. Back up and rehearse recovery. Apply the reviewed artefact once per target with dedicated migration credentials. Disable automatic schema changes on API startup. Check history, pending migrations and application health before promotion.
5. If verification fails, stop promotion. Roll back compatible application changes or apply a tested forward repair. Reconcile new live writes before considering restoration.

## Legacy data

Confirm the actual staff system and permitted extraction route. Use authorised APIs, structured exports or supplier assistance. Restrict imports to the [migration schema](schemas/migration.md) and controlled module operations. Raw exports have no place in source control.

Dry-run mappings, validate identities and compare totals by service, currency and billing date. Rehearse interruption and rerun against the same snapshot. Reuse legacy mappings, quarantine uncertain matches and provision staff through verified invitations. Never import passwords or issue live charges as a side effect.

At handover, pause affected writes, capture final changes and confirm one writer per workflow. Reconcile mandates, pending collections, upcoming bookings, credit balances and access before reopening. Require staff sign-off. Preserve necessary ID mappings under a documented retention policy. Remove temporary credentials and purge staging records when approved.
