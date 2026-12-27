# Solution architecture

## One gym

Build a bespoke platform for Gym One Fitness at its current site. Configure one gym, its time zone, facilities and policies. Resolve the site on the server and enforce staff permissions there. Leave out branch selection, tenant routing, per-tenant billing and shared hosting of independent gyms. Keep the current site’s details in configuration and business records so that dates, services and membership terms are never hard-coded.

The gym may use the product to demonstrate future commercial work. Use an isolated demo with fictional records and disabled live integrations. Before licensing to another gym, review redistribution rights (including Duende), support obligations, branding, data isolation and separate deployments versus shared tenancy. A second branch and an independent customer require different decisions.

## Target layout

Use .NET 10 and C# in a modular monolith. The tree shows intended project boundaries. Create projects as their first workflow arrives.

```text
GymOneFitness.slnx
src/
  Hosts/
    GymOneFitness.Api/
    GymOneFitness.IdentityServer/
    GymOneFitness.Worker/
  Modules/
    GymOneFitness.Facilities/
    GymOneFitness.Memberships/
    GymOneFitness.Bookings/
    GymOneFitness.AccessControl/
    GymOneFitness.Payments/
    GymOneFitness.Workouts/
  Integrations/
    GymOneFitness.GoCardless/
    GymOneFitness.Email/
    GymOneFitness.PushNotifications/
  BuildingBlocks/
    GymOneFitness.SharedKernel/
    GymOneFitness.Infrastructure/
    GymOneFitness.Presentation/
tools/GymOneFitness.Migration/
tests/
  Unit/
  Integration/
  Functional/
  Architecture/
  Performance/
deploy/
.github/workflows/
```

The tree above describes the target. The [current solution](../GymOneFitness.slnx) contains three hosts, two building blocks and the Facilities and Users modules. The [worker](../src/Hosts/GymOneFitness.Worker/Program.cs) registers the modules, health probes and the [durable outbox poller](../src/Hosts/GymOneFitness.Worker/Outbox/OutboxPoller.cs) delivered in [API #10](https://github.com/Gym-One-Fitness/gym-one-fitness-api/issues/10). The production handler registry is empty; only the isolated integration fixture registers a fictional test destination. Keep ClubManager formats in the planned migration tool. See the [business module map](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/docs/architecture.md#api-modules) for later capabilities.

Keep shared code small. SharedKernel holds stable common primitives, Infrastructure provides technical services and Presentation defines HTTP conventions. Business policies belong to the owning module. Hosts compose implementations. Modules never reference hosts.

## Foundation modules

The [Facilities module](../src/Modules/GymOneFitness.Facilities/FacilitiesModule.cs) registers the gym calendar in the API and worker. The [query handler](../src/Modules/GymOneFitness.Facilities/Features/GetGymDate/GetGymDateHandler.cs) reads the current instant through `TimeProvider`. The domain converts it to a local date. Consumers inject [IGetGymDate](../src/Modules/GymOneFitness.Facilities/Contracts/IGetGymDate.cs) without supplying a site or time zone. See the [boundary checks](development.md#foundation-checks).

Trace `GET /api/v1/account` through the second module:

1. The [API host](../src/Hosts/GymOneFitness.Api/Program.cs) registers bearer authentication. [Token validation](../src/Hosts/GymOneFitness.Api/Authentication/ApiAuthentication.cs) establishes one trusted issuer and subject. An authentication failure ends the read before the business lookup.
2. The [endpoint](../src/Hosts/GymOneFitness.Api/Features/GetCurrentAccount/GetCurrentAccountEndpoint.cs) requires the `Customer` role. It passes the verified pair and request cancellation token through the [Users contract](../src/Modules/GymOneFitness.Users/Contracts/UserContracts.cs).
3. The [query handler](../src/Modules/GymOneFitness.Users/Features/GetCurrentAccount/GetCurrentAccountHandler.cs) reads the active mapping without tracking changes. It projects only the business UUID. A missing or suspended mapping produces the same refusal as a missing role.

The API never queries the identity database to complete this read. [Account tests](development.md#account-and-identity-checks) exercise attempts to supply a different account in the URL or body.

## Inside a module

Begin with one class library per module. For example, freezing a membership involves the following parts.

| Path inside GymOneFitness.Memberships | Responsibility |
| --- | --- |
| `Domain/` | The Membership aggregate enforces lifecycle transitions and validates freeze dates. Value objects represent concepts such as a date range. Domain events describe changes. |
| `Features/FreezeMembership/` | Endpoint, command, handler, validator and response for this use case. Add an explicit mapper where useful. |
| `Contracts/` | Small public operations and response types for other modules, such as checking membership eligibility. |
| `Infrastructure/Persistence/` | Module DbContext, entity configurations and migrations. |
| `MembershipsModule.cs` | Register dependencies and expose the module’s endpoints to the host. |

Keep domain types independent of HTTP, EF Core and external providers. Use domain services for rules spanning domain objects. Prefer simple handlers for straightforward changes such as notification preferences. Mark implementation types internal. A folder alone cannot enforce dependencies, so verify them with [architecture tests](development.md#test-plan).

## Request handling and module boundaries

Use lightweight CQRS on one database. Commands change state. Queries project read models without side effects. Inject the handler directly into each Minimal API endpoint. Use filters and decorators for shared validation, tracing and other cross-cutting behaviour. Keep business rules out of endpoints.

For a freeze, the endpoint binds the request, the validator checks its shape and the handler authorises the caller against the membership. The aggregate checks its current state and dates. The handler saves the change and pending events together. A subsequent query reads the committed state.

- Call another module’s public contract synchronously when an answer is required to proceed. Never share tracked entities, write another module’s tables or expose its DbContext.
- Put multi-module coordination in the initiating workflow. Keep dependencies acyclic. A booking coordinates eligibility and credit use through Memberships.
- Publish a durable integration event when a reaction can follow commit. Keep domain events internal and expose only the required fields to subscribers. Use [atomic writes and retry-safe consumers](persistence.md#booking-proof-of-concept).
