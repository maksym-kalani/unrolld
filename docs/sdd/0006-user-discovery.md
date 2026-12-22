# User discovery — SDD 0006

- Feature: `user-discovery`
- Status: Approved baseline and account ID revisions; logging revision in draft.
- Approved account ID filter revision: Draft Git blob `f60f88f67beeb138e50320869448a0fd87b3664a`, approved by the user.
- Approved visible account ID revision: Draft Git blob `d3d415637dd061f2cb97169384c9eadef0bfe9cb`, approved by the user.
- Approved internal account ID revision: Draft Git blob `04b0be7f80f838c53bf2ca644d890025a513f950`, approved by the user.
- Approved baseline: Draft Git blob `cedf5a08fd382390dd8c0e29d8b582ecb4927e6f`, approved by the user under REVIEW-01.
- PRD: [User discovery PRD](../prd/0005-user-discovery.md)
- PRD source revisions: Approved PRD Git blobs `33abe11b657e15dd442ba0b683ee0e193b811e7c` (baseline), `9bbc3190c25b54ad9b08af32d6697642b354515d` (account ID filter).
- Codebase inspected at: `4e76979` (baseline), `a5ae178` (internal account IDs), `51070ea` (account ID filter).
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [Shared list queries](0009-shared-list-queries.md); [API infrastructure](0010-api-infrastructure.md); [User deletion](0007-user-deletion.md); [User moderation](0008-user-moderation.md).

## Context and constraints

