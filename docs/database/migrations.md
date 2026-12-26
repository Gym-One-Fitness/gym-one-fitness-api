# Schema changes and ClubManager imports

[Database guide](README.md) · [Migration plan](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/docs/migration.md)

## Foundation migrations

After a [Debug build](../../README.md#clean-build-and-checks), use the EF Core 10 CLI to inspect the compiled migrations offline. Run these commands in order from the repository root. Two simultaneous invocations for the identity project can collide while copying build tools.

```sh
dotnet ef migrations list --no-connect --no-build --context UsersDbContext --project src/Modules/GymOneFitness.Users
dotnet ef migrations list --no-connect --no-build --context OutboxDbContext --project src/BuildingBlocks/GymOneFitness.Infrastructure
dotnet ef migrations list --no-connect --no-build --context IdentityDatabaseContext --project src/Hosts/GymOneFitness.IdentityServer
dotnet ef migrations list --no-connect --no-build --context OperationalDatabaseContext --project src/Hosts/GymOneFitness.IdentityServer
```

`--no-connect` cannot report pending or applied status. Compare the following IDs with the corresponding history tables on the authorised disposable target.

| Database | Context and migration | History table |
| --- | --- | --- |
| `gym_one_fitness` | [UsersDbContext · 20261224153415_InitialCreate](../../src/Modules/GymOneFitness.Users/Infrastructure/Persistence/Migrations/20261224153415_InitialCreate.cs) | `users.__ef_migrations_history` |
| `gym_one_fitness` | [OutboxDbContext · 20261225190942_DurableOutbox](../../src/BuildingBlocks/GymOneFitness.Infrastructure/Outbox/Migrations/20261225190942_DurableOutbox.cs) | `infrastructure.__ef_migrations_history` |
| `gym_one_identity` | [IdentityDatabaseContext · 20261224174043_InitialIdentity](../../src/Hosts/GymOneFitness.IdentityServer/Data/Migrations/Identity/20261224174043_InitialIdentity.cs) | `identity.__ef_migrations_history` |
| `gym_one_identity` | [OperationalDatabaseContext · 20261224174044_InitialOperational](../../src/Hosts/GymOneFitness.IdentityServer/Data/Migrations/Operational/20261224174044_InitialOperational.cs) | `operational.__ef_migrations_history` |

For a fresh, disposable local target, check `ConnectionStrings__Business` and `ConnectionStrings__Identity` point to the intended databases before applying anything. The design-time factories default to localhost if a setting is absent. Use temporary migration credentials, separate from the services. With the business target verified, run `dotnet ef database update --context UsersDbContext --project src/Modules/GymOneFitness.Users`, then apply the [outbox migration and grants](../../README.md#durable-outbox-delivery) for `OutboxDbContext`. Follow the [identity instructions](../../README.md#identity-authority) for the two identity contexts. Check all four histories and the runtime permissions separately. Stop on a mismatch. The Worker waits for both the outbox tables and grants before polling.

### Why a migrated database can still deny access

1. The [identity seed](../../src/Hosts/GymOneFitness.IdentityServer/Identity/IdentitySeeder.cs) is opt-in and creates one fictional Customer in the identity store. It cannot create a business row. Keep it disabled in Production.
2. The [business seeder](../../src/Modules/GymOneFitness.Users/Infrastructure/Persistence/UsersSeeder.cs) is a service the [account fixture](../../tests/Integration/GymOneFitness.IntegrationTests/AccountApiTestSupport.cs) calls explicitly. There is no business seed command in the stock Compose startup. Use the [integration suite](../development.md#account-and-identity-checks) for a repeatable seeded check.
3. The configured issuer and subject must match one active mapping. Repeating the same seed preserves it. A different issuer for the same fictional ID fails; investigate configuration and preserve the original row. Never match by email or grant wider access to resolve a refusal.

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
