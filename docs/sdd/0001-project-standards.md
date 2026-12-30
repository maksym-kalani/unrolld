# Project standards — SDD 0001

- Feature: `project-standards`
- Status: Approved baseline and account ID revisions; logging revision in draft.
- Approved visible account ID revision: Draft Git blob `d41b5db76addd052c36540dedb43ed03ec73fcdc`, approved by the user.
- Approved internal account ID revision: Draft Git blob `64eaa33fc12d006c0f329661a4ca914b44085b1f`, approved by the user.
- Approved baseline: Draft Git blob `83aee239da0c49a1772710e65b4d3bd21c78a984`, approved by the user under REVIEW-01.
- PRD: Not applicable. This document defines shared technical standards, not a business story.
- PRD source revision: Not applicable.
- Codebase inspected at: `4e76979` (baseline), `bcbfe96` (logging), `a5ae178` (internal account IDs).
- Related PRDs/SDDs: [Shared list queries](0009-shared-list-queries.md), [API infrastructure](0010-api-infrastructure.md).

## Context and constraints

This document holds the project's shared engineering conventions.
The conventions came from the existing project rules.
This document does not approve new business behavior.
Some current methods do not meet every convention. The risks section records known differences.
Confirmed target changes follow the [review register](../specification-review.md#confirmed-answers).
The selected technical choices do not approve this exact document revision.

### Project terms

| Technical name | Meaning |
|---|---|
| PRD | Requirements for one business user story. |
| SDD | Technical design for a user story or shared technical topic. |
| API | The HTTP interface of the application. |
| DTO | A request or response data type, separate from a stored entity. |
| EF Core | The database access library that the services use. |
| Identity | The account, password, and role components from ASP.NET Core. |
| JWT | A signed access token with account and role claims. |
| refresh token | A secret that permits session renewal. |
| security stamp | An account value that permits the server to reject older access tokens. |
| middleware | A component in the HTTP request pipeline. |
| pagination | Selection of one result page and its count data. |

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Keep three project layers. | The dependency chain separates data, business logic, and HTTP behavior. | Existing solution structure. |
| Use EF Core directly in services. | This avoids a repository wrapper. It also binds services to EF Core. | Existing service convention. |
| Use explicit mappers. | Field mapping stays visible. Each change can require mapper changes. | Existing mapper convention. |
| Use typed business exceptions. | HTTP middleware owns status conversion. | Existing error convention. |
| Use named role policies. | Endpoint access stays separate from role storage. | Existing authorization convention. |
| Keep account-wide stamps without logical-session records. | Logout ends access everywhere. No count cap, `sid`, or session cache applies. | TECH-01; TECH-02; AUTH-09. |
| Coordinate conflicting account writes with EF Core optimistic concurrency and bounded retries. | Per-account versions differ from security stamps. Cross-account Admin protection needs shared coordination. | TECH-04. |
| Commit each business operation atomically. | Partial account, role, or credential changes must not become successful results. | TECH-15. |
| Use common Problem Details errors and mask named fields in Production console logs. | Clients keep meaningful statuses. The formatter does not mask raw text. | TECH-10; revised TECH-11. |
| Separate unit and integration verification. | Integration tests cover implemented HTTP and database behavior. Missing product contracts remain outside coverage. | [Integration test policy](0014-integration-test-policy.md). |

## Components and data

### Solution structure

```text
Unrolld.Data <- Unrolld.Business <- Unrolld.Api
```

- `Unrolld.Data` owns entities, EF configuration, migrations, and `AppDbContext`. It contains no business logic.
- `Unrolld.Business` owns services, interfaces, DTOs, mappers, exceptions, constants, and configuration types.
- `Unrolld.Api` owns controllers, pipeline helpers, middleware, and HTTP constants.
- Dependencies follow the chain above. Reverse references are not permitted.
- Services use `AppDbContext` directly. The project has no repository or unit-of-work wrapper.
- Use EF Core LINQ for queries. Use tracked entities and `SaveChangesAsync` for writes. Do not add handwritten SQL unless the user approves an exception in the feature SDD.

### Dependency injection

- Each layer has a `ServiceCollectionExtensions` class. The data and business methods are `AddData()` and `AddBusiness()`.
- `Program.cs` composes the application with extension methods. It does not contain business logic or inline middleware.
- Business services use scoped lifetimes. API setup uses extension methods with `Add*` and `Use*` names.

### Extensions and helpers

- Put extension method classes in `Extensions`. Keep their private implementation code with them.
- Put reusable static utilities that do not define extension methods in `Helpers`.
- Keep mappers, constants, and EF entity configurations in their dedicated folders.
- Use C# 14 `extension(Type x)` blocks to group extensions for external types. Use classic `this` methods for single-purpose extensions and entity mappers.

### Entities and persistence

- Entities belong in `Data/Entities/`. They hold data and simple computed properties.
- Entity configuration belongs in separate `IEntityTypeConfiguration<T>` classes under `Data/Configurations/`.
- `ApplyConfigurationsFromAssembly(...)` loads those classes. `OnModelCreating` does not hold inline entity configuration or seed data.
- Seed rows belong in EF migrations. `Up` inserts them; `Down` removes them.
- Enums use strings with a maximum length. `RevokeReason` is an existing example.
- Entity keys use database-generated PostgreSQL `bigint` identity columns and C# `long`, including Identity users, roles, and claims.
- [Numeric entity identifiers](0038-numeric-entity-identifiers.md) defines the shared key contract and new-database baseline.
- Atomic multi-step writes use database transactions. The risks section identifies current exceptions.
- Account and credential writes follow the coordination requirements below. Catalog writes retain their separate overwrite contract.

### Account-write coordination

Conflicting account operations must participate in EF Core optimistic concurrency checks with bounded retries.
The account concurrency version is not the security stamp.
A successful retry must reload state and repeat eligibility and authorization checks before writing.
Retry exhaustion produces a defined conflict without internal database details.
No handwritten-SQL exception is approved.

The participating paths include login, failed-password updates, renewal, logout, replay, password changes, recovery, role assignment, bans, lifts, and deletion.
Related account, role, audit, and credential writes must commit atomically within their business operation.
Registration must check its selected membership and enforce normalized email uniqueness under concurrent requests.
The explicit user bootstrap decision of 2026-12-29 replaces only the TECH-14 seed-password policy.
Seed roles only. The first successful registration receives Admin; later registrations receive User.
Coordinate registration with a tracked Admin role concurrency-stamp write inside its transaction before checking all users.
Any existing account, including deleted or disabled accounts without a current Admin, prevents automatic elevation.
The explicit user registration simplification decision of 2026-12-29 selects one attempt without automatic retries.
Map a pre-commit EF concurrency failure to the existing safe 409. The client can submit a new request.
Keep commit outside that catch. Account, membership, and credentials must commit together.
The account-access design uses ordinary transactions for logout, replay termination, rotation, password change, and reset.
It does not implement the broader ordering or retry policy for operations that overlap.
See [account access](0002-account-access.md#account-concurrency-and-atomic-writes).
[User deletion](0007-user-deletion.md#deletion-inventory-and-invariants) keeps the original account ID and internal references in retained resources and histories.
Remove all other account PII. Prevent replacement username collisions.
Keep original account IDs in authorized responses, filters, and exports after deletion.
Where a contract includes a username, use the stored `deleted-user-<8 random characters>` replacement.
Do not expose former profile details or grant new access.

[User deletion](0007-user-deletion.md#shared-account-write-coordination) forbids deletion of any account with Admin membership.
It uses one atomic attempt. Task #41 excludes automatic retries and stronger ordering across overlapping deletion and account requests.

An operation that terminates access must commit stamp changes and refresh revocation before reporting completion.
Replay detection must commit termination before returning its authentication failure.
Throwing inside a transaction must not roll back that required termination.
Post-commit cleanup failure must not withhold credentials from an already committed successful rotation.
Requests authenticated after termination completes must fail. Already executing requests are not cancelled.

These requirements do not introduce a session table, `sid`, external session cache, or session-count limit.

### Configuration

- Options classes belong in `Business/Configuration/`. Each class has a `SectionName` constant and uses `IOptions<T>`.
- `JwtSettings` is the current example.
- Tools belong in the local .NET tool manifest or `devenv.nix`. Global .NET tool installation is not permitted.

## Contracts and access control

### Controllers

- Controllers use `[ApiController]` and plural kebab-case routes, such as `api/game-systems`.
- Primary constructors inject service interfaces. Controller actions call services and select HTTP results.
- Controllers do not catch business exceptions. The exception middleware converts them to HTTP errors.
- Named policies control role access. Anonymous auth actions use `[AllowAnonymous]`.
- List actions use typed requests based on `PagedRequest` and return `PagedResponse<T>`.
- Sorting uses an allowed-field map. Client strings must not become unchecked sort expressions.
- Database actions, auth actions, and role assignment accept and forward `CancellationToken`.
- Auth actions use the named auth rate limit.

### Services

- Each service implements its own `I<Name>Service` interface. Service names use `<Name>Service`.
- Primary constructors inject dependencies.
- Use `UserManager<User>.FindByIdAsync` to look up an account by ID. Use EF Core for account lists and filters.
- Build each feature query in the service that owns the operation. If necessary, use a private method in that service. Do not add a separate query class or query layer.
- Use shared pagination for paged reads and the feature mapper for response mapping. `CampaignService` history and session reads follow this pattern.
- Business failures use typed exceptions. Normal absent-result cases can return null or false where the contract defines that behavior.
- Structured operation messages use placeholders, not string interpolation. Do not add passwords or tokens to operation messages except for the [disabled-email recovery fallback](0002-account-access.md#configuration-and-logs).
- Auth and role assignment log starts at Debug and completed outcomes at Information. These messages contain only operation names and outcomes, not request values or account details. Recovery uses the same accepted outcome for eligible and ineligible accounts. Exception middleware retains failure diagnostics.
- Pass cancellation to supported EF operations. Check cancellation before Identity writes that have no token parameter. Keep the existing registration, login, password-change, reset, and role-assignment transactions. Check cancellation before successful multi-write commits. After a failed-password check counts an attempt, commit that accounting with `CancellationToken.None` before returning the authentication error.
- [API infrastructure](0010-api-infrastructure.md#request-logging) defines HTTP logging and Production console masking. Administrative audit remains separate.
- Follow the code comment and interface documentation rules in `AGENTS.md`.
- Transactions cover writes that must succeed together. Password change, refresh rotation, bans, and account deletion have transaction code.

### Models and mapping

- Use classes, not C# `record` types, for DTOs. Put one type per file in `Business/Models/<Feature>/`.
- Request names use `<Verb><Feature>Request`; response names use `<Feature>Response`.
- Entities and DTOs remain separate. Mapper classes belong in `Business/Mappers/`.
- Services call `.ToResponse()` or `.ToEntity()`. Controllers do not map entities.
- `UserMapper.ToEntity` constructs registration accounts. `GameMapper.ToEntity` and `ApplyContent` copy catalog create and replacement content. `GameLinkMapper.ToEntity` constructs new links. The service retains EF link tracking; replacement preserves game identity, tags, pictures, and creation time.
- AutoMapper and Mapster are not project conventions.
- Requests use DataAnnotations. Field length rules must match storage limits.
- Invalid enums, NUL text, and overlong mapped values must fail before persistence. Valid-input casing and spacing remain unchanged.

### Errors

- Business exception types belong in `Business/Exceptions/`.
- HTTP middleware maps authentication, authorization, missing-resource, conflict, validation, and unexpected failures.
- User-facing messages use `StringConstants`, grouped by feature. Parameterized messages use `string.Format` placeholders.
- Unexpected errors do not expose exception details to the client.
- Every application error path must use explicit Problem Details, a meaningful HTTP status, and `traceId`, without internal details.
- [API infrastructure](0010-api-infrastructure.md#errors-and-validation) owns the shared envelope and content-type contract.
- Use standard `ProblemDetails` and `ValidationProblemDetails` types with `application/problem+json`.
- Keep category titles separate from safe details. Use one field-to-message-array shape for validation errors.

### Security

- JWT access tokens use HMAC-SHA256, explicit algorithm validation, disabled inbound mapping, and zero clock skew.
- Startup requires at least 32 UTF-8 bytes of signing material in all environments. Non-Development environments also reject the development-key marker.
- Startup validates positive JWT lifetimes and usable expiry dates before the API accepts requests.
- Token validation compares the account's current security stamp with its token claim.
- Refresh secrets use 64 random bytes. Storage holds a SHA-256 hash, not the raw secret.
- Rotation, expiry, and account-wide termination follow [account access](0002-account-access.md).
- No active-refresh-token or concurrent-login count limit applies. Count-based rejection and eviction must be removed.
- The recognized roles are `Admin`, `Moderator`, and `User`.
- Endpoint policies control role access. Moderation also checks the target's role rank.
- Identity configuration owns password strength and failed-sign-in lockout settings.
- Production console masking covers named structured fields, not raw HTTP data or exception text. [API infrastructure](0010-api-infrastructure.md#request-logging) lists the limits.
- DEC-04 and [account access](0002-account-access.md) retain separate password and recovery credential secrecy requirements.
- Production `appsettings.json` holds empty secret fields. Development values do not belong in new documentation.

### Naming

- Namespaces follow their project and feature folders. Existing controllers and middleware use `Unrolld.Controllers` and `Unrolld.Middleware`.
- Use file-scoped namespaces. Put `using` directives before the namespace.
- Interfaces start with `I`. Async method names end with `Async`.
- Reuse established entity and relationship terms in identifiers, parameters, DTOs, API contracts, persistence, and documentation. Do not add aliases or synonyms for the same concept.
- Use contextual role names, such as author, recipient, uploader, actor, target, and owner, when they clarify participation. These roles do not need a generic user name or a uniform suffix.
- Existing boolean and nullable service results distinguish normal absence from business failures.

## Migration and rollout

This documentation change adds no application code or database migration.
The application continues to apply migrations during startup.
Seed only Admin, Moderator, and User roles. No account or password is seeded.
Register the intended initial Admin before public access.
The unreleased seed migration changes without an existing-database conversion or data-delete migration.
Initialized development databases need recreation. No live database action is authorized.
No separate bootstrap credential, deployment migration step, or automatic password-change gate is selected.
Other seed changes remain in migrations rather than `HasData(...)` calls.

Assess schema changes, duplicate normalized emails, credential incompatibilities, and existing restriction state before feature rollout.
No logical-session or `sid` migration applies. Other migration assessments remain required.
No feature in this document authorizes a production data change.

## Requirements coverage and verification

No standalone PRD applies to these technical conventions.
Story SDDs own their business-criterion coverage.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| Not applicable: layer boundaries. | Components and data. | Check project references and the solution build. |
| Not applicable: mapping and validation. | Contracts and access control. | Check mapper and request tests. Compare length rules with storage. |
| Not applicable: access and errors. | Contracts and access control. | Check policy, auth-context, and exception middleware tests. |
| Not applicable: persistence behavior. | Account-write coordination. | Deferred. See [integration test policy](0014-integration-test-policy.md#account-access). |
| Not applicable: key and deployment prerequisites. | Migration and rollout. | Verify persistent DataProtection keys, protected JWT keys, HTTPS, trusted proxies, and initial Admin registration before public access. |

### Test conventions

[SDD 0013](0013-unit-test-policy.md) is the only standard for unit tests in the solution.
[SDD 0014](0014-integration-test-policy.md) defines integration test rules and remaining coverage.
Keep integration tests in `Unrolld.IntegrationTests`. Do not add infrastructure or HTTP scenarios to the unit projects.

### Sources

- [API composition](../../src/Unrolld.Api/Program.cs).
- [Business registration](../../src/Unrolld.Business/Extensions/ServiceCollectionExtensions.cs).
- [Data registration](../../src/Unrolld.Data/Extensions/ServiceCollectionExtensions.cs).
- [Database context](../../src/Unrolld.Data/AppDbContext.cs).
- [Business tests](../../tests/Unrolld.Business.Tests/Unrolld.Business.Tests.csproj).
- [API tests](../../tests/Unrolld.Api.Tests/Unrolld.Api.Tests.csproj).

## Open questions and risks

- Auth and role cancellation, explicit response and registration/catalog mapping, and safe operation logs have implementations. `AuthResponseMapper` uses the exact issued JWT expiry. Storage-aligned request validation is an existing baseline; this change does not alter it.
- Cancellation cannot interrupt Identity calls that have no token parameter. Existing transactions prevent partial successful writes. Counted failed-password accounting commits without request cancellation.
- Password change and reset use separate single-attempt transactions. Stronger cross-request ordering remains deferred.
- Signing-key byte length does not establish entropy or protected storage.
- Valid JSON body masking includes `currentPassword`, `newPassword`, and reset tokens. Parser-rejected JSON requests log only a constant body marker. Non-JSON requests and responses retain the regex fallback. Production console masking does not inspect request body strings.
- The validator rejects a JWT with an old security stamp. It does not stop a request that is already running.
- See [account access](0002-account-access.md#jwt-validation), [role assignment](0003-role-administration.md#existing-and-new-credentials), and [user deletion](0007-user-deletion.md#refresh-tokens-and-access-limits) for the source findings and remaining test gaps.
- Confirmed decisions now define target corrections. Existing differences remain implementation work, not accepted standards exceptions.
- All conflicting account writes need coordination. Per-account concurrency alone cannot prove cross-account Admin protection.
- No standards question remains open. The account access SDD owns the recovery transport and its narrow log fallback.

## Implementation sequence

1. Add shared EF Core account concurrency state and bounded retry handling without handwritten SQL.
2. Add cross-account coordination for the last working Admin safeguard.
3. Apply the shared protocol to every conflicting account path and atomic business operation.
4. Align auth cancellation, explicit mapping, field validation, and safe structured operation logging with these standards.
5. Implement the common error contract. Verify the separate account credential secrecy requirements.
6. Preserve startup migrations and the selected seed policy during schema rollout.

This document sets engineering standards. It does not implement them.
