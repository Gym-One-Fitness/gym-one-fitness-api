# Gym One Fitness database guide

**Design for review · 13 December 2026.** Start with [identity](schemas/identity.md), [users](schemas/users.md), [memberships](schemas/memberships.md) and [payments](schemas/payments.md). The [relationship diagram](relationships.md) traces an imported member through billing and booking.

[ADR-0012](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/architecture-decisions/0012-persistence.md) establishes PostgreSQL, EF Core, Npgsql and module-owned business schemas. For v0.1, start with the [four Foundation migrations](migrations.md#foundation-migrations) and the [integration checks](../development.md#account-and-identity-checks). Compose creates two databases and runtime roles. The migrations create `users.users`, the `infrastructure` outbox tables and the framework tables in `identity` and `operational`; the runtime outbox grants are applied separately. The catalogue also describes future designs. Confirm actual tables against the migrations for the version you are operating.

## Design and operation

| Guide | Question it answers |
| --- | --- |
| [Architecture](architecture.md) | Which application owns each database and transaction? |
| [Conventions](conventions.md) | What types, keys, constraints and deletion rules apply? |
| [Relationships](relationships.md) | How do customers, subscriptions, appointments and credits fit together? |
| [Indexing](indexing.md) | Which lookups and race conditions need database support? |
| [Migrations](migrations.md) | How do we change tables and import ClubManager records safely? |
| [Security](security.md) | Who can access data and how do we isolate health records? |
| [Backup and recovery](backup-and-recovery.md) | What must work before reopening the gym systems after recovery? |

## Schema catalogue

The [identity store](schemas/identity.md) uses framework-managed tables. The following 23 business schemas describe the intended product over time. Create only the tables required by each delivery phase. References to later capabilities can be introduced through later migrations.

| Schema | Responsibility | Proposed tables |
| --- | --- | ---: |
| [`users`](schemas/users.md) | Users and membership claims | 8 |
| [`workforce`](schemas/workforce.md) | Staff and trainers | 8 |
| [`memberships`](schemas/memberships.md) | Membership contracts and credits | 13 |
| [`payments`](schemas/payments.md) | Payments and reconciliation | 12 |
| [`facilities`](schemas/facilities.md) | Gym and resources | 7 |
| [`services`](schemas/services.md) | Service catalogue | 9 |
| [`bookings`](schemas/bookings.md) | Schedules and reservations | 10 |
| [`access_control`](schemas/access_control.md) | Entry and visits | 5 |
| [`workouts`](schemas/workouts.md) | Workout plans and offline logs | 12 |
| [`health`](schemas/health.md) | Private reports and assessments | 8 |
| [`coaching`](schemas/coaching.md) | Coaching | 2 |
| [`progress`](schemas/progress.md) | Progress and sharing | 4 |
| [`nutrition`](schemas/nutrition.md) | Nutrition and wellness | 3 |
| [`gamification`](schemas/gamification.md) | Challenges and achievements | 4 |
| [`community`](schemas/community.md) | Community | 5 |
| [`messaging`](schemas/messaging.md) | Trainer messaging | 2 |
| [`notifications`](schemas/notifications.md) | Notifications and announcements | 3 |
| [`commerce`](schemas/commerce.md) | Shop and vouchers | 6 |
| [`support`](schemas/support.md) | Support and feedback | 3 |
| [`reporting`](schemas/reporting.md) | Operational reporting | 2 |
| [`audit`](schemas/audit.md) | Audit history | 1 |
| [`infrastructure`](schemas/infrastructure.md) | Reliable operations and configuration | 5 |
| [`migration`](schemas/migration.md) | Temporary imports | 5 |

## First implementation checks

1. Link an imported member to one verified account while allowing a non-member to register. Test duplicate claims.
2. Apply a price change without altering existing terms. Reconcile recurring collections and retry a provider event.
3. Run the [last-place concurrency proof](../persistence.md#booking-proof-of-concept) using real PostgreSQL. Include a rollback after a credit debit.
4. Rehearse an interrupted import and a restore with live integrations disabled. Check the [shared requirements](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/requirements.md) and [security rules](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/authentication-and-security.md) before approving production data.
