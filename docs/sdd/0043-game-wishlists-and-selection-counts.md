# Game wishlists and selection counts — SDD 0043

- Feature: `game-wishlists-and-selection-counts`
- Status: Approved
- Approved design: The user approved draft Git blob `6d41f8c032477be547517fe62952de406952d15b` and authorized implementation.
- Task: [Unrolld #90 (Vikunja 319)](https://todo.laufin.xyz/tasks/319).
- PRD: [Game wishlists and selection counts](../prd/0032-game-wishlists-and-selection-counts.md).
- PRD source revision: Git blob `636889b9cf9a1395edfe54d45a0a82759a033153`.
- Codebase inspected at: `2c2902741163408e95ddc0538d3abb52473766c3`.
- Related PRDs/SDDs: [Project standards](0001-project-standards.md), [account deletion](0007-user-deletion.md#deletion-inventory-and-invariants), [shared list queries](0009-shared-list-queries.md), [catalog rating summary](0017-game-system-rating-summary.md), and [profile favorite games](0022-profile-favorite-games.md).

## Context and constraints

`UsersService` owns profile reads, favorite writes, and account deletion cleanup. `GameService` owns catalog queries and rating aggregates. Extend these services without a new query layer.

The wishlist uses the same visibility and write rules as favorites. Catalog counts use saved selections, not the profiles visible to the reader. A ban therefore changes profile visibility but not the counts.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use a separate wishlist table and owner-only routes. | The new table follows the favorite selection model. It does not move existing data or change favorite routes. | The user selected a separate wishlist table and the write contract from [SDD 0022](0022-profile-favorite-games.md#contracts-and-access-control). |
| Return two top-level count fields on catalog reads. | Each field is directly available. The response omits both fields for deleted games and catalog writes. | The user selected top-level fields instead of a nested summary. |
| Count saved rows on read. | The catalog uses current committed data. Stored totals would require a backfill and coordination with each selection change and account deletion. | The user selected calculation on read, following [SDD 0017](0017-game-system-rating-summary.md#catalog-queries). |
| Reuse catalog filters, sort validation, and shared pagination. | Counts change the selected order, not the set of matching games. No separate result count or paging contract is necessary. | [PRD 0032](../prd/0032-game-wishlists-and-selection-counts.md#business-rules) and [SDD 0009](0009-shared-list-queries.md#sorting-and-page-validation). |

## Components and data

### Wishlist storage and profile reads

Add `UserWishlistGame`, its EF configuration, and `AppDbContext.UserWishlistGames`. Store `UserId` and `GameId` as required `long` foreign keys. Store `AddedAt` as a UTC timestamp.

Use the favorite table precedent for the composite primary key `(UserId, GameId)`. Name the constraint `PK_UserWishlistGames`. Use restricted deletion and the EF foreign-key index on `GameId` for catalog counts. Keep the existing favorite `GameId` index.

Apply the named `SoftDelete` filter to wishlist rows with the same game deletion predicate as favorites. An account ban does not delete or change selections.

Extend the existing no-tracking split profile projection and `UserMapper`. Select each wishlist item's `GameId` and current game name and logo reference. Order by `AddedAt` descending, then by `GameId` ascending. Do not load file contents or metadata.

### Wishlist writes and account deletion

Extend `UsersController`, `IUsersService`, and `UsersService`. Use DataAnnotations for the required positive `gameId` in the add request. Call `RequestValidationHelper.Validate` before database access.

Reuse the favorite write transaction in `UsersService`. Share the owner eligibility, account stamp retry, and game tracking steps. The selected operation changes only its own table.

1. Require `RequireUser`. Resolve the owner and security stamp from `IAuthContext`.
2. Reload owner eligibility in the transaction. Check the stored security stamp, role, deletion state, and active bans.
3. Save the tracked account stamp, then track the active game with `GameTrackingHelper.TrackForWriteAsync`.
4. Insert one wishlist row or delete the matching row for that owner and game. Save and commit the transaction.

Use the favorite retry policy: retry only the account stamp concurrency failure, with at most three total attempts. Clear tracked state and reload eligibility before a retry. Do not retry a catalog conflict or an uncertain commit.

In the account deletion transaction, delete the owner's wishlist rows after the account write acquires its lock. Disable only the named `SoftDelete` filter for cleanup, so hidden game rows are removed. Keep favorite cleanup unchanged. Game soft deletion does not remove either selection.

### Catalog counts, sorting, and consistency

Extend the catalog read projection for list items and detail. Use EF Core `LongCount` in PostgreSQL for each selection type, scoped by `GameId`. The primary keys permit at most one row per user for each type. Do not join to the user directory or apply ban visibility.

Use the existing catalog query before sorting. Keep the active state, name, and tag filters. For a count sort, order the matching games by the selected aggregate and then by ascending game ID. Apply this order before the offset and limit. Reuse the existing custom-order pagination overload for the new sorts rather than adding a separate page implementation.

Keep the result total on the filtered games query without selection aggregates. For name and creation-time sorts, keep page selection before the count projection. The rating-sort path still returns both selection counts, without changing its order or rating rules.

Compute both counts for each returned active game in the catalog item or detail query. Use the same row scope for the sort value and the response value. Do not load selection rows into memory or issue a query per game.

Separate catalog reads can see different commits. The existing total and item queries do not share a snapshot. After a selection write commits, the next query reads the current counts. No cache or background update applies.

## Contracts and access control

| Method and route | Request and result |
|---|---|
| `GET /api/users/{id}` | Keep `RequireUser`, the existing profile visibility rules, and `no-store`. Add a `wishlist` array on success. Do not add it to user directory responses. |
| `POST /api/users/me/wishlist` | Require `RequireUser`. Accept `gameId` in the JSON body. Return `201 Created` without a body. |
| `DELETE /api/users/me/wishlist/{gameId:long}` | Require `RequireUser`. Use the route game ID. Return `204 No Content`. |
| `GET /api/games` | Add `favoriteCount` and `wishlistCount` to active entries. Accept `FavoriteCount` and `WishlistCount` as active-list sort keys. |
| `GET /api/games/{id:long}` | Add the same fields to the active game detail. Keep the existing missing-game result. |

The `wishlist` array contains objects with `gameId`, `name`, and `logoId`. Return `logoId: null` without a logo and `wishlist: []` when no entries are visible. Keep existing favorite fields unchanged.

Use the existing Problem Details pipeline. Invalid add input returns `400`. Missing or invalid authentication returns `401`. Missing permission returns `403`. Missing or soft-deleted games and removal of an absent wishlist entry return `404`. Map the unique violation for `PK_UserWishlistGames` to a safe `409`.

The two counts are nonnegative JSON integers, including zero. Use nullable 64-bit response fields with per-field null omission. Omit both fields for deleted recovery entries and catalog write responses. An active entry in `State=All` still includes both counts.

For [WEB-42](../prd/0035-mobile-web-frontend.md#acceptance-criteria), extend `GameQueryRequest` with optional positive `favoriteUserId` and `wishlistUserId`.
Allow only one of these filters and only for active games. Reject invalid combinations with `400`.
Use `VisibleDirectoryUsers` in the query. Missing, deleted and banned profiles yield the same empty result. Staff have no exception.
Filter by the selected user's saved entries before counting, sorting and paging. Keep name, tag and existing sort options.
Accept `AddedAt` only with a selection filter. Sort by the selected row's `AddedAt`, then ascending game ID.
Use the existing custom-order page helper. Do not return selection timestamps or change the profile arrays.

Use case-insensitive sort key lookup and the existing `Asc` and `Desc` directions. Without `SortBy`, keep the complete default `Name Asc` order. Keep the existing authorization check for `State=All` and `State=Deleted` before sort validation. Reject either count sort for those states with `400` when the caller has recovery access.

## Migration and rollout

Generate the additive migration, designer, and snapshot with the local `dotnet-ef` tool. Startup applies the migration through the existing process. The migration adds an empty wishlist table. It does not backfill or modify favorite rows. Existing favorites contribute to counts immediately.

The API adds fields, two actions, and two sort keys. It does not remove fields or change existing write contracts. An application rollback can leave the wishlist table in place. The down migration drops the wishlist table and removes saved wishlist entries.

## Requirements coverage and verification

Use [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Reuse existing profile, catalog, and deletion fixtures. These checks are planned.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0032-AC-01 | Wishlist writes and account deletion | Add and remove a wishlist entry while a favorite for the same game remains. Check the owner boundary and successful statuses. |
| US-0032-AC-02 | Contracts and access control | Check invalid input, unauthorized writes, absent removal, unavailable games, and repeated additions. Race two identical adds and check one saved row. |
| US-0032-AC-03 | Wishlist storage and profile reads | Compare owner and reader results, empty lists, current game fields, and order with equal addition times. |
| US-0032-AC-04 | Contracts and access control | Check anonymous and unavailable profile reads. Check that user directory responses do not contain wishlist entries. |
| US-0032-AC-05 | Catalog counts, sorting, and consistency | Compare list and detail counts for zero, different owners, and one owner present in both selections. |
| US-0032-AC-06 | Catalog counts, sorting, and consistency | Read counts after both kinds of writes and after a rejected addition. Check that only the applicable count changed. |
| US-0032-AC-07 | Wishlist storage and profile reads; Contracts and access control | Soft-delete and restore a selected game. Check wishlist visibility, recovery response fields, and restored counts and order. |
| US-0032-AC-08 | Wishlist writes and account deletion | Check that bans retain counts. Delete an account with active and hidden selections. Check that no wishlist rows remain and active counts decrease. |
| US-0032-AC-09 | Catalog counts, sorting, and consistency | Verify both keys and directions in PostgreSQL with name and tag filters, zero counts, ties, and page boundaries. |
| US-0032-AC-10 | Contracts and access control | Check default order, both recovery states, and unchanged authorization. Keep rating sort coverage and check count omission on catalog write responses. |

Review the generated migration and PostgreSQL query plan for default and count-sorted reads. Run the repository checks and focused standalone HTTP verification on the final build.

## Open questions and risks

- No design choice remains open.
- A count sort reads selection rows for matching games before it selects the page. Check that PostgreSQL can use the game-reference indexes.
- The wishlist adds another collection to the split profile read. Long lists increase response size and separate reads can see different commits.

## Implementation sequence

1. Add the wishlist entity, EF configuration, and generated migration.
2. Add the profile projection, response mapping, and owner write actions.
3. Extend account deletion cleanup and its design inventory.
4. Add catalog count projection, sort keys, and recovery list validation.
5. Verify the PostgreSQL queries, focused tests, and standalone HTTP scenarios.
