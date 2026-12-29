# Game system discovery — SDD 0005

- Feature: `game-system-discovery`
- Status: Draft — file API revision. The prior logging revision remains a draft.
- Approved baseline: Draft Git blob `125aaa6ebe61762c7a2114322e659f0e0dac8798`, approved by the user under REVIEW-01.
- PRD: [Game system discovery](../prd/0004-game-system-discovery.md)
- PRD source revision: Git blob `75c9d659f3f598202d8876fb834bcb02444a4703`; approved file API draft blob `21ee1ff048928218611245b8693bba3cd78148b1`.
- Codebase inspected at: `4e76979` for the baseline; `86f946dce58c48c3dc178699db2cd85854334f17` and the unreleased upload changes for this revision.
- Related SDDs: [Project standards](0001-project-standards.md), [Management](0004-game-system-management.md), [Shared list queries](0009-shared-list-queries.md), [API infrastructure](0010-api-infrastructure.md), and [File uploads](0018-file-uploads.md#discovery-responses).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

This document defines target discovery behavior for `US-GSD` and records current implementation evidence.
The user confirmed the browse, name-search, detail, sort, and page grouping.
CAT-01 preserves reads for Admin, Moderator, and User; only catalog writes become staff-only.
The user approved the baseline SDD and its PRD under REVIEW-01.
This draft specifies the file response fields. It does not change routes, sorting, pagination, ratings, or role access.
Confirmed choices authorize specification changes, not implementation or deployment.

The [project standards](0001-project-standards.md) remain binding.
The [shared list query SDD](0009-shared-list-queries.md) owns the common page, sort, validation, and response implementation.
The [API infrastructure SDD](0010-api-infrastructure.md) owns shared authentication and error processing.
This document specifies catalog-specific use of those components.
It identifies required validation and shared-infrastructure changes without authorizing their implementation.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Keep discovery separate from management. | One discovery story covers list and detail reads. It does not change write behavior. | The user explicitly confirmed this grouping. |
| Preserve recognized-role access. | The controller applies `RequireUser` to both read actions. Anonymous discovery does not exist. | The user adopted observed business behavior. |
| Preserve name-only substring search. | `GetAllAsync` filters `Name` through lowercase substring matching. It does not search descriptions. | The user adopted observed behavior and excluded extra search behavior. |
| Reuse the shared query components. | The service already uses `PagedRequest`, `SortMap`, and `ToPagedResponseAsync`. No parallel query design is needed. | The user requested a shared technical SDD and a retrospective catalog SDD. |
| Preserve sorting and empty-page behavior. | Explicit sort keys, the complete default, ascending ID ties, and count-derived metadata remain. | Existing behavior; DEC-45–DEC-46 and TECH-07–TECH-08. |
| Permit non-snapshot lists. | Count and item reads can observe different data. Later pages can change during writes. | [Historical review register](https://github.com/maksym-kalani/unrolld/blob/a519e738141c3e5d922e8f981dc59732ce3d173d/docs/specification-review.md#confirmed-answers), DEC-45 and TECH-07 option A. |
| Keep PostgreSQL authoritative. | Lowercase substring and no-trim rules remain; Unicode, null, and numeric ID behavior is provider-specific. | DEC-46 and TECH-08 option A. |
| Reject unsafe invalid input. | NUL text and invalid enums fail validation; mapped write limits remain storage-aligned. | DEC-47 and TECH-09 option A. |
| Keep discovery API-only. | Observable acceptance criteria measure success. Interface terminology, empty-state presentation, and analytics remain excluded. | CAT-04–CAT-06. |
| Return picture IDs in both reads. Return PDF metadata in detail only. | List reads need no PDF query. Detail shows the current files without a separate list endpoint. | Approved discovery PRD and [SDD 0018](0018-file-uploads.md#discovery-responses). |

## Components and data

### Baseline components

| Component | Current responsibility | Source |
|---|---|---|
| `GamesController.GetAll` | Bind query fields and return the service envelope. | [Controller](../../src/Unrolld.Api/Controllers/GamesController.cs) |
| `GamesController.GetById` | Return a resource or `NotFound()`. | [Controller](../../src/Unrolld.Api/Controllers/GamesController.cs) |
| `GameService.GetAllAsync` | Apply the name filter and catalog sort map. Call the shared query helper. | [Service](../../src/Unrolld.Business/Services/GameService.cs) |
| `GameService.GetByIdAsync` | Find the entity by numeric ID and map it. Return null when missing. | [Service](../../src/Unrolld.Business/Services/GameService.cs) |
| `GameQueryRequest` | Add `Name` to `PagedRequest`. | [Query model](../../src/Unrolld.Business/Models/Game/GameQueryRequest.cs) |
| `GameMapper.ToResponse` | Copy all catalog response fields. | [Mapper](../../src/Unrolld.Business/Mappers/GameMapper.cs) |

The service reads `AppDbContext.Games`. Normal discovery excludes soft-deleted systems under [SDD 0015](0015-shared-soft-delete.md).
[SDD 0018](0018-file-uploads.md#metadata-and-ownership) owns file relationships and the replacement migration.

### Response fields and stored limits

The table lists the base catalog fields for list and detail. Stored limits do not apply to the name-search input.
The file changes do not alter the rating summary fields from [SDD 0016](0016-game-system-ratings-and-reviews.md).

| Property | Response type | Stored constraint |
|---|---|---|
| `Id` | `long` | Database-generated `bigint` identity primary key. |
| `Name` | `string` | Non-null; maximum 200 characters; not unique. |
| `Description` | `string?` | Nullable; maximum 2000 characters. |
| `CreatedAt` | `DateTime` | Non-null timestamp with time zone; creation uses UTC. |

### File fields

Both reads return nullable numeric properties `logoId` and `artworkId` from the game system's current slots. Return explicit `null` for an empty slot.
Catalog detail also returns `attachments`. Return `[]` if the system has no PDFs. Do not include `attachments` in list items.
Use a detail response shape that adds the array. Do not add it to the shared list item shape.
Each PDF entry returns `id`, `fileName`, `size`, and `extension`. Only Moderators and Admins receive `uploaderId`.
Project the picture IDs with the catalog data. Read the bounded PDF list for the selected system only.
[SDD 0018](0018-file-uploads.md#discovery-responses) defines PDF ordering, access, and file downloads.

## Contracts and access control

### Read endpoints

| Method and route | Request | Success | Missing resource |
|---|---|---|---|
| `GET /api/games` | `[FromQuery] GameQueryRequest`. | 200; `PagedResponse<GameResponse>`. | An empty result is 200, not 404. |
| `GET /api/games/{id:long}` | Numeric path value. | 200; detail response with `attachments`. | 404 from `NotFound()`. |

Both actions pass the supplied `CancellationToken` to the service.
The detail read requires an active system. Malformed path values cannot match `{id:long}`.

### Catalog query fields

| Property | Type and default | Target behavior |
|---|---|---|
| `Name` | `string?`; null. | Lowercase substring match on `Game.Name`. Null, empty, or whitespace-only input adds no filter. Nonblank input is not trimmed. |
| `Page` | `int`; 1. | `[Range(1, int.MaxValue)]`. The shared helper also rejects offsets above `int.MaxValue`. |
| `PageSize` | `int`; 20. | `[Range(1, 100)]`; no clamping. |
| `SortBy` | `string?`; null. | Supported keys are `Name` and `CreatedAt`, with case-insensitive key lookup. |
| `SortDirection` | `SortDirection`; `Asc`. | Defined values are `Asc` and `Desc`. An omitted sort field selects the resource default direction instead. |

Current `Name` has no length validator and no `NoNullByte` attribute.
The target rejects NUL in `Name` and other query text before provider execution.
The 200-character stored-name limit does not restrict search input because the search value is not stored.
Mapped write-field validation remains in the [Management SDD](0004-game-system-management.md#request-fields).
The service does not search `Description` or file metadata.
A blank `SortBy` selects `Name Asc`.
An explicit `SortBy` is not trimmed.
Explicit primary sorting supports both directions.
Equal primary values use `ThenBy(g => g.Id)`, always ascending.
The current query request has no dedicated enum validator.
The target rejects undefined numeric or textual `SortDirection` values with HTTP 400, even when `SortBy` is blank.
Defined directions still leave the complete default unchanged when the sort field is blank.
The [shared list query SDD](0009-shared-list-queries.md) owns direction handling and offset validation details.

PostgreSQL and its configured collation define Unicode lowercasing, substring matching, null ordering, and numeric ID ordering.
EF InMemory comparisons do not establish universal equivalence.
No locale-independent normalization, explicit null-order override, or search-library change is selected.

Supporting sources:

- [PagedRequest](../../src/Unrolld.Business/Models/Common/PagedRequest.cs)
- [SortDirection](../../src/Unrolld.Business/Models/Common/SortDirection.cs)
- [SortMap](../../src/Unrolld.Business/Services/SortMap.cs)
- [PagedQueryExtensions](../../src/Unrolld.Business/Extensions/PagedQueryExtensions.cs)

### List response and totals

The service filters the catalog before it calls `ToPagedResponseAsync`.
The shared helper counts all matches before it selects the requested page.
It maps only the materialized page through `ToResponse`.

| Response property | Catalog contract |
|---|---|
| `Items` | Requested page of `GameResponse` values. |
| `Page` | Requested page number. |
| `PageSize` | Requested page size. |
| `TotalCount` | Count of matching entries from the separate count read before page selection. |
| `TotalPages` | Ceiling of `TotalCount / PageSize`; zero when no entries match. |
| `HasNextPage` | `Page < TotalPages`. |
| `HasPreviousPage` | `Page > 1`, including empty and beyond-last pages. |

For unchanged data, no matches return HTTP 200 with empty `Items` and `TotalCount` of zero.
A page beyond the last page has empty `Items` and keeps the count-read `TotalCount`.
Count and item queries do not share a snapshot.
Concurrent writes can change totals and result membership, including between reads within one response.
Later pages can repeat or omit entries after concurrent changes.
The ascending ID tie-breaker stabilizes unchanged data only; it does not freeze traversal.
The API does not define a product UI for either empty result.
[PagedResponse](../../src/Unrolld.Business/Models/Common/PagedResponse.cs) defines the derived metadata.
The [shared list query SDD](0009-shared-list-queries.md) owns the common implementation and its consistency limits.

### Access and failures

The controller applies `[Authorize(Policy = AppPolicies.RequireUser)]` to both read actions.
[AuthorizationExtensions](../../src/Unrolld.Api/Extensions/AuthorizationExtensions.cs) accepts `Admin`, `Moderator`, and `User` for this policy.
The service applies no ownership or extra role restriction to active catalog reads. The caller's role controls only the PDF uploader field.

| Condition | Target contract |
|---|---|
| Missing or invalid authentication | 401 through JWT challenge handling. |
| Authenticated principal without a recognized role | 403 through authorization handling. |
| Invalid binding, range, enum, or NUL text | 400 before provider execution. |
| Unsupported `SortBy` | 400 through `BusinessValidationException` and shared middleware. |
| Page offset above `int.MaxValue` | 400 through `BusinessValidationException` and shared middleware. |
| Missing detail target | Direct controller 404. |
| Empty list or beyond-last page | 200 with an empty envelope page and retained totals. |
| Unexpected exception | Generic 500 through shared middleware. |

[StringConstants](../../src/Unrolld.Business/Constants/StringConstants.cs) defines the shared query error messages.
The unsupported-field message is `Sort field '{0}' is not supported. Supported fields: {1}.`.
The catalog map supplies `Name, CreatedAt` as supported fields.
The page-offset message is `Requested page is too large.`.

[ProblemDetailsJwtBearerEvents](../../src/Unrolld.Api/Auth/ProblemDetailsJwtBearerEvents.cs) checks required claims, user existence, and security-stamp equality.
The [API infrastructure SDD](0010-api-infrastructure.md) owns JWT checks and shared error output.
Target failures use the explicit Problem Details contract with `traceId` under TECH-10 and the API infrastructure SDD.
Current business errors use [ExceptionHandlingMiddleware](../../src/Unrolld.Api/Middleware/ExceptionHandlingMiddleware.cs); direct `NotFound()` uses framework processing.
The helper calls `WriteAsJsonAsync`; existing middleware tests expect `application/json`.
Uniform serialization and problem content types remain implementation and full HTTP verification gaps.
[API infrastructure](0010-api-infrastructure.md#request-logging) defines the Production formatter and its limits under TECH-11.

## Migration and rollout

The [file uploads migration](0018-file-uploads.md#migration-and-rollout) adds the picture references and drops `CoverImageUrl`. Do not backfill the old column.
Routes, valid query parameters, and defaults remain unchanged. Clients use the picture IDs in place of the old cover field.
NUL and invalid-enum rejection tighten invalid-input handling; clients must correct invalid requests.
No snapshot transaction, cursor contract, collation migration, or search index is added.
Shared validation, error, and logging changes require an application rollout after approval.
This revision does not start the application, apply migrations, access PostgreSQL, or run tests.

## Requirements coverage and verification

The deferred checks for `US-GSD-AC-01` through `US-GSD-AC-12` are in [SDD 0014](0014-integration-test-policy.md#catalog-discovery).

Source test files:

- [GameServiceTests](../../tests/Unrolld.Business.Tests/Services/GameServiceTests.cs)
- [GamesControllerTests](../../tests/Unrolld.Api.Tests/Controllers/GamesControllerTests.cs)
- [GameMapperTests](../../tests/Unrolld.Business.Tests/Mappers/GameMapperTests.cs)
- [PagedQueryExtensionsTests](../../tests/Unrolld.Business.Tests/Extensions/PagedQueryExtensionsTests.cs)
- [PagedResponseTests](../../tests/Unrolld.Business.Tests/Models/Common/PagedResponseTests.cs)

| PRD criterion | Inspected evidence |
|---|---|
| US-GSD-AC-01–02 | `RequireUser`, both read actions, and authentication and policy handling were inspected. |
| US-GSD-AC-03 | `GetAllAsync_WhenItemsExist_ReturnsAllItemsWithEnvelopeMetadata`, `GetAll_PassesRequestThrough_ReturnsEnvelopeFromService`, and `ToResponse_OnEntity_MapsAllFields`. |
| US-GSD-AC-04 | `GetAllAsync_OnNameFilter_ReturnsOnlyMatches`. |
| US-GSD-AC-05–06 | `GetByIdAsync_WhenItemExists_ReturnsItem`, `GetById_OnFound_ReturnsItem`, `ToResponse_OnEntity_MapsAllFields`, `GetByIdAsync_WhenItemNotFound_ReturnsNull`, and `GetById_OnNotFound_ReturnsNotFound`. |
| US-GSD-AC-07 | `ToPagedResponseAsync_OnNoSortBy_UsesDefaultFieldAndDirection`, `ToPagedResponseAsync_OnSortByWithDesc_OrdersDescending`, `ToPagedResponseAsync_OnSortByDifferentCasing_Matches`, and `ToPagedResponseAsync_OnEqualSortKeys_OrdersDeterministicallyById`. |
| US-GSD-AC-08 | `GetAllAsync_WhenItemsExist_ReturnsAllItemsWithEnvelopeMetadata` and `ToPagedResponseAsync_OnSecondPage_ReturnsCorrectSliceAndMetadata`. |
| US-GSD-AC-09 | `GetAllAsync_WhenNoData_ReturnsEmptyEnvelope`, `ToPagedResponseAsync_OnPageBeyondLast_ReturnsEmptyItemsWithTotalCount`, `TotalPages_OnVariousCounts_RoundsUpToFullPages`, and `HasNextAndPreviousPage_OnPagePosition_ReflectNeighbouringPages`. |
| US-GSD-AC-10 | `ToPagedResponseAsync_OnUnknownSortBy_ThrowsBusinessValidationException` and `ToPagedResponseAsync_OnPageOffsetOverflow_ThrowsBusinessValidationException`. |

| PRD criterion | Design section | Planned file API verification |
|---|---|---|
| US-GSD-AC-03 | [File fields](#file-fields). | Check list items for populated and null picture IDs. Check that `attachments` and the old cover field are absent. |
| US-GSD-AC-05 | [File fields](#file-fields). | Check detail with and without uploads. Check current IDs, an empty PDF array, PDF metadata, and uploader visibility for each role. |

Service and query-helper tests use EF InMemory.
Controller tests directly call controllers with mocked services.
They do not verify live HTTP authorization, query binding, model validation, routing, or serialization.
The equal-key test checks coverage without duplicate entries across two pages.
It does not establish PostgreSQL numeric ID ordering equivalence.
No test result in this document represents a new execution.

## Open questions and risks

- CAT-04–CAT-06 resolve success measures and interface scope. The user approved this question-free document under REVIEW-01.
- Current catalog search lacks NUL validation; shared `SortDirection` lacks explicit enum validation.
- PostgreSQL is authoritative. SQL translation, Unicode case folding, null ordering, and numeric ID ordering need provider tests.
- Count and page reads intentionally remain separate. Concurrent writes can change their relationship.
- The identifier tie-breaker stabilizes unchanged data, not traversal during writes.
- Shared uniform errors remain an implementation dependency.
- No PostgreSQL, full HTTP, application, or test execution occurred during this document revision.

## Implementation sequence

This sequence defines future work. Document approval does not authorize implementation now.

1. Retain `RequireUser`, active-only reads, and the existing sort maps.
2. Add NUL checks to catalog query text and enum validation to the shared request boundary.
3. Keep lowercase substring matching and current blank-input and no-trim rules.
4. Keep separate count and page reads with ascending ID ties.
5. Integrate shared Problem Details changes.
6. Add picture IDs to both reads and PDF metadata to detail after the file schema is available.
7. Verify the discovery contract with the redesigned file API.
