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

The API host registers modules, configuration, middleware and endpoints. IdentityServer handles sign-in with ASP.NET Core Identity. The independently deployable Worker runs durable jobs. Keep ClubManager import formats in the migration tool. See the [business module map](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/docs/architecture.md#api-modules) for additional capabilities.

Keep shared code small. SharedKernel holds stable common primitives, Infrastructure provides technical services and Presentation defines HTTP conventions. Business policies belong to the owning module. Hosts compose implementations. Modules never reference hosts.

## Foundation module

The [Facilities module](../src/Modules/GymOneFitness.Facilities/FacilitiesModule.cs) registers the gym calendar in the API and worker. The [query handler](../src/Modules/GymOneFitness.Facilities/Features/GetGymDate/GetGymDateHandler.cs) reads the current instant through `TimeProvider`. The domain converts it to a local date. Consumers inject [IGetGymDate](../src/Modules/GymOneFitness.Facilities/Contracts/IGetGymDate.cs) without supplying a site or time zone. See the [boundary checks](development.md#foundation-checks).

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
