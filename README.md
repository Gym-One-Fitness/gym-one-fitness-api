# Gym One Fitness · API

The shared API will serve the Gym One Fitness mobile and web apps. It will manage memberships, bookings, check-ins, workout records and progress.

## Planned implementation

- Build the API in C# with ASP.NET Core. Use Duende IdentityServer for sign-in and token issuance.
- Enforce access by role and by record. For example, a trainer can only review progress for customers they are authorised to support.
- Confirm bookings against capacity and prevent duplicate bookings when requests are retried.
- Accept workouts recorded offline without counting the same session twice.

This repository is at the planning stage. The database and hosting provider are still open, and there is no runnable API yet.

[Requirements](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/requirements.md) · [Technology plan](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/technology-planning.md) · [Shared API contracts](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/tree/main/contracts)
