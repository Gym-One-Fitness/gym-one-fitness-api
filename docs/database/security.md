# Access and data protection

[Database guide](README.md) · [Security requirements](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/authentication-and-security.md)

## Access by workload

| Principal | Intended scope |
| --- | --- |
| Identity runtime | Identity database only. No access to bookings or medical records. |
| Business API | Required business operations and outbox writes. No identity tables, schema ownership or routine DDL. Restrict sensitive operations through dedicated permissions. |
| Worker | Pending work and narrowly scoped job operations. No blanket report access. |
| Reporting | Approved projections and aggregates only. Exclude personal health values and private communications. |
| Migration and deployment | Separate, temporary credentials for approved imports or reviewed schema changes. |
| Operations and recovery | Audited, time-limited elevated access. Rehearse recovery in an isolated environment. |

Keep production and test environments separate. Encrypt connections, databases, files and backups. Use runtime secret management and rotate credentials. Restrict schema creation, use qualified object names and review default grants. Test denial with each runtime role. Evaluate row-level security for sensitive tables after testing connection pooling and ownership rules.

## Outbox roles

[Local initialisation](../../deploy/local/init.sql) restricts database connections. Apply the [column grants](../../deploy/local/outbox-grants.sql) as the provisioning owner after [migration](../../README.md#durable-outbox-delivery), including on retained local volumes. Check existing role memberships and default grants first: the script adds privileges and cannot remove unrelated inherited access.

- `gym_api` can insert an event with its business transaction. It cannot set delivery, attempts, lease or exhaustion fields.
- `gym_worker` gets `USAGE` on `infrastructure`, reads the event ID, type, payload, schedule, lease, attempts, terminal times and version, and updates only the schedule, lease, attempts, outcome, error, update time and version. It can read and insert only `(consumer, event_id)` on markers. It cannot update or delete markers, read `users.users` or connect to `gym_one_identity`.
- The disposable test database grants separate insert access to a fictional sink. No runtime grant covers a real destination. Review permissions again before introducing any business handler.

## Sensitive records

Recheck permissions, assignment and sharing on every access. Require recent verification and audited access for highly sensitive records. Store private object keys separately from file contents. Authorise each download. Never place credentials, QR values, report contents, message bodies or temporary download links in logs, analytics or notification previews. Keep health reports out of offline storage.

An audit entry holds the actor or system, operation, target reference, time, outcome and correlation ID. Restrict audit readers. Record consent withdrawals and enforce them immediately. Test revoked assignments, incorrect report ownership and account suspension with a still-valid token.

## Retention review

For each category, approve purpose, access, retention period, export scope, erasure method and restore behaviour. Track deletion completion across file storage and processors. Distinguish operational history from personal identifiers. Review exceptions and expiry with the policy owner before launch. Use fictional demo data only.
