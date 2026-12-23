# Game system rating summary — SDD 0017

- Feature: `game-system-rating-summary`
- Status: Approved
- Approved design: Draft Git blob `d5d80c54f637131ab52db278576100b70ec053f3`, approved by the user.
- PRD: [Game system rating summary](../prd/0010-game-system-rating-summary.md)
- PRD source revision: Approved PRD Git blob `ef6d3db35ba87945a8ea6f976885a5d1c83a6c6b`.
- Codebase inspected at: `ab056793a77974030a7304a4401cf8d1501a020f`.
- Related PRDs/SDDs: [Project standards](0001-project-standards.md#components-and-data), [discovery](0005-game-system-discovery.md#contracts-and-access-control), [list queries](0009-shared-list-queries.md#time-and-consistency), [soft delete](0015-shared-soft-delete.md#reads), [reviews](0016-game-system-ratings-and-reviews.md#visibility-and-writes), [account deletion PRD](../prd/0006-user-deletion.md#business-rules).

## Context and constraints

The catalog list and detail reads return `GameSystemResponse`. The game system create and edit actions also use this type.
The staff recovery list uses `GameSystemRecoveryResponse` for `State=Deleted` and `State=All`.
It includes `deleted_at`. The normal active list does not include this field.

[GameSystemReviewService](../../src/Unrolld.Business/Services/GameSystemReviewService.cs) saves review changes before it returns success.
Review deletion removes the row. Account deletion and game system soft deletion keep review rows.
The summary uses these rows without a separate store.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Calculate on read with EF Core LINQ and PostgreSQL. | Both reads use committed review data. Stored totals would add a migration, a backfill, and changes to each review write. | The user selected calculation on read. |
| Use the same summary projection for sorting and display. | PostgreSQL sorts the same rounded average that the API returns. The list keeps its separate catalog count. | The user confirmed the sorting design. [SDD 0009](0009-shared-list-queries.md#time-and-consistency) defines the count boundary. |
| Apply rating sorts only to the active list. | Recovery queries do not use hidden ratings to order deleted systems. | The user selected active-only rating sorts. |
| Use an optional `ratingSummary` object. | A visible system with no reviews differs from a deleted system. Only the visible system has the object. | The user selected the nested response and confirmed omission for deleted rows. |
| Add the summary only to catalog read responses. | POST and PUT keep their existing response fields. No extra query runs after either write. | The user selected read responses only. |

## Components and data

### Catalog queries

[GameSystemService](../../src/Unrolld.Business/Services/GameSystemService.cs) owns the change. Keep `AsNoTracking()` and pass the request cancellation token.
Keep the current name and state filters. The catalog count query counts matching systems and does not read reviews.
Extend [PagedQueryExtensions](../../src/Unrolld.Business/Services/PagedQueryExtensions.cs) to let the catalog compose the item query before materialization.
Keep the current page envelope, page validation, and query path for other callers.

| Read | Summary projection order |
|---|---|
| List by name or creation time, including the default | Apply the existing sort and select the page before calculating summaries for its visible systems. |
| Active list by rating count or average rating | Calculate the summary values for the matching active systems before ordering and selecting the page. |
| Detail | Apply the existing active lookup by ID before calculating its summary. |

For each system in the projection, PostgreSQL counts retained review rows and calculates their numeric average by `GameSystemId`.
Use a 64-bit count and a nullable decimal average. Do not join to accounts or apply review paging or sorting.
Use the PostgreSQL numeric rounding function through EF Core to round to one decimal place in the projection.
PostgreSQL rounds positive midpoint values up. Use that same projected value for sorting and display. Do not round again after materialization.
A visible system with no reviews has a null average and a count of zero.
Do not load review rows or issue a separate database query for each game system.
The existing review index begins with `GameSystemId`. Do not add an index in this change.

### Rating sort order

For average rating, put rows with an average before rows without one. Then order by the rounded average in the requested direction.
For rating count, order by the count in the requested direction. A count of zero is a normal sort value.
For either sort, append ascending system ID as the last key. Keep the complete ordering in PostgreSQL before applying the page offset and size.

### Mapping

[GameSystemMapper](../../src/Unrolld.Business/Mappers/GameSystemMapper.cs) maps the projected values after the read.
Do not construct a summary for a deleted system, including one returned by a recovery query.

### Consistency and failures

Both GET actions read from the same source. The item or detail statement reads visibility, average, and count from one PostgreSQL statement snapshot.
The next read statement after a successful review write sees the committed change. The five-second allowance does not require waiting or serving old data.
A failed review write does not change the summary. No review write, account deletion, or game system restoration needs a summary update step.
A list count and its item query can see different commits. Separate list and detail requests can also see different commits.
Keep existing error handling. A database failure does not produce an empty or obsolete summary as a substitute.

## Contracts and access control

Keep the routes and roles in [GameSystemsController](../../src/Unrolld.Api/Controllers/GameSystemsController.cs).
Normal list and detail reads require `AppPolicies.RequireUser`. Recovery list states still require `AppPolicies.RequireModerator`.
Normal lists exclude deleted systems. A deleted detail target still returns 404. Restoration makes the existing reviews count again.

| Response | Change |
|---|---|
| `GET /api/game-systems` item for an active system, including in `State=All` | Add `ratingSummary`. Keep all existing fields and page metadata. |
| `GET /api/game-systems/{id}` for an active system | Add the same `ratingSummary`. |
| `State=Deleted` or `State=All` item for a deleted system | Omit `ratingSummary`. Keep `deleted_at` and all other current fields. |
| Game system POST, PUT, DELETE, and restore | No response changes. |
| Review endpoints | No response changes. |

Add an optional summary property to `GameSystemResponse`. Omit that property when it is null, without changing global JSON settings.
Inside a present object, always return both fields. `averageRating` is a JSON number or `null`. `ratingCount` is a JSON integer.

### List sort parameters

Use the existing `SortBy` and `SortDirection` parameters. Match sort keys without regard to case.

| `SortBy` | Direction | Available states |
|---|---|---|
| `Name`, `CreatedAt` | `Asc` or `Desc` | All states for which the caller has access. |
| `RatingCount`, `AverageRating` | `Asc` or `Desc` | `Active` only, including when `State` is omitted. |

With an explicit field and no direction, use `Asc`. Without a field, keep the complete default `Name Asc` order.
For a valid recovery state request, keep the authorization check before the state-specific sort check.
Return 403 to a caller without recovery permission. Return 400 Problem Details to an authorized caller who selects a rating sort for `All` or `Deleted`.
Neither failure reads the catalog or the reviews.

### Summary JSON examples

With reviews:

```json
{ "ratingSummary": { "averageRating": 4.3, "ratingCount": 4 } }
```

Without reviews:

```json
{ "ratingSummary": { "averageRating": null, "ratingCount": 0 } }
```

## Migration and rollout

Use the existing review table, index, and game system deletion state. No schema change, backfill, or additional dependency is necessary.
Deploy with the existing review and soft-delete migrations applied. Older reviews contribute as soon as the new read code runs.
The GET change adds one optional property and two accepted sort keys. Routes, existing query options and fields, and write responses stay unchanged.
Application rollback removes the summary field and rejects the new sort keys. It leaves reviews and deletion state unchanged.

## Requirements coverage and verification

These are planned checks. Use [SDD 0013](0013-unit-test-policy.md) for mapper tests and [SDD 0014](0014-integration-test-policy.md) for PostgreSQL HTTP tests.
Reuse setup from [DiscoveryTests](../../tests/Unrolld.IntegrationTests/GameSystems/DiscoveryTests.cs) and [GameSystemReviewTests](../../tests/Unrolld.IntegrationTests/GameSystems/GameSystemReviewTests.cs).

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0010-AC-01 | Contracts and access control | Check both GETs through HTTP for recognized roles. Check that unauthorized requests keep the existing failures. |
| US-0010-AC-02 | Catalog queries; Mapping | Add ratings 3, 4, 5, and 5 and a review for another system. Read different review pages, including an empty page. Check 4.3 and 4 in both catalog responses. |
| US-0010-AC-03 | Consistency and failures | Check both GETs immediately after each successful review write, including staff removal. Check that a rejected write leaves the summary unchanged. |
| US-0010-AC-04 | Mapping; Contracts and access control | Verify the JSON contains `averageRating: null` and `ratingCount: 0` before the first review and after removal of the last one. |
| US-0010-AC-05 | Catalog queries; Mapping | Compare values and JSON types on both routes. Check rounding at 4.25 and on both sides of that midpoint in PostgreSQL. |
| US-0010-AC-06 | Catalog queries | Delete the author's account through the API. Verify that both GETs still show the same count and average. |
| US-0010-AC-07 | Catalog queries; Contracts and access control | Soft-delete a system. Check normal list exclusion, detail 404, and no summary in staff `Deleted` or `All` results. Restore it and check the retained values in both GETs. |
| US-0010-AC-08 | Rating sort order; List sort parameters | Sort by count in both directions. Include zero, equal counts, a deleted system, and a name filter. Check the order and ID ties across pages of size one. |
| US-0010-AC-09 | Rating sort order; List sort parameters | Sort by average in both directions. Give a lower ID to a system with a higher raw average that rounds to the same value. Check ID ties and unrated systems last across pages. |
| US-0010-AC-10 | List sort parameters | Try both rating keys for `All` and `Deleted`. Check staff 400 and ordinary User 403. Verify that neither failure reads catalog or review rows. |

Check that the catalog count has no review aggregate and that the page uses one statement for items and summaries.
Verify the new sort keys with mixed case and no explicit direction. Keep the existing tests for default name ordering and creation-time sorting.
Verify the mapper for absent and present summaries without a database.
Use the existing [query gates](../../tests/Unrolld.IntegrationTests/GameSystems/ConcurrentCatalogTests.cs) to check deletion between count and item reads.
Check that catalog POST and PUT still omit `ratingSummary`.

## Open questions and risks

- EF Core must translate the summary projection to PostgreSQL. The planned provider tests must verify this before release.
- Rating sorts aggregate reviews for all matching active systems before selecting the page. They can cost more than name or creation-time sorts.
- Inspect the PostgreSQL query plan with representative data before release. Revisit stored totals in a separate design review if measured read cost is too high.
- The list count and page may disagree when catalog writes overlap the read. This is existing behavior.

## Implementation sequence

1. Add the optional summary DTO and explicit mapper support.
2. Add the shared summary projection for the catalog page and detail queries.
3. Add the rating sort keys, recovery-state validation, and PostgreSQL ordering before page selection.
4. Verify the response shape, visibility, sorting, and query plan with the planned checks.
5. Deploy the read change without a schema migration.
