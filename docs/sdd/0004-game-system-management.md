# Game system management — SDD 0004

- Feature: `game-system-management`
- Status: Approved baseline; logging revision draft.
- Approved baseline: Draft Git blob `7a36be69a37fd759dff62d452311d34b29974e48`, approved by the user under REVIEW-01.
- PRD: [Game system management](../prd/0003-game-system-management.md)
- PRD source revision: Approved PRD Git blob `804b1d2c32d9c8c0d445477576e739a88ad2097c`.
- Codebase inspected at: `22e0814edbc41bc20e60f40686d3c462c2fe640b`
- Related PRDs/SDDs: [Project standards](0001-project-standards.md), all sections; [Discovery](0005-game-system-discovery.md), Components and data; [API infrastructure](0010-api-infrastructure.md), shared authentication and errors.

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

This document defines catalog management behavior for `US-GSM`.
Only Admin and Moderator can create or update entries under CAT-01.
Recognized-role discovery and Admin-only permanent deletion remain unchanged.
The user approved this question-free SDD and its PRD under REVIEW-01.
Confirmed decisions authorize this document revision, not implementation or deployment.

The implementation uses the existing API, business, and data layers.
The [project standards](0001-project-standards.md) remain binding.
The [API infrastructure SDD](0010-api-infrastructure.md) owns shared authentication, middleware, and error processing.
The [Discovery SDD](0005-game-system-discovery.md) owns catalog reads and resource-specific queries.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Keep one management story for create, update, and physical delete. | The document records current operations together. It does not add recovery behavior. | The user explicitly confirmed this grouping. |
| Restrict create and update to staff. | Add existing `RequireModerator` to both actions. Keep `RequireUser` on the controller and `RequireAdmin` on deletion. | [Review register](../specification-review.md#confirmed-answers), DEC-22 and CAT-01. |
| Preserve full replacement on update. | The service assigns all editable fields. Omitted optional values clear existing values. | The user adopted observed behavior; `UpdateAsync` supplies the evidence. |
| Preserve physical deletion. | `DeleteAsync` removes the row. No deleted state or restore operation exists. | The user excluded soft deletion and restoration. |
| Keep field limits and reject NUL text. | Limits match storage. Duplicate names and length-valid non-URL cover references remain accepted. | DEC-24, DEC-47, CAT-03, and TECH-09. |
| Staff enforce catalog eligibility. | Published systems and editions only; no classifier, publication schema, report, resolution, or merge workflow. | DEC-23–DEC-24 and CAT-02–CAT-03. |
| Accept overwrites without version checks. | Full replacement remains. No version column, ETag, stale-write rejection, or catalog concurrency retry contract is added. | DEC-44 and TECH-06 option B. |
| Keep this story API-only. | Acceptance criteria establish success. Interfaces and analytics are excluded. | DEC-25–DEC-26 and CAT-04–CAT-06. |
| Keep existing layers and manual mapping. | The source uses a thin controller, one service, `AppDbContext`, and `ToResponse`. No new dependency is needed. | The user requested a retrospective Draft; the project standards describe these patterns. |

## Components and data

### Existing components

| Component | Current responsibility | Source |
|---|---|---|
| `GamesController` | Accept requests and select HTTP results. | [Controller](../../src/Unrolld.Api/Controllers/GamesController.cs) |
| `IGameService` | Declare catalog operations. | [Interface](../../src/Unrolld.Business/Interfaces/IGameService.cs) |
| `GameService` | Create, find, replace, and remove entities. | [Service](../../src/Unrolld.Business/Services/GameService.cs) |
| `Game` | Store catalog fields. | [Entity](../../src/Unrolld.Data/Entities/Game.cs) |
| `AppDbContext` | Expose `Games` and apply model configuration. | [Context](../../src/Unrolld.Data/AppDbContext.cs) |
| `GameMapper.ToResponse` | Copy all five response fields. | [Mapper](../../src/Unrolld.Business/Mappers/GameMapper.cs) |

The catalog entity is `Game`; each entry represents one game system or edition.
Use `GameId` for foreign keys and `Games` for the context set and database table.
Catalog HTTP routes use `/api/games`. Old route and field aliases are unavailable.

### Request fields

[CreateGameRequest](../../src/Unrolld.Business/Models/Game/CreateGameRequest.cs) and [UpdateGameRequest](../../src/Unrolld.Business/Models/Game/UpdateGameRequest.cs) have the same editable fields.

| Property | Type | Target validation |
|---|---|---|
| `Name` | `string` | Required; maximum 200 characters; reject whitespace-only values and NUL. |
| `Description` | `string?` | Optional; maximum 2000 characters; reject NUL. |
| `CoverImageUrl` | `string?` | Optional; maximum 500 characters; reject NUL. No address-format check. |

The service copies submitted values without trimming or normalization.
Both request models apply required, maximum-length, and `NoNullByte` validation.
The API validates bound requests. The service also calls `RequestValidationHelper.Validate` before storage access.
Direct service callers must provide an authorized boundary.
No trimming, URL validation, or uniqueness check is added.

### Stored and returned fields

| Property | Persistence | Response |
|---|---|---|
| `Id` | Database-generated `bigint` identity primary key. | `long Id` |
| `Name` | Non-null `character varying(200)`. No unique index. | `string Name` |
| `Description` | Nullable `character varying(2000)`. | `string? Description` |
| `CoverImageUrl` | Nullable `character varying(500)`. | `string? CoverImageUrl` |
| `CreatedAt` | Non-null `timestamp with time zone`. `CreateAsync` sets `DateTime.UtcNow`. | `DateTime CreatedAt` |

[GameResponse](../../src/Unrolld.Business/Models/Game/GameResponse.cs) exposes only these fields.
The [model snapshot](../../src/Unrolld.Data/Migrations/AppDbContextModelSnapshot.cs) records the column types, limits, nullability, and primary key.
The catalog model has no name uniqueness constraint or dedicated configuration class.
No deleted marker, deleter reference, update timestamp, or concurrency token exists.

### Write behavior

`CreateAsync` adds one entity, saves changes, and maps the saved entity.
`UpdateAsync` uses `FindAsync` and returns null for a missing entry.
For an existing entry, it replaces `Name`, `Description`, and `CoverImageUrl`.
It preserves `Id` and `CreatedAt`.
`DeleteAsync` uses `FindAsync` and returns false for a missing entry.
For an existing entry, it calls `Games.Remove` and saves changes.
It returns true after the save completes.
All database operations accept the supplied `CancellationToken`.

### Content and concurrent writes

Staff apply the published-system and edition rule during maintenance.
The model has no publication classifier or edition hierarchy; neither is required by CAT-02.
Duplicate names remain valid, and no uniqueness migration or merge mechanism is selected.

Updates retain full-replacement request semantics, including clearing omitted optional fields.
There is no client version, ETag, or stale-write precondition for updates or deletes.
A later sequential update can replace an earlier update with older submitted details.
EF tracks changed properties; overlapping saves need not produce a serialized whole-document replacement order.
Concurrent update/update and update/delete outcomes depend on provider timing and affected rows.
A target missing during lookup returns 404. A later database race does not guarantee that same result.
Unexpected race failures use the shared safe error contract, without claiming a version conflict.
TECH-04 account-security coordination does not extend to catalog writes.

## Contracts and access control

### Management endpoints

| Method and route | Request | Success | Missing resource |
|---|---|---|---|
| `POST /api/games` | `CreateGameRequest` body. | 201; `GameResponse`; `CreatedAtAction(nameof(GetById), new { id = created.Id }, created)`. | Not applicable. |
| `PUT /api/games/{id:long}` | Numeric path value and `UpdateGameRequest` body. | 200; `GameResponse`. | 404 from `NotFound()`. |
| `DELETE /api/games/{id:long}` | Numeric path value; no request body contract. | 204; no response body. | 404 from `NotFound()`. |

The controller retains `[ApiController]` and `[Authorize(Policy = AppPolicies.RequireUser)]`.
`Create` and `Update` require `[Authorize(Policy = AppPolicies.RequireModerator)]`.
The delete action retains `[Authorize(Policy = AppPolicies.RequireAdmin)]`.
[AuthorizationExtensions](../../src/Unrolld.Api/Extensions/AuthorizationExtensions.cs) accepts `Admin`, `Moderator`, and `User` for `RequireUser`.
`RequireModerator` accepts `Admin` or `Moderator`; `RequireAdmin` accepts only `Admin`.
The service does not compare an actor with an entry owner.
No ownership boundary is required; future callers still need an authorized boundary.

### Authentication and failures

| Condition | Target contract |
|---|---|
| Missing or invalid authentication | 401 through JWT challenge handling. |
| Authenticated principal without a recognized role | 403 through authorization handling. |
| Ordinary User requests creation or update | 403 before any catalog write. |
| Authenticated caller without `Admin` requests deletion | 403 before the controller calls the service. |
| Invalid request model, including NUL or overlong mapped text | 400 before persistence. |
| Missing update or delete target | Direct controller 404. |
| Duplicate catalog name | No catalog-specific rejection or 409 path. |
| Cover image reference without a valid address format | No format-specific rejection. Length limits still apply. |
| Unexpected exception | Generic 500 through `ExceptionHandlingMiddleware`. |

[ProblemDetailsJwtBearerEvents](../../src/Unrolld.Api/Auth/ProblemDetailsJwtBearerEvents.cs) checks required claims, user existence, and security-stamp equality.
[AuthenticationExtensions](../../src/Unrolld.Api/Extensions/AuthenticationExtensions.cs) configures JWT signature, issuer, audience, and lifetime checks.
The [exception middleware](../../src/Unrolld.Api/Middleware/ExceptionHandlingMiddleware.cs) handles unexpected failures.
The shared [API infrastructure SDD](0010-api-infrastructure.md) describes these mechanisms.

Custom errors use [ProblemDetailsHelper](../../src/Unrolld.Api/Helpers/ProblemDetailsHelper.cs), which writes `application/problem+json` with `traceId`.
Direct `NotFound()` uses framework processing. Complete HTTP error coverage remains deferred.
[API infrastructure](0010-api-infrastructure.md#request-logging) defines the Production formatter and its limits under TECH-11.

## Migration and rollout

Staff-only creation and update use the existing schema.
Existing ordinary-User clients must stop catalog writes; deployed staff policies return 403 for those requests.
Admin-only deletion, recognized-role reads, routes, response fields, and replacement semantics remain unchanged.
NUL rejection tightens invalid-input handling without changing valid-input behavior.
No version, publication, uniqueness, or soft-delete migration is required.
Staff apply content eligibility without automatic reclassification or duplicate cleanup.
A separate soft-deletion release must precede reviews; this feature keeps current permanent deletion.
Shared error and logging changes follow the API infrastructure rollout.
Startup migrations remain. The explicit user bootstrap decision of 2026-12-29 replaces only the TECH-14 seed-password policy with role-only seeds and first-registration Admin assignment; see [account access](0002-account-access.md). No separate migration deployment step is introduced.

Existing migration history:

- [InitialCreate](../../src/Unrolld.Data/Migrations/20261229041045_InitialCreate.cs) creates the current schema with numeric identity keys.
- `Name` permits 200 characters. `Description` permits 5,000 characters. The current schema has no `CoverImageUrl` column.

Runtime configuration uses PostgreSQL through [AddData](../../src/Unrolld.Data/Extensions/ServiceCollectionExtensions.cs).
Existing update behavior is replacement, not PATCH.

## Requirements coverage and verification

[SDD 0013](0013-unit-test-policy.md) defines unit tests; [SDD 0014](0014-integration-test-policy.md#catalog-management) defines integration checks.

| PRD criterion | Current evidence |
|---|---|
| US-GSM-AC-01–02, US-GSM-AC-11 | [ManagementTests](../../tests/Unrolld.IntegrationTests/Games/ManagementTests.cs) checks the HTTP caller matrix and unchanged rows after denial. |
| US-GSM-AC-03 | Controller and mapper unit tests; ManagementTests checks HTTP Location and stored fields. |
| US-GSM-AC-04, US-GSM-AC-14 | Service validation unit tests and HTTP boundary cases in ManagementTests. |
| US-GSM-AC-05–06 | Controller unit tests and persisted replacement cases in ManagementTests and UpdateGameTests. |
| US-GSM-AC-07–08 | Controller unit tests; ManagementTests checks physical deletion and later HTTP reads. |
| US-GSM-AC-09–10 | ManagementTests checks duplicate names, optional fields, length limits, and non-URL cover references in PostgreSQL. |
| US-GSM-AC-12, US-GSM-AC-15 | [ConcurrentCatalogTests](../../tests/Unrolld.IntegrationTests/Games/ConcurrentCatalogTests.cs) and HTTP validation and access cases. |
| US-GSM-AC-13 | Staff review covers system and edition eligibility and duplicate avoidance. |

Unit tests use mocks and direct method calls. They do not verify HTTP or PostgreSQL behavior.
The [catalog integration tests](../../tests/Unrolld.IntegrationTests/Games/) use real HTTP, Identity, and PostgreSQL.

## Open questions and risks

- Catalog policy questions are resolved in CAT-01–CAT-06.
- Physical deletion has no recovery path. Soft deletion must ship before reviews.
- Content eligibility and duplicate avoidance depend on staff, not an automatic classifier or uniqueness constraint.
- Duplicate names and length-valid non-URL covers are accepted intentionally.
- Overlapping updates and deletes are tested against PostgreSQL. Their outcomes remain provider-dependent.

## Implementation sequence

1. Preserve staff-only writes, Admin-only deletion, and recognized-role reads.
2. Preserve full replacement, field validation, and duplicate-name acceptance.
3. Keep the [catalog integration checks](0014-integration-test-policy.md#catalog-management) aligned with the feature contract.
