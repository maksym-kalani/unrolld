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
| Use ordinary single-attempt account transactions. | Native Identity protections and database constraints remain. Stronger account interleaving guarantees are deferred at at most 100 users. | Current user-approved transactions-only revision. |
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
- Business services use scoped lifetimes. API setup uses static helper classes with `Add*` and `Use*` methods.
- C# 14 `extension(Type x)` blocks group extensions for external types.
- Single-purpose helpers and entity mappers can use classic `this` extension methods.

### Entities and persistence

- Entities belong in `Data/Entities/`. They hold data and simple computed properties.
- Entity configuration belongs in separate `IEntityTypeConfiguration<T>` classes under `Data/Configurations/`.
- `ApplyConfigurationsFromAssembly(...)` loads those classes. `OnModelCreating` does not hold inline entity configuration or seed data.
- Seed rows belong in EF migrations. `Up` inserts them; `Down` removes them.
- Enums use strings with a maximum length. `RevokeReason` is an existing example.
- Domain entities use service-generated `Guid` keys. Identity accounts and roles use string keys.
- Atomic multi-step writes use database transactions. The risks section identifies current exceptions.
- Account and credential writes follow the coordination requirements below. Catalog writes retain their separate overwrite contract.

### Account-write coordination

Use explicit ordinary transactions at the account business-operation level. Execute each operation once.
Keep native Identity `ConcurrencyStamp`, checked direct Identity results, and existing database constraints.
Do not add a shared coordinator, custom account revision, unit-of-work wrapper, lock, CAS, or Serializable isolation.
Native conflicts fail safely without automatic operation replay. No synthetic actor write is required.
Current actor and target authorization, deletion, ban, lockout, and bearer-stamp checks remain mandatory.
Stronger account-write interleaving, concurrent failed-password accounting, and parallel same-refresh single-use guarantees are deferred.
Catalog `DeletedAt` and review `xmin` concurrency checks remain unchanged.
No handwritten-SQL exception is approved.

