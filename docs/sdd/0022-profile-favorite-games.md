# Profile favorite games — SDD 0022

- Feature: `profile-favorite-games`
- Status: Approved
- Approved design: Draft Git blob `b5f067bb4cab56dd97eb0d51603a5effdfe6298d`, approved by the user.
- PRD: [Profile favorite games](../prd/0015-profile-favorite-games.md).
- PRD source revision: Git blob `a1d273c1855f4fff31a2a4a039cc395c545b98ba`.
- Codebase inspected at: `940233e407c72c904aea658798edd8134fb1e942`.
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [account access](0002-account-access.md#account-concurrency-and-atomic-writes); [user deletion](0007-user-deletion.md); [soft delete](0015-shared-soft-delete.md); [reviews](0016-game-system-ratings-and-reviews.md); [tags](0020-game-system-tags.md); [user profiles](0021-user-profiles.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

The existing profile shows all visible favorites in one array. There is no pagination, count, or limit. Directories and catalog responses do not change.
The account owner can add or remove one game system at a time. No staff access exception applies.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Read favorites in the existing profile. Use `/api/users/me/favorites` for writes. | The profile needs no separate read. The authenticated owner supplies no account ID. | User selected the existing profile and the owner-only route pattern from profile pictures. |
| Use one row per favorite with the primary key `(UserId, GameId)`. | The two references identify one selection and prevent duplicate rows without a separate generated key. | User selected a composite key as a feature-specific exception to [SDD 0001](0001-project-standards.md#entities-and-persistence). |
| Use a profile projection with split queries. | This avoids multiplying favorite, role, and link rows. The separate reads do not share a snapshot. | User confirmed the per-query approach from [SDD 0020](0020-game-system-tags.md#reads-and-filtering). |
| Reuse the named game system soft-delete filter. | Regular reads and writes do not see deleted games. Account deletion must include favorites for hidden games. | User confirmed the existing [review filter](0016-game-system-ratings-and-reviews.md#visibility-and-writes) and deletion-only bypass. |
| Reuse both tracked concurrency checks in one transaction. | The account and catalog updates can wait for another write to the same row. No handwritten SQL is necessary. | User selected the account stamp from [SDD 0021](0021-user-profiles.md#replacement-and-deletion) and the catalog check from [SDD 0020](0020-game-system-tags.md#writes-and-concurrency). |
| Reuse tag results for successful writes and the review absence result for removal. | The existing profile returns current game details. No favorite item read or response body is necessary. | User confirmed `201` and `204` without bodies, `409` for a duplicate, and `404` for unavailable games and absent favorites. |

## Components and data

### Storage and profile reads

Add `UserFavoriteGame`, its EF configuration, and `AppDbContext.UserFavoriteGames`. Store required `UserId` (`long`), `GameId` (`long`), and `AddedAt` (UTC timestamp).
Use required foreign keys to `User` and `Game`, without cascade deletion, as for reviews. Neither parent is physically removed by its delete operation.
Name the composite primary key `PK_UserFavoriteGames`. Do not add a favorite ID, deletion flag, or client version.
Register `SoftDelete` on the favorite entity with the predicate `Game.DeletedAt == null`, as for reviews.

Extend `UsersController`, `IUsersService`, and `UsersService`. Keep account and catalog persistence in the existing service and EF Core layers.
Keep the `VisibleDirectoryUsers` query, its UTC ban-evaluation time, and exact ID match. Extend the no-tracking projection to include favorites.
Use `AsSplitQuery()` for this projection only. Select the current game system ID, name, and logo reference. Do not load file contents or metadata.
Sort by `AddedAt` descending and `GameId` ascending. Do not expose the timestamp or add page controls to the profile response. Use the [catalog filters](0043-game-wishlists-and-selection-counts.md#contracts-and-access-control) for the paged web tab.

### Validation and writes

Require a `gameId` in the add body. Use `[Required]` on a nullable `long` with a positive-ID range in the request DTO and `RequestValidationHelper.Validate` at the service boundary.
Bind the remove ID from the `:long` route. A positive numeric ID with no matching active game system uses the existing not-found path.

1. Require `RequireUser`. Resolve the owner ID from `IAuthContext`, not from the route or body.
2. Start an EF transaction. Load fresh tracked owner state and current roles. Do not reuse the account loaded during authentication.
3. Compare the request security stamp with the stored stamp. Expose the existing claim to the service through `IAuthContext`. Do not expose it in responses or logs.
4. Deny an unavailable owner, stale proof, a current ban, or the absence of a recognized role. Perform these checks before the game lookup.
5. Update only the Identity `ConcurrencyStamp`. Save it inside the transaction before changing the favorite. Do not change the security stamp.
6. Load the active game with `GameTrackingHelper.TrackForWriteAsync`. This adds the existing `DeletedAt` concurrency check to the save.
7. For an add, insert one row with the current UTC time. Let the primary key reject duplicates. For removal, require and delete the row for this owner and game.
8. Save and commit. A failure rolls back the account stamp, catalog token write, and favorite change together.

Retry only an account stamp concurrency failure, with at most three total attempts. Roll back, clear tracked state, and repeat all eligibility checks before retrying.
A catalog token conflict returns `409` without retry. Do not retry permanent failures or an uncertain commit. Return a safe `409` if account retries fail.

In the existing account deletion transaction, delete favorites after the account write acquires its lock. Disable only `SoftDelete` for this cleanup.
Do not expose the unfiltered rows. Ban and game system deletion do not change favorite rows. Restoration preserves `AddedAt`.

## Contracts and access control

| Method and route | Request and result |
|---|---|
| `GET /api/users/{id}` | Keep `RequireUser` and the existing profile fields. Apply the shared [`no-store` policy](0023-http-response-caching.md#current-unrolld-route-policies). On `200`, add a `favorites` array. Keep the same `404` for a missing, deleted, or currently banned profile. |
| `POST /api/users/me/favorites` | Require `RequireUser`. Accept JSON with `gameId`. Return `201 Created` without a body. |
| `DELETE /api/users/me/favorites/{gameId:long}` | Require `RequireUser`. Take the game system ID from the route. Return `204 No Content`. |

Each favorite contains `gameId`, `name`, and `logoId`. Return `logoId: null` without a logo and `favorites: []` when the list is empty.
Keep the existing Problem Details pipeline. Invalid add input returns `400`. Missing or invalid authentication returns `401`. Missing permission returns `403`.
A missing or soft-deleted game returns the same `404` for either write. An absent favorite for an active game also returns `404` on removal.
Map a unique violation for `PK_UserFavoriteGames` to a safe `409`. Do not expose database details.

## Migration and rollout

Generate an EF migration, its designer, and the updated model snapshot with the local `dotnet-ef` tool. Use the existing startup migration process.
The migration adds an empty table. It does not backfill favorites or change existing account or game data.
The API adds a profile field and two actions. An application rollback can leave the table in place. A down migration removes saved favorites.

## Requirements coverage and verification

Use [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Reuse profile, catalog, and account deletion fixtures. Check saved rows with a fresh PostgreSQL context.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0015-AC-01 | Storage and profile reads; Contracts and access control. | Compare owner and reader results. Check the item fields and current name and logo after catalog changes. Check `CacheControl.NoStore`. |
| US-0015-AC-02 | Contracts and access control. | Verify unauthenticated and unauthorized responses. Compare missing, deleted, and banned profile results, including staff reads. Check that neither directory adds favorites. |
| US-0015-AC-03 | Validation and writes. | Add distinct game systems with the same name. Remove one. Verify that only the selected row changes and the caller is always the owner. |
| US-0015-AC-04 | Validation and writes; Contracts and access control. | Check invalid input, access failures, duplicate addition, absent removal, and writes for unavailable games. Race identical adds and verify one row. Race a write with catalog deletion. |
| US-0015-AC-05 | Storage and profile reads. | Check full and empty arrays, equal timestamps, and newest-first order. Verify that a list longer than the catalog default page is not truncated. |
| US-0015-AC-06 | Storage and profile reads; Validation and writes. | Soft-delete a saved game. Verify omission, then restoration in the original order without reinsertion. |
| US-0015-AC-07 | Validation and writes. | Ban and lift a ban without removing rows. Delete an account with active and hidden favorites. Race deletion with addition and verify no favorites survive deletion. |

Review the additive migration for data safety. Use shared startup coverage under [SDD 0014](0014-integration-test-policy.md#migration-and-rollout).
Keep favorite retention and deletion checks in `Users`, without a historical schema replica.
Verify split query translation and the named filter bypass in PostgreSQL.
Run repository checks and independent live HTTP verification against the completed build. These checks are planned.

## Open questions and risks

- No design choice remains open.
- Large favorites lists increase profile response size. The PRD expressly excludes pagination or a cap.
- Split queries can observe different commits during an overlapping change. They do not provide a profile-wide snapshot.
- The catalog token checks that the game is active at the write. It does not detect a complete delete-and-restore cycle between lookup and save.

## Implementation sequence

1. Add the favorite entity, EF configuration, and generated migration.
2. Add the profile projection, DTOs, and mapping.
3. Add the owner actions, coordinated service writes, and error mapping.
4. Add account deletion cleanup. Update the existing deletion inventory.
5. Add the focused tests. Run the required repository checks and independent live verification.
