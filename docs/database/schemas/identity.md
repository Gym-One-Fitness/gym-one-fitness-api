# Identity store

[Database guide](../README.md) · AUTH-001 · AUTH-006 · AUTH-014 · APP-005 · APP-006

Propose a separate PostgreSQL database named `gym_one_identity`. Generate physical tables from the selected ASP.NET Core Identity and Duende EF stores. Compare generated keys, lengths, constraints and indexes against this logical mapping before accepting the first migration. Business table defaults do not apply.

**Foundation implementation · API #7.** The local authority uses `IdentityDatabaseContext` in schema `identity` with migration `20261224174043_InitialIdentity` and `OperationalDatabaseContext` in schema `operational` with migration `20261224174044_InitialOperational`, each with its own migration history table in `gym_one_identity`. The fictional seed creates one verified ASP.NET Core Identity user with subject `fictional-foundation-user` and only the `Customer` role; the `(issuer, subject)` pair maps through the business store to the API #5 account UUID without a cross-database foreign key or email matching. Configuration names, local client registrations, guarded seeding, migration commands and token policy are documented in the [API README](../../README.md#identity-authority).

| Proposed schema | Framework entities | Required behaviour |
| --- | --- | --- |
| `identity` | Users, roles, user roles, user claims, role claims, logins and tokens | Stable user key, unique normalised login, unique provider and provider key, unique user-role pair. Keep credentials, MFA and recovery here. |
| `configuration` | Clients, redirects, scopes, resources and grants configuration | Optional if configuration lives in code. Distinguish mobile and web clients. Keep secret material out of source control. |
| `operational` | Persisted grants, refresh token state and server-side sessions where enabled | Track subject, client, expiry, consumption and revocation. Index active sessions by subject and expired records for cleanup. |

```mermaid
erDiagram
    ACCOUNT ||--o{ EXTERNAL_LOGIN : links
    ACCOUNT ||--o{ USER_ROLE : receives
    ROLE ||--o{ USER_ROLE : grants
    ACCOUNT ||--o{ SESSION : starts
    ACCOUNT ||--o| BUSINESS_USER : identifies
```

## Account linkage

Use a stable issuer and subject pair across the registered clients. Confirm the same person resolves to one business account across email, Apple and Google. Map the verified identity to [users.users](users.md) with a unique pair of text fields. Never join on email or create cross-database foreign keys.

Self-registration creates a customer account without membership. Issue privileged grants only after verified invitation acceptance and MFA. Keep effective role assignments in Identity. Business profiles describe employment and authorised relationships. Check current access on each operation. Revocation must apply even when an older access token remains valid.

## Failure tests

Retry provisioning after an interruption between stores. Resolve the same subject without another profile. Test a revoked refresh session, an invitation accepted twice and a matching email from an unlinked provider. Follow the [session and recovery policy](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/authentication-and-security.md) for lifetimes and fresh verification.
