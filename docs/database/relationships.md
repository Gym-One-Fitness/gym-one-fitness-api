# Relationships across modules

[Database guide](README.md)

```mermaid
erDiagram
    BUSINESS_USER |o--o| CUSTOMER_PROFILE : claims
    CUSTOMER_PROFILE ||--o{ MEMBERSHIP : holds
    MEMBERSHIP ||--o{ MEMBERSHIP_PERIOD : covers
    PLAN_VERSION ||--o{ MEMBERSHIP_PERIOD : defines
    MEMBERSHIP ||--o{ SUBSCRIPTION : funds
    SUBSCRIPTION |o--o{ PAYMENT : schedules
    CUSTOMER_PROFILE ||--o{ INVOICE : receives
    INVOICE ||--o{ PAYMENT : settles
    PAYMENT ||--o{ REFUND : offsets
    CUSTOMER_PROFILE ||--o{ CREDIT_ALLOCATION : owns
    CREDIT_ALLOCATION ||--o{ CREDIT_TRANSACTION : records
    BOOKING |o--o{ CREDIT_TRANSACTION : consumes
    CUSTOMER_PROFILE ||--o{ BOOKING : makes
    SESSION ||--o{ BOOKING : accepts
    SERVICE ||--o{ SESSION : defines
    SESSION ||--o{ RESOURCE_RESERVATION : requires
    RESOURCE ||--o{ RESOURCE_RESERVATION : occupies
```

## Following one member

A fictional imported customer has a profile and membership before they have a login. After verification, the [user](schemas/users.md) claims that profile. The active [membership period](schemas/memberships.md) supplies the agreed price and benefits. [Payments](schemas/payments.md) matches the mandate and collection schedule to the obligation. Check payment history separately from current eligibility.

A trainer session reserves one trainer and room even when multiple customers can attend. Each confirmed [booking](schemas/bookings.md) consumes capacity and any required credit. The debit points back to the booking. An eligible cancellation posts a credit reversal. Attendance at the class and [gym entry](schemas/access_control.md) remain distinct.

## Referential integrity

Use foreign keys inside each schema. Across schemas, default to stable UUIDs verified through module contracts. Review a cross-schema foreign key only for a stable relationship with agreed migration ordering and retention. Never cascade deletes across modules. Detect dangling references in reconciliation jobs. Within a module, restrict deletion of referenced history and allow cascades only for disposable child data.

External subjects, merchant references and legacy IDs remain separate from internal IDs. Never infer ownership from a submitted UUID. Validate that linked records belong to the same customer, especially for refunds, entitlements and [health reports](schemas/health.md).
