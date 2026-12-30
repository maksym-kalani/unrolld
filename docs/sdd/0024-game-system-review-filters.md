# Game system review filters and routes — SDD 0024

- Feature: `game-system-review-filters`
- Status: Approved
- Approved design: Draft Git blob `a2eee48756e233b0e79953f2fbc829c800c5dd6d`, approved by the user.
- Previous approved design: Draft Git blob `71c9c091dd26cf09f31bfc22eb20ab094be6545d`, approved by the user before the route replacement.
- PRD: [Game system review filters](../prd/0016-game-system-review-filters.md).
- PRD source revision: Git blob `ab51a08ea9f0c659c503b9e010e6021bde5670ee`.
- Codebase inspected at: `493947952260bc355dc915367a345fbafe9b11ff` for the web revision.
- Related PRDs/SDDs: [Ratings and reviews](0016-game-system-ratings-and-reviews.md); [shared list queries](0009-shared-list-queries.md#sorting-and-page-validation); [account deletion](0007-user-deletion.md#attribution-across-retained-histories); [API errors](0010-api-infrastructure.md#errors-and-validation).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

Move all review actions from the nested game system route to `/api/reviews`. The GET can list reviews across systems or select one system.
Keep review item fields, write permissions, and stored relationships. Rename the application types and database objects without changing stored reviews. This revision replaces the earlier routing, request, and naming decisions in [SDD 0016](0016-game-system-ratings-and-reviews.md).

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use `/api/reviews` for all review actions. Keep no nested aliases. | One controller has one collection route. Clients must change their review URLs. | The user selected replacement instead of keeping the nested GET or all aliases. |
| Create with the game system ID in the body. Edit and remove by review ID alone. | The review ID already identifies one stored review. The server uses its stored parent for visibility and concurrency checks. | The user selected flat write routes instead of including the game system ID in each write URL. |
| Use one typed review list request. | The general and single-system lists differ only by filters. There is no second list contract to maintain. | PRD 0016 and the [shared list design](0009-shared-list-queries.md#sorting-and-page-validation). |
| Match IDs on the stored review and keep its `SoftDelete` filter enabled. | A deleted author still matches. Each count and item read checks game system visibility. | PRD 0016, [account deletion](0007-user-deletion.md#attribution-across-retained-histories), and [review configuration](../../src/Unrolld.Data/Configurations/ReviewConfiguration.cs). |
| Reuse the parent tracking helper and review row version. | The route change must not permit a write after parent deletion or overwrite a concurrent review change. | [Existing review write design](0016-game-system-ratings-and-reviews.md#visibility-and-writes). |
| Rename review code and database identifiers. | Matching names identify the same resource in the API, code, and database. The game system relationship stays unchanged. | The user selected both code and database renames. |
| Rename database objects in place. | The migration keeps existing rows, keys, and indexes. Old and new API versions cannot use the same database at the same time. | The user selected all database identifiers and approved PostgreSQL rename statements in the new migration. |

## Components and data

- `Unrolld.Api`: Rename the controller to `ReviewsController` and set the collection route to `api/reviews`. Bind query, body, and route values. Pass cancellation to the service.
- `Unrolld.Business`: Rename the service, interface, mapper, model namespace, and DTOs to use `Review`. Put both optional filters in `ReviewQueryRequest` and keep one `QueryAsync`. Create takes the request alone. Update and delete take the review ID without the game system ID.
- `Unrolld.Data`: Rename the entity to `Review`, the configuration to `ReviewConfiguration`, and the context set to `Reviews`. Keep `GameId`, both foreign keys, the query filter, index definitions, and `xmin` row version.
- Rename related source files, code references, and tests. Update links to renamed files. Do not rename unrelated game system or rating components.

### List query

Validate the request with `RequestValidationHelper`. Start from `Reviews.AsNoTracking()` with `SoftDelete` enabled. Apply an equality predicate for each filter that has a value. If both filters have values, require both predicates to match.

Do not look up the parent or the author separately. Pass the filtered query to `ToPagedResponseAsync` with the existing sort map and `ReviewMapper.ListProjection`. The count and page reads use the same predicates. They remain separate reads and can see different commits. If parent deletion commits before the item query, that query must not return its reviews.

### Review writes

1. Validate POST and PUT bodies before database access. Resolve the actor from `IAuthContext`.
2. For POST, load the active game system from the body ID with `GameTrackingHelper.TrackForWriteAsync`.
3. For PUT or DELETE, load the tracked review by `reviewId` with the existing query filter. Check the existing author or staff permission.
4. For PUT or DELETE, call `GameTrackingHelper.TrackForWriteAsync` with the stored `GameId`.
5. Save the review change and the parent concurrency check in one `SaveChangesAsync` call. Do not change the stored game system or author reference.

If the parent or review is missing or hidden at lookup, return 404. If an overlapping review write or parent deletion invalidates the tracked state, return 409 without a partial change. Keep the existing duplicate review error and full replacement behavior for PUT.

## Contracts and access control

| Route | Permission | Success |
|---|---|---|
| `GET /api/reviews` | Any recognized role. | 200 with `PagedResponse<ReviewListItemResponse>`. |
| `POST /api/reviews` | Any recognized role without a review on the selected active game system. | 201 with `ReviewResponse` and `Location: /api/reviews/{reviewId}`. |
| `PUT /api/reviews/{reviewId:long}` | Author only. | 200 with `ReviewResponse`. |
| `DELETE /api/reviews/{reviewId:long}` | Author or a caller who meets `AppPolicies.RequireModerator`. | 204 without a body. |

The controller uses `AppPolicies.RequireUser` for every action. Staff cannot bypass game system visibility. There is no item GET and there are no nested aliases.

### List request and response

| Input | Behavior |
|---|---|
| `gameId` | Optional `long?` with standard query binding and a positive-ID range. A valid ID selects reviews with that foreign key. |
| `authorId` | Optional `long?` with a positive-ID range. Omission adds no filter. Match the numeric foreign key. |
| `page`, `pageSize` | Keep the existing page rules. The defaults are 1 and 20. The maximum page size is 100. |
| `sortBy`, `sortDirection` | Keep the `CreatedAt` and `Rating` sort fields and both directions. With no selected field, use `CreatedAt Desc`. Break ties by ascending review ID. |

A valid filter with no matches returns 200 with no items and a total count of zero. This applies to unknown authors and missing or hidden game systems.

Keep the page envelope, `id`, `rating`, `text`, `authorId` and `createdAt`. For list items, project `gameId`, `gameName`, `gameLogoId` and an optional directory `author` in the paged query. Use `VisibleDirectoryUsers`. Keep the original `authorId` and omit unavailable authors. Do not change write responses.

### Write requests and failures

POST requires `gameId`, `rating`, and `text`. Use `[Required]` and a positive-ID range on a nullable `long` in `CreateReviewRequest`, as in [the favorite game request](../../src/Unrolld.Business/Models/Users/AddUserFavoriteGameRequest.cs). An omitted, null, or malformed game system ID returns 400. A positive numeric ID that does not identify an active game system returns 404.

PUT still accepts only rating and text as editable fields. DELETE has no request body. An unknown review ID in either item route returns 404. Account and game system visibility rules are unchanged.

Apply the shared [Problem Details contract](0010-api-infrastructure.md#errors-and-validation). Invalid query or body input returns 400. Missing or invalid authentication returns 401. A caller without a recognized role or permission receives 403. Duplicate and concurrent writes keep their existing 409 responses. Match duplicate failures by `IX_Reviews_GameId_AuthorId`.

## Migration and rollout

This is an incompatible HTTP and database change. Add one EF Core migration with the local EF tool. Do not edit existing migrations or change their IDs.

### Database object names

This table records the original review migration. The [numeric baseline](0038-numeric-entity-identifiers.md#migration-and-rollout) uses the current names and numeric keys.

| Name before the review rename | Name after the review rename |
|---|---|
| `GameSystemReviews` | `Reviews` |
| `PK_GameSystemReviews` | `PK_Reviews` |
| `FK_GameSystemReviews_AspNetUsers_AuthorId` | `FK_Reviews_AspNetUsers_AuthorId` |
| `FK_GameSystemReviews_GameSystems_GameSystemId` | `FK_Reviews_GameSystems_GameSystemId` |
| `IX_GameSystemReviews_AuthorId` | `IX_Reviews_AuthorId` |
| `IX_GameSystemReviews_GameSystemId_AuthorId` | `IX_Reviews_GameSystemId_AuthorId` |

Use rename operations in the new migration. The user approved PostgreSQL rename statements for identifiers that EF Core cannot rename directly. Do not drop or recreate the table, keys, or indexes. Do not copy or backfill rows. Use reverse renames in `Down`.

### Client and deployment changes

| Old request | Client change |
|---|---|
| `GET /api/game-systems/{gameSystemId}/reviews` | Use `GET /api/reviews?gameId={gameId}`. A missing or hidden game system now returns an empty page instead of 404. |
| `POST /api/game-systems/{gameSystemId}/reviews` | Use `POST /api/reviews`. Move the game system ID to the `gameId` body field. |
| `PUT` or `DELETE /api/game-systems/{gameSystemId}/reviews/{reviewId}` | Use the same method on `/api/reviews/{reviewId}`. Do not send the game system ID. |

Update client URLs and regenerate OpenAPI clients that use the old schema names. Stop old API instances before startup applies the rename. PostgreSQL must acquire locks for the renames.

For rollback, stop the new instances and reverse the database rename before restarting the old API. Restore compatible clients with the old API. Review data stays unchanged.

## Requirements coverage and verification

Follow [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md).
Keep current review and concurrency cases in [Reviews](../../tests/Unrolld.IntegrationTests/Reviews/). Keep catalog rating summaries in `Games`.

Review forward and reverse rename operations for unchanged rows, keys, and relationships.
Use the shared migrated template and empty-database startup smoke. Do not maintain historical model replicas or routine rename roundtrips.
Check current-schema attribution, retained content, relationships, and duplicate creation through the review API.
No separate data transformation is required by this rename.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0016-AC-01 | Contracts and access control; List request and response. | Check each recognized role, response fields, default order, and a second page with a selected sort. Check invalid inputs. |
| US-0016-AC-02 | Contracts and access control. | Check 401 without valid authentication and 403 without a recognized role. |
| US-0016-AC-03 | List query. | Seed reviews by different authors on two visible game systems. Check unfiltered items and total. |
| US-0016-AC-04 | List query. | Filter for one author with reviews on both systems. Check items and total exclude other authors. |
| US-0016-AC-05 | List query. | Use the game system filter alone, then both filters. Check items and totals. |
| US-0016-AC-06 | List request and response. | Check 200, no items, and zero total for an author filter with no matches. |
| US-0016-AC-07 | List query; Review writes. | Soft-delete a system. Check filtered and unfiltered items and totals as staff. Restore the system and check its preserved reviews. |
| US-0016-AC-08 | List request and response. | Delete an author account. Filter by the original ID and check retained attribution without profile fields. |
| US-0016-AC-09 | List request and response. | Filter by a missing or hidden game system ID. Check 200 with no items and zero total, including for staff. |
| US-0016-AC-10 | Contracts and access control; Migration and rollout. | Send each old nested method to its former route. Check that the endpoint is unavailable and the request does not change stored reviews. |
| US-0016-AC-11 | Review writes; Write requests and failures. | Check POST body targeting and `Location`. Check PUT and DELETE by review ID, missing IDs, permission denials, duplicate creation, and concurrent write failures. |

## Open questions and risks

No design question remains open. Old clients cannot use the nested routes after deployment. Old API instances cannot use the renamed table. General lists can count and sort more rows than single-system lists. Add no index or paging mechanism without evidence that the current query needs one.

## Implementation sequence

1. Rename the review code and update the EF Core model.
2. Add the database rename migration. Update the duplicate review error mapping.
3. Consolidate the list query. Change write binding and routes without changing permissions or concurrency checks.
4. Update callers and tests. Check removed routes, required body fields, retained review data, and duplicate handling. Review migration data safety.
5. Run the required solution checks and live review API checks.
