# API infrastructure — SDD 0010

- Feature: `api-infrastructure`
- Status: Draft
- PRD: Not applicable. This document groups shared API components.
- PRD source revision: Not applicable.
- Codebase inspected at: `4e76979` (baseline), `bcbfe96` (logging and JWT configuration).
- Related PRDs/SDDs: [Standards](0001-project-standards.md), [Account access](0002-account-access.md), [Shared list queries](0009-shared-list-queries.md).

## Context and constraints

This document defines the target API composition, authentication, errors, logging, and deployment prerequisites.
Story SDDs define their own routes and business behavior.
The [review register](../specification-review.md#technical-design) records the confirmed choices and current-code evidence.
Target contracts below do not claim that the current application implements them.

The target uses one API instance, PostgreSQL, EF Core, Identity, and JWT.
It uses account-wide security stamps, not separate logical-session records, `sid`, or an external session cache.
The [account access SDD](0002-account-access.md#v01-recovery-delivery) owns v0.1 recovery email. No reset-page UI forms part of this API work.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Compose services through extension methods. | The entry point stays short. | Existing composition and SDD 0001. |
| Keep bearer authentication and named role policies. | Account state controls access validity. Existing role claims change only after login or renewal. | TECH-01; ROLE-02. |
| Use one Problem Details contract for all error paths. | Clients retain meaningful statuses without different public error envelopes. | TECH-10. |
| Mask named structured fields in Production console logs. | Framework logs stay available. The formatter does not mask values inside raw text. | Revised TECH-11; see [Request logging](#request-logging). |
| Keep the fixed-window auth limiter. | Shared client IP addresses share ten requests per minute, with no queue. | TECH-13. |
| Keep one API instance with persistent keys and trusted proxy handling. | Local rate-limit state does not provide a global multi-instance limit. | TECH-13. |
| Keep startup migrations and seed roles only. | The first successful registration receives Admin; no account or password is seeded. | Explicit user bootstrap decision, 2026-12-29; [account access](0002-account-access.md). Supersedes only TECH-14 seed-password policy. |
| Defer provider, real Identity, and full HTTP verification. | Existing tests do not establish the target contracts. | [SDD 0014](0014-integration-test-policy.md#api-infrastructure). |

## Components and data

- `AddData()` registers PostgreSQL and Identity stores.
- `AddBusiness()` registers scoped feature services and binds configuration.
- API extension methods register authentication, named policies, rate limiting, controllers, OpenAPI, and development tools.
- Startup continues to apply database migrations before requests reach controllers.
- Trusted proxy processing must establish the client IP and scheme before IP-based rate limiting uses them.
- Exception handling, automatic validation, bearer events, authorization, and rate-limit rejection share the public error contract.
- Development Swagger and static test tools remain conditional. Their existence does not establish implemented external-provider login.

### Configuration and key protection

Credential lifetimes require positive integers and usable expiry dates at startup, as specified in [account access](0002-account-access.md).
Register `JwtSettings` through DI options with `ValidateOnStart`. Token issuance and bearer setup use the same `IOptions<JwtSettings>`.
Semantic validation checks final values after all `Configure` and `PostConfigure` callbacks.
Absent overrides retain the configured defaults. Date arithmetic defines the usable range; no policy cap applies.
Binding and validation errors identify the setting and failure category. They contain no raw inputs or original binding exceptions.
Startup requires at least 32 UTF-8 bytes of signing material for HS256 in all environments.
Only the development-key marker guard depends on the environment: reject the marker outside Development.
The removed session-count option must not remain as a validated setting.
JWT signing material must come from protected configuration, not documentation or logs.
DataProtection keys must survive API restarts. Access to signing and DataProtection keys must be restricted.
HTTPS and trusted proxy configuration are deployment prerequisites, not verified production facts.
No specific production proxy addresses, key-store paths, or credentials are selected here.

## Contracts and access control

### Authentication and role policies

JWT validation retains issuer, audience, lifetime, signing-key, and HMAC-SHA256 checks.
Both `appsettings.json` and `appsettings.Development.json` set the default JWT issuer and audience to `unrolld`.
Inbound claim mapping remains disabled. Clock skew remains zero.
The bearer validator requires `sub` and `stamp` and compares the stamp with committed account state.
A stale stamp must fail authentication after the terminating operation completes.
Ban and deletion restrictions must also prevent subsequent authentication while applicable.
Requests already executing are not cancelled.

[Account access](0002-account-access.md) defines logout, replay, password changes, and renewal.
[Moderation](0008-user-moderation.md) and [deletion](0007-user-deletion.md) define independent restrictions.
[Standards](0001-project-standards.md#account-write-coordination) defines shared concurrency requirements.
No lagging cache or replica may weaken the next-authentication boundary.

| Policy | Accepted roles |
|---|---|
| `RequireAdmin` | `Admin`. |
| `RequireModerator` | `Admin`, `Moderator`. |
| `RequireUser` | `Admin`, `Moderator`, `User`. |

Policies retain additive role semantics. They do not update claims inside already-issued JWTs.
Feature services must enforce actor-sensitive rules when an endpoint policy alone cannot enforce them.

### Auth rate limit

The named `auth` policy permits ten requests per one-minute fixed window for each remote IP address.
There is no queue. Rejection returns HTTP 429 through the common error contract.
The existing missing-address partition is `unknown`.
Only configured trusted proxies may supply forwarded client addresses or schemes.
Untrusted forwarded values must not bypass the client-IP limit.
No global multi-instance rate limit is specified.
This HTTP throttle is not a session-count limit.

### Errors and validation

| Failure | HTTP status |
|---|---|
| Invalid model, enum, text, password, or business input. | 400. |
| Missing or invalid authentication. | 401. |
| Forbidden operation or protected ordinary-directory input. | 403. |
| Missing resource. | 404. |
| Expected state conflict or exhausted bounded concurrency retry. | 409. |
| Auth rate limit. | 429. |
| Unexpected failure. | 500 with a safe generic message. |

All error responses use an explicit Problem Details body and `application/problem+json`.
The RFC 9457 body includes `status`, `title`, `type`, `instance`, and the `traceId` extension.
The `title` contains the HTTP status reason phrase. Safe operation-specific explanations use `detail`.
Unexpected server failures use a generic detail. They do not expose the exception message.
The `instance` contains the request path, including its path base, without query parameters.
An empty request path uses `/`.
Validation uses the standard ASP.NET `ValidationProblemDetails` type.
Its `errors` member maps field names to arrays of safe messages.
General business and password-policy errors use the `request` key.
Model-binding errors keep known field names and sanitize their messages.
Unknown model-binding keys map to `request`. No validation response echoes secret values.
The HTTP status and body status must agree.
Every 401 response includes a `WWW-Authenticate` challenge that applies to the target operation.
The shared Problem Details factory supplies `Bearer` when no challenge exists.
It preserves an existing nonempty challenge. Other statuses receive no default challenge.
This rule covers exception middleware, controller results, status-code pages, and bearer challenges.
A started response retains its original headers and exception behavior.
Error paths include automatic model validation, binding failures, bearer challenges, forbidden responses, controller errors, rate-limit rejection, and middleware exceptions.
HTTP routing errors also follow this contract where the application produces them.
No response exposes stack traces, SQL details, credentials, tokens, or internal exception messages.
Recovery failures must also preserve the account-existence privacy requirement in AUTH-06.

Invalid enums, NUL text, and overlong mapped fields fail before persistence.
[Shared lists](0009-shared-list-queries.md) and story SDDs define field-specific limits and unchanged valid-input semantics.

### Request logging

The runtime environment selects the logging settings independently of the build configuration.
`appsettings.json` sets the default level to `Information`. `appsettings.Development.json` overrides it to `Debug` in Development.
Category-specific levels still apply.

In Production, `AddProductionConsoleLogging` replaces the default providers with the console provider and selects the `redacting-json` formatter.
The formatter keeps application and framework categories. It masks fields in the rendered message, structured state, and structured scopes when scopes are enabled.

| Structured field | Production output |
|---|---|
| Known password and token names, such as `CurrentPassword`, `NewPassword`, `Token`, and `RefreshToken`. | `[REDACTED]`. Names match without regard to case. |
| Extra names in `Logging:Console:FormatterOptions:AdditionalSecretProperties`. | `[REDACTED]`. These names also match without regard to case. |
| String fields with names that end in `Email` or `EmailAddress`. | The first character and domain remain, for example `m***@example.com`. For a one-character local part, the formatter hides that character. An invalid address becomes `[REDACTED]`. |

The formatter does not scan raw URLs, request or response bodies, header text, or exception text for secrets.
The request middleware still logs raw paths and queries at `Information`. At `Debug`, it can also log selected headers and bodies.
The middleware masks complete sensitive values in valid JSON bodies before logging them.
It matches decoded property names without regard to case, including `CurrentPassword`, `NewPassword`, and `Token`.
It processes nested objects and arrays with bounded parsing.
For requests declared as JSON, parser rejection logs only `[JSON body omitted]` for the body.
`HasJsonContentType` identifies JSON requests. Non-JSON requests and responses retain the existing fallback.
`SkipBodyLogging` still suppresses reset bodies. Full diagnostic exception messages and stacks remain unchanged.
The middleware still buffers responses unless body logging is excluded. The formatter does not change HTTP request processing.
The [disabled-email fallback](0002-account-access.md#configuration-and-logs) exempts only its named event's `Token` field from masking.
The formatter still masks its `Email` field and structured scopes. Recovery email mode does not use the fallback.

[IMP-16](https://todo.laufin.xyz/tasks/270) is closed as superseded. The former metadata-only HTTP logging design no longer applies.
DEC-04 and [account access](0002-account-access.md) require password and recovery credential secrecy except for that fallback. Formatter coverage does not prove secrecy.
The formatter does not protect proxy, analytics, or other output paths. Development and Staging do not use it.
A role-change audit remains separate from HTTP logging under [role administration](0003-role-administration.md).
Deletion privacy still applies to retained audit attribution. This design sets no log or backup retention period.

### Current implementation evidence

- Bearer events load the account and compare its security stamp. They do not independently check ban or deletion state.
- JWT options fail startup for invalid lifetimes or fewer than 32 UTF-8 signing-key bytes. The development-key marker is rejected outside Development. These checks do not establish key entropy or protected storage.
- The configured limiter already permits ten requests per minute per IP, without a queue.
- Limiter rejection, bearer events, controller errors, and middleware use the shared Problem Details contract.
- The shared factory separates category titles from safe details and supplies the request-path instance.
- Model validation, business validation, and password-policy failures use object-shaped validation errors.
- Source inspection does not establish trusted proxy configuration or DataProtection key persistence.

These are implementation gaps or verification limits, not accepted exceptions to the target.

## Migration and rollout

Clients must read operation-specific explanations from `detail` instead of `title`.
Password-policy clients must read `errors.request` instead of a top-level error array.
These changes preserve meaningful HTTP statuses and require no database migration.
Assess separate client changes for typed directory contracts and bodyless account-wide logout.
Existing clients must not assume that logout preserves access on another device.
No migration to logical-session bindings or `sid` is required.
Other schema or credential incompatibilities still need assessment.

Keep startup migrations and seed only Admin, Moderator, and User roles.
The first successful registration receives Admin; all later registrations receive User.
Register the intended initial Admin before public access. No bootstrap account, password, or configuration exists.
[Account access](0002-account-access.md) defines atomic assignment and concurrent registration.
The unreleased seed baseline needs no existing-database conversion. Initialized development databases need recreation.

Before release, verify single-instance operation, HTTPS, trusted proxy handling, protected JWT keys, and DataProtection key persistence.
These are planned checks. This documentation change performs no production inspection, password change, migration, or deployment.
Verify recovery email with isolated test resources before release. Live Brevo setup requires separate authorization.

## Requirements coverage and verification

No standalone business PRD applies to this shared technical topic.
See [SDD 0014](0014-integration-test-policy.md#api-infrastructure) for deferred checks.
Retain the separate deployment checks in [Migration and rollout](#migration-and-rollout).

### Sources

- [Entry point](../../src/Unrolld.Api/Program.cs) and [pipeline extensions](../../src/Unrolld.Api/Extensions/WebApplicationExtensions.cs).
- [Authentication](../../src/Unrolld.Api/Extensions/AuthenticationExtensions.cs) and [policies](../../src/Unrolld.Api/Extensions/AuthorizationExtensions.cs).
- [Bearer events](../../src/Unrolld.Api/Auth/ProblemDetailsJwtBearerEvents.cs) and [rate limit](../../src/Unrolld.Api/Extensions/RateLimitingExtensions.cs).
- [Exception middleware](../../src/Unrolld.Api/Middleware/ExceptionHandlingMiddleware.cs) and [error helper](../../src/Unrolld.Api/Helpers/ProblemDetailsHelper.cs).
- [Request logging](../../src/Unrolld.Api/Middleware/RequestLoggingMiddleware.cs) and [password reset sender](../../src/Unrolld.Business/Services/ConsolePasswordResetTokenSender.cs).
- [Production console setup](../../src/Unrolld.Api/Extensions/ProductionLoggingExtensions.cs), [formatter](../../src/Unrolld.Api/Logging/RedactingConsoleFormatter.cs), and [formatter tests](../../tests/Unrolld.Api.Tests/Logging/RedactingConsoleFormatterTests.cs).
- [Exception tests](../../tests/Unrolld.Api.Tests/Middleware/ExceptionHandlingMiddlewareTests.cs), [logging tests](../../tests/Unrolld.Api.Tests/Middleware/RequestLoggingMiddlewareTests.cs), and [auth-context tests](../../tests/Unrolld.Api.Tests/Auth/AuthContextTests.cs).

These references identify existing code and tests, not successful execution of the planned checks.
The previous audit recorded an OpenAPI dependency update. It was not a fresh dependency-security scan.

## Open questions and risks

- REVIEW-01 has not approved this exact document revision.
- Raw HTTP data and exception text can still contain credentials. The Production formatter covers only named structured fields.
- Existing error paths, proxy handling, and key persistence do not establish the target HTTP or deployment guarantees.
- Character-count validation alone does not establish signing-key entropy or safe operational handling.
- Public registration before the intended initial Admin registers can give another registrant Admin access.
- Planned PostgreSQL, real Identity, complete HTTP, and deployment checks remain distinct from existing unit-test evidence.

## Implementation sequence

1. Implement the shared account-state coordination and access checks from the feature SDDs.
2. Standardize every application error path on explicit Problem Details responses.
3. Verify password and recovery credential secrecy separately from the Production formatter.
4. Validate credential options at startup without restoring the removed count setting.
5. Configure trusted proxy handling, HTTPS, protected signing material, and persistent DataProtection keys.
6. Preserve startup migrations, role-only seeds, and initial Admin registration before public access.
7. Verify the recovery log fallback and unchanged Production masking under task #32.
