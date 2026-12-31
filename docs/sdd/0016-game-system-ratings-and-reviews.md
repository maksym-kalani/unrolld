# Game system ratings and reviews — SDD 0016

- Feature: `game-system-ratings-and-reviews`
- Status: Approved
- Approved design: Draft Git blob `68801b2336c16f398c4af6272536aaf0f050140b`, approved by the user.
- PRD: [Game system ratings and reviews](../prd/0008-game-system-ratings-and-reviews.md)
- PRD source revision: Git blob `308eddd0bf1bfb9c5c231fcf66b9831d8e6d8bf9`.
- Codebase inspected at: `493947952260bc355dc915367a345fbafe9b11ff` for the web revision.
- Related PRDs/SDDs: [Project standards](0001-project-standards.md#components-and-data), [account deletion](../prd/0006-user-deletion.md#business-rules), [shared list queries](0009-shared-list-queries.md#sorting-and-page-validation), [API errors](0010-api-infrastructure.md#errors-and-validation), [soft delete](0015-shared-soft-delete.md#writes).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

[SDD 0024](0024-game-system-review-filters.md) updates the routes, request contracts, and code and database names. This document records the original design.

Each review belongs to one game system and one author. It contains a rating and text.
The API supports a list, creation, full replacement of editable fields, and permanent removal.
It adds no detail GET, global feed, rating summary, separate author request, or review recovery action.

[GameService](../../src/Unrolld.Business/Services/GameService.cs) already supports soft deletion and restoration.
[AppDbContext](../../src/Unrolld.Data/AppDbContext.cs) has no review entity at the inspected revision.
The earlier `feat/game-system-reviews` branch at `9ea9316` is not the baseline. Its combined create and update action would overwrite duplicate posts.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Nest reviews under the game system. | Both IDs identify the target of an edit or removal. A review cannot move between systems. | The user chose nested routes and separate POST and PUT actions. |
| Keep `authorId` for attribution. Add visible author details to lists only. | The ID stays the same after account deletion. The directory rules protect hidden profiles. | PRD 0008, rules 9–10; PRD 0006, rules 12–14. |
| Use a unique index without a preliminary duplicate lookup. | PostgreSQL decides concurrent inserts. A duplicate never updates an existing review. | The user chose an index and a specific 409 response. |
| Use PostgreSQL `xmin` for review updates and removals. | This detects overlapping writes after the service loads a row. It cannot detect an old client copy by itself. | The user chose server-side concurrency checks without a client version. |
| Check the parent with a tracked EF Core write. | This avoids handwritten SQL but serializes review writes for the same game system. | The user chose the EF-only check over a PostgreSQL shared lock. |
| Use the shared list contract. | Both fields support either direction. Count and page reads can see different commits. | PRD 0008, AC-08 and AC-13; [SDD 0009](0009-shared-list-queries.md#time-and-consistency). |

## Components and data

### Responsibilities

| Component | Responsibility |
|---|---|
| `Unrolld.Data` | Add `GameSystemReview`, its EF configuration, `AppDbContext.GameSystemReviews`, and a migration. |
| `Unrolld.Business` | Add scoped `IGameSystemReviewService` and `GameSystemReviewService` through `AddBusiness()`. Use `AppDbContext`, `IAuthContext`, request DTOs, and an explicit response mapper. |
| `Unrolld.Api` | Add `GameSystemReviewsController`. Bind route, query, and body values. Apply the named policy and select HTTP results. |

Follow the [catalog controller](../../src/Unrolld.Api/Controllers/GamesController.cs) for action results and cancellation tokens.
Pass cancellation to each database operation. Do not log review text in service messages.

### Review storage

| Property | Mapping and invariant |
|---|---|
| `Id` | Database-generated `bigint` identity primary key. Each new post gets a new ID. |
| `GameSystemId` | Required `long` foreign key to `GameSystem.Id`. |
| `AuthorId` | Required `long` foreign key to `User.Id`. Get the ID from the authenticated account. |
| `Rating` | Required integer. Validate the range 1–5 before saving. |
| `Text` | Required string with maximum length 2,000. Preserve valid input, including spaces. |
| `CreatedAt` | Required UTC `DateTime`. Set once at creation. |
| `Version` | Map a `uint` row version to PostgreSQL `xmin`. Do not create a separate version column or return it to clients. |

Configure both foreign keys without cascade deletion. Neither account deletion nor game system soft deletion removes the parent row.
Create the unique index `IX_GameSystemReviews_GameSystemId_AuthorId` on `(GameSystemId, AuthorId)`.
Do not add `DeletedAt` to reviews. Removing a review releases the unique key for a later post.

### Visibility and writes

Use a filtered LINQ lookup for the game system, not `FindAsync`. Keep the named `SoftDelete` filter enabled for every role.
A missing or deleted parent returns 404, even for staff. An active parent with no reviews returns an empty page.

For lists, restrict the review query to the route ID and require a matching active game system.
Apply that same query to the count and the page. A parent lookup alone does not protect a later query.
If deletion occurs between reads, the count can reflect the earlier read. The later item query must not return hidden reviews.
Restoration makes the original rows visible again without a review update.

For each write:

1. Validate the request and resolve the authenticated actor.
2. Load the active game system with tracking.
3. For PUT or DELETE, load the tracked review by both route IDs and check the actor's permissions.
4. Prepare the insert, replacement, or removal without changing existing ownership or posting time.
5. Mark only the parent's unchanged `DeletedAt` property as modified on the parent entry.
6. Save both entries atomically with `SaveChangesAsync`. Return success only after commit.

[SoftDeleteExtensions](../../src/Unrolld.Data/Extensions/SoftDeleteExtensions.cs) makes `DeletedAt` a concurrency token.
Loading the parent alone does not cause EF Core to check it during a review write.
The explicit update writes null only if the stored value is still null. It does not write catalog details.
If deletion commits first and the parent remains deleted, the update affects no row. EF rolls back the review write and returns a concurrency failure.
If the review write commits first, a later game system deletion hides that review.

PUT replaces both `Rating` and `Text`. Mark both as modified even when the supplied values match the loaded values.
The update and removal predicates include the original review `xmin`. A changed or removed row causes 409, not an automatic retry.
A review already absent at lookup returns 404. Never retry a failed POST as an edit.

## Contracts and access control

### Routes and permissions

Use `/api/game-systems/{gameSystemId:long}/reviews` as the collection route. Append `/{reviewId:long}` for an item.
Apply `AppPolicies.RequireUser` to the controller. This policy accepts authenticated User, Moderator, and Admin accounts.

| Method | Route | Permission | Success |
|---|---|---|---|
| GET | Collection | Any recognized role. | 200 with `PagedResponse<GameSystemReviewResponse>`. |
| POST | Collection | Any recognized role without an existing review for this system. | 201 with the saved review and its item URI in `Location`. |
| PUT | Item | Author only, including when the caller is staff. | 200 with the saved review. |
| DELETE | Item | Author or a caller who meets `AppPolicies.RequireModerator`. | 204 without a body. |

The service compares the stored `AuthorId` with the authenticated subject. For another author's removal, check `RequireModerator` through `IAuthContext`.
No rank comparison applies to review removal. Staff cannot edit another author's review.
Build `Location` from the item route. Do not copy the catalog's `CreatedAtAction(nameof(GetById), ...)` because reviews have no detail GET.

### Request and response

Both `CreateGameSystemReviewRequest` and `UpdateGameSystemReviewRequest` require both editable fields.

```json
{ "rating": 4, "text": "The rules are easy to teach." }
```

Require an unquoted JSON integer from 1 through 5. Apply strict number handling to the rating field, not to the entire API.
Use DataAnnotations for the range, required text, maximum length, and `NoNullByte`.
Reject null, empty, and whitespace-only text. Measure the limit in UTF-16 code units, as in the catalog requests.
Repeat request validation in the service through `RequestValidationHelper`. Never take identity, ownership, or time from the body.

Each successful POST or PUT response has this shape. List items include these fields and the additional fields in SDD 0024:

```json
{
  "id": 3325,
  "rating": 4,
  "text": "The rules are easy to teach.",
  "authorId": 2581,
  "createdAt": "2026-12-22T10:00:00Z"
}
```

Map `authorId` directly from the review, even after [account deletion](0007-user-deletion.md#attribution-across-retained-histories).
Write responses exclude profile data. For lists, follow [SDD 0024](0024-game-system-review-filters.md). Never expose email addresses, edit dates or concurrency tokens.

### List query

Use `GameSystemReviewQueryRequest` based on `PagedRequest` and the existing [page helper](../../src/Unrolld.Business/Extensions/PagedQueryExtensions.cs).
Use `AsNoTracking()` and map only the selected page.

| Input | Behavior |
|---|---|
| `page` | Default 1. Reject values below 1 and offsets above `int.MaxValue`. |
| `pageSize` | Default 20. Accept 1 through 100. |
| `sortBy` | Map only `CreatedAt` and `Rating` through `SortMap<GameSystemReview>`. Match names without regard to case. |
| `sortDirection` | Accept `Asc` and `Desc`. With an explicit field, the default is `Asc`. |

A missing or blank `sortBy` selects `CreatedAt Desc`. A valid direction alone does not change that default.
Reject invalid directions even when the field is blank. Use ascending review ID to break ties in every order.
For example, `?sortBy=Rating&sortDirection=Desc` lists the highest ratings first.
Keep the count and navigation metadata on empty pages. Do not promise stable page membership across concurrent changes.

### Failures

Use [Problem Details](0010-api-infrastructure.md#errors-and-validation) with `traceId`. Do not disclose database or constraint details.

| Status | Condition |
|---|---|
| 400 | Invalid request body, page controls, or sort selection. |
| 401 | Missing or invalid authentication or missing authenticated subject. |
| 403 | No recognized role, another author's edit, or unauthorized removal. |
| 404 | Missing or hidden game system, missing review, or review under a different game system. |
| 409 | Duplicate review, stale review write, or failed parent concurrency check. |
| 500 | Unexpected failure with a safe generic response. |

Extend the named unique-violation handling in [ExceptionHandlingMiddleware](../../src/Unrolld.Api/Middleware/ExceptionHandlingMiddleware.cs).
Only the review index violation gets the duplicate message `Edit your existing review.` from `StringConstants`.
Keep the existing `DbUpdateConcurrencyException` mapping for stale writes. Failed writes must not change stored data.

## Migration and rollout

Game system soft deletion must ship before reviews. The inspected branch contains that implementation and migration.
Account deletion and a user lookup endpoint are not separate release prerequisites for reviews.
Add an EF Core migration for the empty review table, its keys, and indexes. Use the existing startup migration process.
No catalog or account backfill is necessary. Existing catalog response fields and routes stay unchanged.
A rollback that drops the review table destroys posted reviews. Preserve the table when reverting the application after users have posted reviews.

## Requirements coverage and verification

These are planned checks, not execution results. Follow [SDD 0013](0013-unit-test-policy.md) for isolated validation, mapping, and controller tests.
Use [SDD 0014](0014-integration-test-policy.md) for HTTP, Identity, and PostgreSQL checks in `Unrolld.IntegrationTests`.
Check committed state with a fresh context after successful and denied writes.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0008-AC-01 | Routes and permissions. | Post as each recognized role. Check 201, item URI, and the saved review in another reader's list. |
| US-0008-AC-02 | Routes and permissions; failures. | Exercise all four actions without a token, with an invalid token, and without a recognized role. Check 401 or 403 and unchanged rows. |
| US-0008-AC-03 | Request and response. | Test missing values, ratings 0 and 6, fractions, and quoted numbers on POST and PUT. Reject blank text, NUL, and 2,001 units. Accept 1, 5, and 2,000 units. |
| US-0008-AC-04 | Review storage; failures. | Repeat a post and race two first posts. Check one row, one success, and a 409 with the edit instruction. Allow the same author on another system. |
| US-0008-AC-05 | Visibility and writes. | Edit both fields as author. Check unchanged ID, author, and posting time. Deny other users and staff. Race two loaded edits and check one 409. |
| US-0008-AC-06 | Routes and permissions. | Test author, unrelated User, Moderator, and Admin removal. Check 404 for a mismatched parent. Race an edit against removal and verify rollback of the stale write. |
| US-0008-AC-07 | Review storage. | Remove as Moderator and Admin. Repost as the original author and check a new ID and one stored row. |
| US-0008-AC-08 | List query. | Mix two systems. Verify newest-first defaults, page sizes 1 and 100, invalid controls, overflow, totals, and empty later pages. |
| US-0008-AC-09 | Request and response. | Compare the exact JSON fields for a current author. Verify the original ID, visible author and game. Exclude email and edit time. |
| US-0008-AC-10 | Request and response. | Delete the account. Check the same stored author reference, JSON `authorId`, rating, text, and posting time. Verify no username appears. |
| US-0008-AC-11 | Visibility and writes. | Hide the parent. Check all actions return 404 for valid requests, including staff requests. Race each write against deletion after lookup and check 409 without changes. |
| US-0008-AC-12 | Visibility and writes. | Restore the parent. Compare review IDs, author IDs, ratings, text, and original posting times with the prior list. |
| US-0008-AC-13 | List query. | Check both directions for both fields, equal keys across pages, invalid sorts, and the default with no field. |

Use the gates in [ConcurrentCatalogTests](../../tests/Unrolld.IntegrationTests/Games/ConcurrentCatalogTests.cs) to control overlapping requests.
Use the shared migrated template and startup smoke under [SDD 0014](0014-integration-test-policy.md#migration-and-rollout).
Keep review cases in [Reviews](../../tests/Unrolld.IntegrationTests/Reviews/), separate from catalog tests.
Verify that the parent check never overwrites a concurrent catalog edit.

## Open questions and risks

- Updating the parent adds a PostgreSQL row write for each review change. Writes to a popular game system can wait for each other.
- `DeletedAt` checks the current state. It cannot detect a complete delete and restore cycle between lookup and save.
- `xmin` protects overlapping server writes, not changes made before the service loads the review.
- An unchanged author ID permits correlation with earlier responses after account deletion.

## Implementation sequence

1. Verify game system soft deletion and restoration on the target schema.
2. Add the entity, EF configuration, context set, and migration.
3. Add DTOs, validation, mapper, sort map, service, and scoped registration.
4. Add the controller, policies, duplicate error mapping, and response contracts.
5. Add unit and PostgreSQL integration checks for distinct validation, mapping, access, race, and rollback failures. Reuse shared migration coverage.