Transactions cover related writes in registration, login, renewal, revocation, password changes, reset, role assignment, bans, lifts, and deletion.
Recovery lookup is read-only. Notification occurs outside database transactions.
Related account, role, audit, and credential writes must commit atomically within their business operation.
Registration must check default-role assignment and enforce normalized email uniqueness under concurrent requests.
[User deletion](0007-user-deletion.md#deletion-inventory-and-invariants) keeps the original account ID and internal references in retained resources and histories.
Remove all other account PII. Prevent replacement username collisions.
Keep original account IDs in authorized responses, filters, and exports after deletion.
Where a contract includes a username, use the stored `deleted-user-<8 random characters>` replacement.
Do not expose former profile details or grant new access.

Admin self-deletion is deferred; every Admin membership currently receives HTTP 403 without persisted changes.
No cross-account working-Admin runtime guarantee applies while all Admin deletion is forbidden.
Keep both `AdminAvailability` and `WriteRevision` out of runtime. Preserve their historical migrations.
[User deletion](0007-user-deletion.md) owns this narrow policy revision, approved on 2026-12-21.

An operation that terminates access must commit stamp changes and refresh revocation before reporting completion.
Replay detection must commit termination before returning its authentication failure.
Throwing inside a transaction must not roll back that required termination.
Post-commit cleanup failure must not withhold credentials from an already committed successful rotation.
A post-COMMIT exception keeps its original identity. No operation receives an automatic retry.
Legitimate failed-password counters and lockout writes commit before intentional authentication failure.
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
- Database actions accept `CancellationToken` under the convention. Auth actions currently differ.
- Auth actions use the named auth rate limit.

### Services

- Each service implements its own `I<Name>Service` interface. Service names use `<Name>Service`.
- Primary constructors inject dependencies.
- Use `UserManager<AppUser>.FindByIdAsync` to look up an account by ID. Use EF Core for account lists and filters.
- Business failures use typed exceptions. Normal absent-result cases can return null or false where the contract defines that behavior.
- Structured operation messages use placeholders, not string interpolation. Do not add passwords or tokens to operation messages.
- [API infrastructure](0010-api-infrastructure.md#request-logging) defines HTTP logging and Production console masking. Administrative audit remains separate.
- Follow the code comment and interface documentation rules in `AGENTS.md`.
- Transactions cover writes that must succeed together. Password change, refresh rotation, bans, and account deletion have transaction code.

### Models and mapping

- Use classes, not C# `record` types, for DTOs. Put one type per file in `Business/Models/<Feature>/`.
- Request names use `<Verb><Feature>Request`; response names use `<Feature>Response`.
- Entities and DTOs remain separate. Mapper classes belong in `Business/Mappers/`.
- Services call `.ToResponse()` or `.ToEntity()`. Controllers do not map entities.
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
- Current framework and helper response paths do not yet meet this target.

### Security

- JWT access tokens use HMAC-SHA256, explicit algorithm validation, disabled inbound mapping, and zero clock skew.
- Production startup checks the key's character count and rejects the development-key marker.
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
- Existing boolean and nullable service results distinguish normal absence from business failures.

## Migration and rollout

This documentation change adds no application code or database migration.
The application continues to apply migrations during startup.
Keep the existing privileged seed unchanged under TECH-14.
At the first production launch, manually change the seeded Admin password once.
Each fresh production database recreates the seed and needs its own first-launch password change.
The known seed remains a risk until that change completes.
No separate bootstrap, deployment migration step, or automatic password-change gate is selected.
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
| Not applicable: key and deployment prerequisites. | Migration and rollout. | Verify persistent DataProtection keys, protected JWT keys, HTTPS, trusted proxies, and the first-launch password-change checklist. |

### Test conventions

[SDD 0013](0013-unit-test-policy.md) is the only standard for unit tests in the solution.
[SDD 0014](0014-integration-test-policy.md) defines integration test rules and remaining coverage.
Keep integration tests in `Unrolld.IntegrationTests`. Do not add infrastructure or HTTP scenarios to the unit projects.

### Sources

- [API composition](../../src/Unrolld.Api/Program.cs).
- [Business registration](../../src/Unrolld.Business/ServiceCollectionExtensions.cs).
- [Data registration](../../src/Unrolld.Data/ServiceCollectionExtensions.cs).
- [Database context](../../src/Unrolld.Data/AppDbContext.cs).
- [Business tests](../../tests/Unrolld.Business.Tests/Unrolld.Business.Tests.csproj).
- [API tests](../../tests/Unrolld.Api.Tests/Unrolld.Api.Tests.csproj).

## Open questions and risks

- Auth methods lack cancellation parameters and structured operation logs.
- `AuthResponse` uses inline construction. Some auth request limits do not match storage limits.
- The production key guard counts characters, not UTF-8 bytes.
- Request body masking omits `currentPassword` and `newPassword`. Production console masking does not inspect request body strings.
- The validator rejects a JWT with an old security stamp. It does not stop a request that is already running.
- See [account access](0002-account-access.md#jwt-validation), [role assignment](0003-role-administration.md#existing-and-new-credentials), and [user deletion](0007-user-deletion.md#refresh-tokens-and-access-limits) for the source findings and remaining test gaps.
- Confirmed decisions now define target corrections. Existing differences remain implementation work, not accepted standards exceptions.
- Stronger account interleaving guarantees and shared working-Admin protection remain deferred.
- No standards question remains open. Deferred SMTP details belong to account recovery and do not change these standards.

## Implementation sequence

1. Use explicit ordinary single-attempt transactions for atomic account business operations.
2. Reject every Admin self-deletion with 403, including mixed memberships.
3. Remove custom account coordination while preserving native Identity and unrelated catalog/review protections.
4. Align auth cancellation, explicit mapping, field validation, and safe structured operation logging with these standards.
5. Implement the common error contract. Verify the separate account credential secrecy requirements.
6. Preserve startup migrations and the selected seed policy during schema rollout.

[Vikunja](https://todo.laufin.xyz/projects/7/28) records implementation tasks. This document revision does not implement them.