This document defines the confirmed target, not continued approval of the current shared directory contract.
The [review register](../specification-review.md#confirmed-answers) supplies the policy answers. Its full answers take precedence over recommendations.
The user approved the question-free PRD and SDD under REVIEW-01. This documentation revision authorizes no implementation or test changes.
Shared list behavior remains in SDD 0009. SDD 0010 owns shared authentication, errors, and HTTP logging.
The account ID filter applies to the existing user list. This change does not implement the separate ordinary and staff contracts.

### Current-code evidence

[UsersController](../../src/Unrolld.Api/Controllers/UsersController.cs), `Query`, exposes `GET /api/users` under `RequireUser`.
[Authorization policies](../../src/Unrolld.Api/Extensions/AuthorizationExtensions.cs) admit Admin, Moderator, and User through that policy.
[UsersService](../../src/Unrolld.Business/Services/UsersService.cs), `QueryAsync`, uses one request type and one response type.
It searches usernames or emails, includes roles, and permits ban and deletion filters for every recognized role.
[UserMapper](../../src/Unrolld.Business/Mappers/UserMapper.cs) returns `Id`, `UserName`, `Email`, `CreatedAt`, `Roles`, `IsBanned`, and `IsDeleted`.
The current service already captures one UTC time for its ban queries and displayed flags.
It does not provide the required ordinary/staff isolation or deleted-identity privacy.
[UserQueryRequest](../../src/Unrolld.Business/Models/Users/UserQueryRequest.cs) does not have an account ID filter.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Separate ordinary and staff typed contracts. | A narrow ordinary DTO prevents accidental private-field serialization. A separate staff action preserves administration capabilities. | DEC-02, DEC-02a, DEC-43; TECH-05. |
| Reject protected ordinary inputs with 403. | Ignoring unknown query properties would permit silent capability attempts. Checks must precede query execution and binding failures. | TECH-05 full answer. |
| Preserve staff username-or-email search. | Username-only search applies to ordinary discovery, not staff discovery. | TECH-05 full answer. |
| Add an exact ID filter to the existing list. | This keeps the paging contract. A detail route would need a different response and error contract. | PRD 0005, AC-12 and AC-13. |
| Return the original ID and replacement username in staff deleted-only results. | Staff can identify the account without seeing former profile details. | PRD 0005, AC-11. |
| Permit non-snapshot lists with deterministic ordering. | Stable tie-breakers support unchanged data, not frozen traversal during writes. | TECH-07. |
| Use PostgreSQL semantics and one response time. | InMemory cannot establish Unicode, null, or UUID behavior. | TECH-08. |

## Components and data

### Target query separation

The ordinary query uses a dedicated request class, response class, mapper, and sort allowlist.
Its result item has exactly `Id`, `UserName`, and `CreatedAt`.
It must not inherit private response fields or serialize empty private-field placeholders.
The ordinary request contains `Search`, `Id`, and shared page/sort controls only.
The query always requires `DeletedAt == null` and searches `UserName` only.
Private fields must not influence ordinary search, filters, totals, projection, or ordering.

The staff query uses a separate typed request and response.
For non-deleted accounts, the staff item includes the seven currently exposed fields.
Staff filters retain `Role`, `IsBanned`, and `IsDeleted`; staff search retains username-or-email matching.
This design does not add unspecified service filters. Any future protected capability requires explicit staff authorization.
Ordinary page controls remain available and are not service filters.

Role navigation is needed only for staff fields and staff role filtering.
[AppUser](../../src/Unrolld.Data/Entities/AppUser.cs) and [AppDbContext](../../src/Unrolld.Data/AppDbContext.cs) currently have no global deletion filter.
Each query must therefore apply its own audience and deletion constraints.

### Account ID filter

Add nullable string `Id` to `UserQueryRequest`. Account IDs are strings, not GUID parameters.
Keep an omitted ID as `null`. Bind supplied values without converting blank text to `null`.
Validate a supplied ID with the existing [ID validation helper](../../src/Unrolld.Business/Helpers/RequestValidationHelper.cs) before the list query.
The helper rejects empty text, whitespace-only text, and NUL. Do not trim, change case, or parse a valid ID.

In `UsersService.QueryAsync`, add an EF Core equality predicate on `AppUser.Id` when the ID is present.
Apply the predicate to the same query as the existing filters before `ToPagedResponseAsync` reads the count and page.
Do not run a separate account lookup. Keep the same projection, sort map, ban evaluation, and result envelope.

### Deleted entries and attribution

Ordinary results and ordinary totals exclude deleted accounts without exception.
Staff default results also exclude deleted accounts. `IsDeleted=true` selects only deleted entries; false selects only non-deleted entries.
No filter combines both states.
[SDD 0007](0007-user-deletion.md#deletion-inventory-and-invariants) keeps `AppUser.Id` and assigns a unique replacement username.
In staff deleted-only results, return that ID and the stored replacement username. Do not return former profile details.
Use the replacement username for search and ordering. Former names and email addresses must not affect matches or totals.
No historic email snapshot is introduced.

### Matching and ban status

Search and role text permit 256 characters and reject NUL.
Whitespace-only values do not filter staff queries. Ordinary whitespace-only search also has no effect.
Other values retain surrounding spaces. Search retains the current lowercase substring algorithm.
Role filtering uses exact equality without trimming, role-name normalization, or a new recognized-role allowlist.
All staff filters combine with AND; staff search combines username and email with OR.

PostgreSQL is authoritative for provider-specific matching and ordering.
Tests must cover Unicode, nulls, and UUIDs without claiming universal equivalence across providers.
Current [active-ban queries](../../src/Unrolld.Business/Services/UserBanQueryExtensions.cs) use this predicate:

```csharp
b.UnbannedAt == null && (b.BannedUntil == null || b.BannedUntil > evaluationTime)
```

Each response captures one `evaluationTime` for ban filters and response flags.
General failed-password lockout does not make `IsBanned` true.
Equality at `BannedUntil` makes the ban inactive.
The mapper must accept evaluated status, not obtain another clock reading.
One evaluation time does not make the separate database reads a snapshot.

### Ordering and pagination

| Contract | Sort allowlist | Default | Tie-breaker |
|---|---|---|---|
| Ordinary | `UserName`, `CreatedAt`. | `UserName` ascending. | `Id` ascending for non-deleted accounts. |
| Staff | `UserName`, `Email`, `CreatedAt`. | `UserName` ascending. | Account `Id` ascending. |

Sort names remain case-insensitive. Both directions are available for each allowed field.
Without `SortBy`, the complete default applies; direction alone does not override it.
The same tie-breaker applies to staff deleted-only results.
Pages start at 1, default to 20 items, and permit sizes 1–100.
The [shared helper](../../src/Unrolld.Business/Services/PagedQueryExtensions.cs) supplies counts, bounds, and the page envelope.
`PagedResponse<T>` retains `Items`, `Page`, `PageSize`, `TotalCount`, `TotalPages`, `HasNextPage`, and `HasPreviousPage`.
Beyond-range pages contain no items and still report the applicable count.
Offset overflow remains a validation failure.
Count and page reads need not share a transaction snapshot.
Concurrent writes can change totals, membership, flags, and later pages. Unchanged data retains stable ordering.
This list tolerance does not weaken account-access checks.

## Contracts and access control

### Directory contract

The target retains `GET /api/users` for the ordinary typed contract.
A distinct staff directory action must use the separate staff types and `RequireModerator` policy.
The staff route name is an implementation detail to record before changing the public API.
It must not select a response type from an untrusted client flag.
Recognized roles can use the ordinary action; only Moderator and Admin can use the staff action.
Neither action grants anonymous access or creates a profile detail API.

### ID query parameter

`GET /api/users?id=<account-id>` uses the existing `RequireUser` policy and returns the existing `PagedResponse<UserResponse>`.
The optional query parameter `id` is an exact match filter. It operates with all other filters, not in place of them.
`GET /api/users` without `id` keeps its current behavior.

| Condition | HTTP result |
|---|---|
| A visible account matches the ID and all other filters. | 200 with the requested page. The total count is one for unchanged data. |
| No visible account matches all filters. | 200 with no items and a total count of zero. |
| The caller supplies `?id=` or whitespace-only ID text. | 400 with the shared Problem Details response. |

This filter does not change current access checks or deleted-account visibility.
The future ordinary directory keeps the `id` filter and still excludes deleted accounts.
This revision adds to the ordinary directory filter list in [SDD 0009](0009-shared-list-queries.md#resource-settings).

### Protected-input gate

Ordinary-User requests must inspect raw query keys and sort intent before model validation discards unknown fields.
The gate recognizes protected capabilities, including `Role`, `IsBanned`, `IsDeleted`, email filtering, and `SortBy=Email`.
Names follow the same case-insensitive handling as query binding and sort lookup.
Presence is sufficient for protected filters, including empty, whitespace, false, repeated, malformed, or otherwise ignored values.
Malformed protected booleans must produce 403 for ordinary Users, not a binding-driven 400.
Other protected role, status, service, or deleted-discovery inputs follow the same gate.
The gate must reject before count or item queries execute.
The typed service boundary must also prevent ordinary queries from accepting staff filters.
A forged staff request cannot silently affect ordinary items or totals.
Authentication and role denial remain separate from ordinary public-input validation.

### Validation, errors, and logs

Permitted inputs reject invalid enum values, NUL text, overlong mapped fields, and unsupported sorts before query execution.
Protected ordinary attempts retain their 403 priority even when the supplied protected value is invalid.

| Condition | Target HTTP result |
|---|---|
| Successful authorized query | 200, audience-specific typed page. |
| Invalid permitted input, unsupported public sort, or offset overflow | 400. |
| Missing or invalid authentication | 401. |
| No recognized role, staff-action denial, or protected ordinary input | 403. |
| Unexpected failure | 500, without internal details. |

TECH-10 requires one explicit Problem Details shape with `traceId`, including validation, authentication, and rate-limit failures.
[API infrastructure](0010-api-infrastructure.md#request-logging) defines the Production formatter under TECH-11.
The formatter does not mask staff email searches inside raw query strings.

## Migration and rollout

This documentation task changes no API, schema, or data.
The account ID filter needs no schema or data migration. It adds one optional query parameter without changing the route or response fields.
The target ordinary contract intentionally removes formerly exposed private fields and capabilities.
Client compatibility work must accompany the future contract split; the old broad ordinary response is not an approved fallback.
Verify staff projections and filters against retained account IDs after deletion.
Startup migrations remain the selected deployment mechanism under TECH-14.

## Requirements coverage and verification

The deferred checks for `US-0005-AC-01` through `US-0005-AC-11` are in [SDD 0014](0014-integration-test-policy.md#account-discovery).
The register records earlier unit-test results. They do not establish the revised target.

### Planned account ID filter checks

Add HTTP and PostgreSQL tests to `Unrolld.IntegrationTests/Users`.

| PRD criterion | Design section | Planned check |
|---|---|---|
| US-0005-AC-12 | [Account ID filter](#account-id-filter), [ID query parameter](#id-query-parameter). | Check the item and total for an exact ID. Check an unknown or partial ID, a conflicting search, a deleted account in the default view, and page two of a one-item result. |
| US-0005-AC-13 | [Account ID filter](#account-id-filter), [ID query parameter](#id-query-parameter). | Omit `id` and check existing paging. Send an empty ID, a whitespace-only ID, and NUL. Check HTTP 400 and no directory count or item query. |

### Existing verification evidence

[UsersServiceTests](../../tests/Unrolld.Business.Tests/Services/UsersServiceTests.cs) contains current-contract query and deletion tests.
Examples include `QueryAsync_WithSearch_MatchesUserNameOrEmailSubstring` and `QueryAsync_UserWithMultipleRoles_ReturnsAllRoleNamesInResponse`.
Those definitions demonstrate the old broad contract, not ordinary/staff isolation.
Other existing tests cover default order, role/ban/deletion filters, unsupported sorts, and beyond-range pages.
[UsersControllerTests](../../tests/Unrolld.Api.Tests/Controllers/UsersControllerTests.cs) checks policy attributes and direct action forwarding.
Service tests use EF InMemory and substituted Identity services. Controller tests do not execute the complete HTTP pipeline.
No existing definition proves PostgreSQL matching, deleted-identity cleanup, or protected raw-query rejection.
Shared error checks must verify actual Problem Details content types.

## Open questions and risks

- No discovery question remains open. The user approved this question-free document under REVIEW-01.
- Current DTOs, controller actions, service methods, and mappers still expose the broad shared contract.
- Raw-query capability checks and separate typed service paths are implementation gaps.
- The staff route name still requires a decision.
- Staff deletion discovery depends on the complete account-data inventory in SDD 0007.
- PostgreSQL Unicode, null, UUID, ordering, and concurrency checks remain planned, not proven.
- Protected-input rejection must precede model binding failures and database reads.
- Fixed evaluation time prevents clock disagreement, not changes caused by independent writes.
- If query binding converts blank ID text to `null`, an invalid lookup can return an unrestricted page. Test this at the HTTP boundary.

## Implementation sequence

This sequence describes future dependencies. It authorizes no implementation during documentation work.

For the account ID filter:

1. Add `Id` to `UserQueryRequest` and preserve the difference between an omitted ID and blank text.
2. Validate supplied IDs and apply the equality predicate before counting and paging.
3. Verify the HTTP response, query results, and existing visibility rules with PostgreSQL integration tests.

For directory contract separation:

1. Complete the account-data inventory and deleted-attribution contract from SDD 0007.
2. Define separate ordinary and staff request, response, mapper, and service types.
3. Add protected-input authorization before binding failures and query execution.
4. Apply audience-specific search, deletion rules, projections, and sort maps.
5. Preserve shared paging and one ban-evaluation time per response.
6. Review compatibility and exact PRD binding before requesting final approval.
