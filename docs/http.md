# HTTP conventions

Use ASP.NET Core Minimal APIs under `/api/v1` with REST resources, JSON, System.Text.Json and camelCase fields. Publish OpenAPI descriptions, render them with Scalar and generate TypeScript clients for Expo and Next.js. The API emits its OpenAPI 3.1 document at `/openapi/v1.json`; the pinned account contract is validated alongside runtime responses in API tests. Coordinate changes with the [shared contracts](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/tree/main/contracts). Preserve installed mobile versions, check schema compatibility in CI and introduce a new major API version for breaking changes.

Use explicit request and response models, FluentValidation for request rules and explicit mapping. Allow only documented filters and sort fields. Use bounded cursor pagination for large or changing lists with a deterministic tie-breaker. Pass CancellationToken through asynchronous work. A disconnected client may still have a committed operation.

Apply the [shared identity and access rules](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/authentication-and-security.md). Validate access tokens and check current permissions for each action and record, including trainer assignments and membership eligibility. Enforce fresh authentication where required. Apply rate limits and include a trace identifier in failures.

## Retries

Use an `Idempotency-Key` for repeat-sensitive commands such as creating a booking or starting a payment. Scope it to the caller and operation. Compare the request content, protect concurrent attempts and persist the outcome with the business change. Recheck access before replaying a result. Return a conflict if the key is reused with different content. Specify retention and in-progress responses in the versioned contract before implementation.

Use stable entry IDs for queued workouts and recheck ownership on reconnect. A retry must never count the same workout twice. Bookings, check-ins and payments require server confirmation. Verify the result following a timeout before starting a new operation.

## Failure contract

Return RFC 9457 Problem Details as `application/problem+json`. Map expected domain failures to stable codes. Log unexpected exceptions privately with the trace ID and return a safe message. Clients use the code for accessible, localised copy.

The foundation middleware lives in `GymOneFitness.Presentation`. Call `AddApiProblemDetails` and `UseApiProblemDetails` from each HTTP host. General Problem responses include `type`, `title`, `status`, `detail`, `code`, `instance` and `traceId`; they never include exception messages or stack traces. The approved minimal account contract is stricter for its 200/401/403 responses: current-account Problem Details include `type`, `title`, `status`, `code`, `detail` and `traceId` without `instance`, return `Cache-Control: no-store`, and include `WWW-Authenticate: Bearer` on 401. Follow the pinned contract where it is stricter. Throw `InvalidRequestException` (400 `INVALID_REQUEST`), `ValidationException` (422 `VALIDATION_FAILED`), `AuthenticationRequiredException` (401 `AUTHENTICATION_REQUIRED` with a Bearer challenge), `AccessDeniedException` (403 `ACCOUNT_ACCESS_DENIED`), `ResourceNotFoundException` (404 `RESOURCE_NOT_FOUND`) or `ConflictException` (409, with an optional stable code such as `BOOKING_SESSION_FULL`) from handlers. Unknown routes and disallowed methods use the same format.

| Status | Use |
| --- | --- |
| 400 | Malformed request or invalid field format |
| 401 | Missing or invalid authentication |
| 403 | Authenticated caller lacks permission |
| 404 | Record missing or deliberately concealed |
| 409 | Conflict with current state, capacity or a reused request key |
| 422 | Well-formed request violates a business validation rule |
| 429 | Request rate exceeded |
| 500 | Unexpected server failure |

Example response for the customer who misses the last place in a class, pending the final OpenAPI schema.

```json
{
  "type": "https://api.gymonefitness.co.uk/errors/session-full",
  "title": "Session is full",
  "status": 409,
  "code": "BOOKING_SESSION_FULL",
  "detail": "There are no remaining places for this session.",
  "traceId": "example-trace-id"
}
```
