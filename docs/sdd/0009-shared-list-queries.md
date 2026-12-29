# Shared list queries — SDD 0009

- Feature: `shared-list-queries`
- Status: Approved baseline; verification references revised.
- Approved design: Draft Git blob `3b43490d7d5b70eefa3a2d2a92055ef9284ae258`, approved by the user under REVIEW-01.
- PRD: Not applicable. This shared technical topic supports several business stories.
- PRD source revision: Not applicable.
- Codebase inspected at: `4e76979`
- Related PRDs/SDDs: [Standards](0001-project-standards.md), [Catalog discovery](0005-game-system-discovery.md), [User discovery](0006-user-discovery.md), [Moderation](0008-user-moderation.md), [Account access](0002-account-access.md), [API infrastructure](0010-api-infrastructure.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

Catalog, user, and ban lists share page selection and sorting code.
Each resource applies authorized filters before it calls the shared code.
This document defines target shared behavior and records current implementation gaps.
Story SDDs retain their own business criteria and audience-specific contracts.
The [review register](../specification-review.md#confirmed-answers) supplies TECH-05 and TECH-07–TECH-10 decisions.
The user approved this question-free document under REVIEW-01. Document approval does not authorize implementation.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Share the page envelope. | Callers receive the same metadata, without requiring identical resource request or item types. | Existing `PagedRequest` and `PagedResponse<T>`; TECH-05. |
| Map accepted sort names to expressions. | Server-controlled fields prevent unchecked client sort expressions. | Existing `SortMap<TEntity>` and SDD 0001. |
| Add an ascending ID tie-breaker. | Equal primary values have stable order for unchanged data. This does not freeze pages during writes. | Existing helper; DEC-45 and TECH-07 option A. |
| Keep separate count and page reads. | Concurrent writes can change totals, membership, and later pages. No shared snapshot is required. | DEC-45 and TECH-07 option A. |
| Keep current search and spacing rules. | PostgreSQL defines provider-specific matching and ordering. Universal Unicode, null, and numeric ID equivalence is not promised. | DEC-46 and TECH-08 option A. |
| Use one ban-evaluation time per response. | Filtering and displayed status use the same expiry boundary, without creating a data snapshot. | DEC-46 and TECH-08 option A. |
| Reject invalid enums, NUL text, and overlong mapped fields. | Validation precedes persistence. Valid-input semantics remain unchanged. | DEC-47 and TECH-09 option A. |
| Map after materialization. | Explicit response mapping remains compatible with the existing layers. | Existing query helper and SDD 0001. |

No new query library, snapshot transaction, cursor contract, or locale-independent normalization is selected.
TECH-04 account-security coordination remains binding; non-snapshot lists do not weaken account-access enforcement.

## Components and data

- `PagedRequest` contains `Page`, `PageSize`, `SortBy`, and `SortDirection`.
- The default page is 1. The default size is 20. Valid sizes range from 1 through 100.
- Page numbers start at 1. Current helper code does not repeat model range validation.
- `PagedResponse<T>` contains `Items`, `Page`, `PageSize`, and `TotalCount`.
- It computes `TotalPages`, `HasNextPage`, and `HasPreviousPage` from the returned count and requested controls.
- An empty counted result has zero total pages. `HasPreviousPage` depends on the requested page, not item count.
- `SortMap<TEntity>` stores allowed expressions, the default field and direction, and the ID tie-breaker.
- `NoNullByteAttribute` rejects embedded NUL characters.
- Current request use of that attribute covers only `Search` and `Role` on [UserQueryRequest](../../src/Unrolld.Business/Models/Users/UserQueryRequest.cs).

## Contracts and access control

### Resource settings

| Resource | Target accepted sort fields | Default sort | Authorized resource filters |
|---|---|---|---|
| Game systems | `Name`, `CreatedAt`. | `Name Asc`. | Name substring. |
| Ordinary user directory | `UserName`, `CreatedAt`. | `UserName Asc`. | Username substring, exact account ID, and [follow filters](0030-user-follows.md#storage-and-reads). |
| Moderator/Admin directory | `UserName`, `Email`, `CreatedAt`. | `UserName Asc`. | Username/email search, role, ban state, deletion state. |
| Bans | `BannedAt`, `BannedUntil`. | `BannedAt Desc`. | Target account, issuer account, active state. |

TECH-05 requires separate typed ordinary and privileged directory contracts.
Ordinary Users receive HTTP 403 for protected filters or sorts, before those inputs affect items or totals.
Current user discovery still has one request, response, and sort map with privileged capabilities for every recognized role.
The [User discovery SDD](0006-user-discovery.md) owns contract separation, visible fields, and deleted-account restrictions.
The shared helper must not select resource permissions from a client-supplied sort name.

### Sorting and page validation

Missing or blank `SortBy` selects both the default field and its default direction.
A valid `SortDirection` alone has no effect when `SortBy` is blank.
An explicit sort field uses the request direction; its default is `Asc`.
Sort-field lookup ignores letter case. Nonblank values keep their spaces and are not trimmed.
The ID tie-breaker always uses ascending order, including descending primary sorts.

Undefined numeric or textual enum values must return HTTP 400, including requests with blank `SortBy`.
Current `PagedRequest` has no explicit enum validator.
The helper currently treats every direction other than `Desc` as ascending; this is an implementation gap, not accepted fallback behavior.
Request validation must reject invalid directions before query execution.

An unknown sort field causes business validation failure and HTTP 400.
The offset uses a 64-bit value. An offset above `int.MaxValue` causes HTTP 400.
A page beyond the last result returns no items but retains the count-read total.
It does not produce HTTP 404.

All request text must reject NUL before provider execution or persistence.
Mapped write-field limits must match storage limits; overlong values return validation errors before persistence.
Nonstored search text does not inherit a stored-field length limit automatically.
Required and maximum-length checks must not trim, normalize, truncate, or add cover-address format validation.
Future direct service callers need equivalent validation boundaries; the helper does not provide complete DTO validation.

TECH-09 also requires positive credential lifetimes at startup in [Account access](0002-account-access.md) and [API infrastructure](0010-api-infrastructure.md).
The active-session count setting is removed, not validated or replaced.
List validation does not add a new credential or session contract.

Controllers own authentication, role policies, and model validation.
The shared query helper does not enforce resource permissions.
All failures follow the shared Problem Details contract with `traceId`, meaningful statuses, and no internal details under TECH-10.
Current error-path differences remain documented in [API infrastructure](0010-api-infrastructure.md).

### Search and provider semantics

Catalog name and permitted account search use lowercase substring comparison.
Null, empty, and whitespace-only search inputs add no filter.
Nonblank search inputs retain leading, trailing, and internal spaces.
Exact role and account-ID filters keep their resource-specific comparison rules; they are not substring searches.

PostgreSQL and its configured collation are authoritative for runtime matching and ordering.
Verify Unicode lowercasing, null placement, numeric ID ties, and SQL translation with PostgreSQL.
Do not infer universal provider equivalence from ASCII or EF InMemory tests.
No new explicit null ordering or locale-independent case folding is selected.

### Time and consistency

Each response that evaluates bans captures one UTC evaluation time before its reads.
Pass that time to active-ban filtering, later ban lookups, and response status mapping.
A ban is active when `UnbannedAt` is null and `BannedUntil` is null or strictly later than that time.
At equality, the ban has expired.
A mapper must not read a fresh clock through `UserBan.IsActive` for the same response.

[UsersService](../../src/Unrolld.Business/Services/UsersService.cs) already shares one `now` between its ban filter and later lookup.
[BansService](../../src/Unrolld.Business/Services/BansService.cs) currently filters using a clock read separate from mapping.
[UserBanMapper](../../src/Unrolld.Business/Mappers/UserBanMapper.cs) uses [UserBan.IsActive](../../src/Unrolld.Data/Entities/UserBan.cs), which reads `DateTime.UtcNow` again.
The ban list therefore needs an explicit evaluation-time mapping input.

The evaluation time fixes an expiry boundary, not a database snapshot.
Count, page retrieval, and later ban lookup can observe different committed data during concurrent writes.
`TotalCount` describes the count read; navigation fields derive from that count, not a recount of materialized items.
Concurrent changes can alter membership, repeat entries, or omit entries on later pages.
Stable ordering applies only while the filtered data remains unchanged.
Lists do not weaken authentication, ban, deletion, or account-transition security guarantees.

## Migration and rollout

Shared page, validation, and evaluation-time changes require no schema migration.
The list services already use the shared helper and PostgreSQL through Npgsql.
No search index, database collation, snapshot, or cursor migration is required.
NUL and enum rejection tighten invalid-input handling without changing valid queries.
Ordinary directory clients must stop protected filters and sorts and use their reduced response contract.
Coordinate that compatibility change with the User discovery SDD, not a separate shared-list endpoint.
Changing the ban mapper requires all response-producing callers to pass the selected evaluation time.
Startup migrations remain. The explicit user bootstrap decision of 2026-12-29 replaces only the TECH-14 seed-password policy with role-only seeds and first-registration Admin assignment; see [account access](0002-account-access.md). No separate migration deployment step is introduced.
This document revision performs no deployment, migration, code change, or test execution.

## Requirements coverage and verification

This technical topic has no standalone business PRD.
Its consumers retain business-criterion coverage in their feature SDDs.
See [SDD 0014](0014-integration-test-policy.md#shared-list-queries) for deferred checks.

| Topic | Inspected evidence |
|---|---|
| Page shape. | `PagedResponseTests` and page-slice tests. |
| Sort defaults and equal keys. | `ToPagedResponseAsync_OnNoSortBy_UsesDefaultFieldAndDirection` and `ToPagedResponseAsync_OnEqualSortKeys_OrdersDeterministicallyById`. |
| Invalid sort and offset. | Unknown-sort and offset-overflow tests. |
| Empty later page. | `ToPagedResponseAsync_OnPageBeyondLast_ReturnsEmptyItemsWithTotalCount`. |

### Sources

- [Request](../../src/Unrolld.Business/Models/Common/PagedRequest.cs) and [response](../../src/Unrolld.Business/Models/Common/PagedResponse.cs).
- [Sort map](../../src/Unrolld.Business/Services/SortMap.cs) and [query helper](../../src/Unrolld.Business/Extensions/PagedQueryExtensions.cs).
- [NUL validation](../../src/Unrolld.Business/Models/Common/NoNullByteAttribute.cs).
- [Ban query predicates](../../src/Unrolld.Business/Extensions/UserBanQueryExtensions.cs).
- [Query tests](../../tests/Unrolld.Business.Tests/Extensions/PagedQueryExtensionsTests.cs).
- [Response tests](../../tests/Unrolld.Business.Tests/Models/Common/PagedResponseTests.cs).
- [NUL tests](../../tests/Unrolld.Business.Tests/Models/Common/NoNullByteAttributeTests.cs).

These references identify inspected code and existing tests, not new execution results.

## Open questions and risks

- TECH-07–TECH-09 resolve consistency, provider semantics, and validation policy. The user approved this question-free document under REVIEW-01.
- Count and item reads intentionally have no shared snapshot; concurrent changes remain visible.
- PostgreSQL translation, Unicode, null placement, numeric ID order, and concurrent reads remain unverified.
- Current NUL guards cover only user `Search` and `Role`, not all request text.
- Current `SortDirection` lacks explicit enum validation, and the helper silently treats undefined directions as ascending.
- Current user discovery lacks the target audience-specific typed contracts and protected-capability rejection.
- Current ban mapping reads a fresh clock, which can disagree with active filtering near expiry.
- Positive credential-lifetime startup validation remains a shared/authentication gap; the session-count setting must be removed.
- No code, PostgreSQL, full HTTP, or test execution occurred during this document revision.

## Implementation sequence

This sequence defines future work. Document approval does not authorize implementation now.

1. Add shared enum and NUL validation while preserving valid page, sort, and spacing behavior.
2. Align mapped write-field limits through each owning feature contract.
3. Separate authorized ordinary and privileged directory requests and sort maps before applying filters.
4. Pass one UTC ban-evaluation time through each response's filters, lookups, and mappers.
5. Keep separate count and page reads with ascending ID ties and existing metadata calculations.
6. Integrate shared Problem Details without weakening resource authorization or account-security coordination.
7. Roll out contract and validation changes with explicit non-snapshot and provider-specific limits.
