# User follows — SDD 0030

- Feature: `user-follows`
- Status: Approved
- Approved baseline: Draft Git blob `cac0b09849dfc489895919b9612c20c3a7ad1949`, approved by the user.
- Directory revision: The user selected two filters on the ordinary directory and kept its existing controls.
- Validation revision: The user directed rejection of blank or conflicting follow filters after live verification.
- PRD: [User follows](../prd/0020-user-follows.md).
- PRD source revision: Git blob `f724f1101ae4cadd963dcd21abc8de933bb64741`, which records the follow filter validation revision.
- Codebase inspected at: `217ab35d217e8090b42dcde6a5390e787fb77ba0`.
- Related SDDs: [Project standards](0001-project-standards.md), [user discovery](0006-user-discovery.md), [account deletion](0007-user-deletion.md), [profile favorites](0022-profile-favorite-games.md), [HTTP response caching](0023-http-response-caching.md), and [notifications](0027-notifications.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

A follow connects two accounts in one direction. A new follow and its notification must commit in one transaction. A repeat follow does not send another notification.
Use the owner-write pattern and repeat-request results from `UsersService.ChangeFavoriteGameAsync`. Unlike favorites, a follow has two account participants.
Use `UsersService.QueryAsync` for ordinary list behavior and `NotificationsService.CreateAsync` for notification creation.
This feature stores the relationships that #66 uses. It does not add a feed query, activity events, or push delivery.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use `POST` on the following collection and `DELETE` on a following item. | This matches the owner route pattern and write results for favorites. | The user selected the `POST` contract and then directed repeat requests to match [profile favorites](0022-profile-favorite-games.md#contracts-and-access-control). |
| Use the directed account pair as the primary key. | The pair prevents duplicate rows without a separate ID. A reverse index supports incoming reads and deletion. | The user selected the pair, as in [SDD 0022](0022-profile-favorite-games.md#storage-and-profile-reads). This is a feature-specific composite-key choice under SDD 0001. |
| Use the existing notifications service with an explicit transaction overload. | The service keeps validation and mapping. The caller controls the commit, and the overload does not acquire the recipient lock again. | The user selected the overload and fixed text without a stored username. [SDD 0027](0027-notifications.md#storage-and-internal-creation) remains the standalone creation baseline. |
| Extend the ordinary directory with `following` and `followers` filters. | Both filters reuse directory visibility, item fields, search, sorting, and pagination. They do not add routes or change staff discovery. | The user selected two optional filters. Both true select mutual follows. False excludes accounts with the relationship. |
| Coordinate each account that a follow creation depends on. | A follow cannot survive completed deletion of either participant. A fixed write order prevents competing follow requests from acquiring the same account locks in opposite orders. | Reuse the tracked Identity stamp, atomic write, and bounded retry rules from [SDD 0001](0001-project-standards.md#account-write-coordination) and [SDD 0022](0022-profile-favorite-games.md#validation-and-writes). |

## Components and data

### Storage and reads

Add `UserFollow`, its EF configuration, and `AppDbContext.UserFollows`. Store required `long` IDs `FollowerId` and `FollowedId`.
Use `PK_UserFollows` on `(FollowerId, FollowedId)`. Add a reverse index on `(FollowedId, FollowerId)`.
Use two foreign keys to `User` with `Restrict` on physical deletion. Do not add a follow ID, timestamp, soft-delete flag, or global visibility filter.

Extend `UserQueryRequest` and the ordinary `UsersService.QueryAsync` operation. Reuse `VisibleDirectoryUsers` with one UTC ban-evaluation time per read.
For following, select visible users where the caller is `FollowerId` and the result user is `FollowedId`. Reverse these predicates for followers.
Add a database existence predicate for each true filter and a nonexistence predicate for each false filter. Combine them with the existing filters before pagination.
Keep the ordinary projection, mapper, sort map, and `ToPagedResponseAsync` call. The same predicates apply to the count and item queries.

Extend the existing profile projection to check whether a row connects the authenticated viewer to the profile account. Return the result as `isFollowing`.
Keep the existing profile visibility, links, favorites, and response caching policy. Do not include follow status in directory items.
The saved pair is the handoff to #66. The feed must also enforce the visibility rules for the selected accounts and activity.

### Follow and unfollow writes

Resolve the actor from `IAuthContext`. Use the fresh actor eligibility checks from `ChangeFavoriteGameAsync`: account state, security stamp, recognized role, and current moderation ban.
Validate the caller's input at the service boundary. Use the same positive numeric ID rules as `GetProfileAsync`.

1. Begin an EF transaction. Load and check the actor before looking up the target. Use one UTC ban-evaluation time for the attempt.
2. For follow, load the target with ordinary profile visibility. Advance the two tracked account concurrency stamps in ordinal account ID order. Save one stamp at a time. Do not change security stamps.
3. Check the directed pair after the stamp writes. If the pair exists, return a conflict and roll back the stamp writes.
4. For a new pair, create the notification with the transaction overload. Insert the follow. Save it and commit the transaction.
5. For unfollow, coordinate only the actor account. Find the directed pair without any target visibility check. If the pair is absent, return not found and roll back. Otherwise, delete the pair, save, and commit.

Reuse `UserTrackingHelper.TrackForWriteAsync` for stamp writes. Extend it with an overload for a loaded, tracked user. Keep the current ID overload for standalone notification creation.
Retry `DbUpdateConcurrencyException` at most twice after the first attempt. Roll back, clear tracked state, and repeat eligibility checks before each retry.
This also covers a tracked unfollow that loses its row to target deletion. Do not retry permanent failures or an uncertain commit. Return a safe `409` if concurrency retries fail.

In the account deletion transaction, remove `UserFollow` rows where either ID is the deleted account. Use the existing `ExecuteDeleteAsync` cleanup pattern after the account write.
A ban does not change stored pairs. Unfollow does not change notifications. Account deletion continues to remove notifications for the deleted recipient under SDD 0027.

### Notification overload

Add `CreateAsync(CreateNotificationRequest request, IDbContextTransaction transaction, CancellationToken ct)` to `INotificationsService` and implement it in `NotificationsService`.
Use the same scoped `AppDbContext` in both services. Require the supplied transaction to be the context's current transaction.
The caller checks recipient eligibility and coordinates the recipient account before it calls this overload. The overload does not begin, commit, or roll back the transaction.
Keep the existing `CreateAsync` entry point and its standalone transaction and recipient coordination. Share the validation rules and the code that maps and saves the notification.

Use `NotificationKind.NewFollower`. Set `RecipientId` to `FollowedId` and `Context.ActorUserId` to `FollowerId`. Do not set other context fields.
Use `New follower` as the title and `A user followed you.` as the description. Do not store profile details in either field.
Reuse the notification mapper and clock. Leave `SeenAt` null. The transaction overload saves the notification, but only `UsersService` commits the follow and notification together.

## Contracts and access control

All actions require `RequireUser`. The directory filters use the authenticated caller, not a supplied owner ID. Staff have no exception. Use the existing Problem Details pipeline.

| Method and route | Request and result |
|---|---|
| `POST /api/users/me/following` | Accept `{ "userId": 42 }`. Return `201 Created` with no body for a new follow. Return `409 Conflict` for an existing follow of a visible target. |
| `DELETE /api/users/me/following/{userId}` | Return `204 No Content` after removal. Return `404 Not Found` if no follow exists. Do not check target visibility. |
| `GET /api/users` | Accept optional boolean `following` and `followers` in addition to the current query parameters. True selects accounts with the relationship. False selects accounts without it. Omission leaves the direction unrestricted. Both true select mutual follows. |
| `GET /api/users/{id}` | On `200`, add the boolean `isFollowing`. Keep the existing `404` for a missing, deleted, or currently banned profile. |

Use `[Range(1, long.MaxValue)]` for the numeric POST body ID. Validate the DELETE route ID with `RequestValidationHelper.ValidateId`.
Retain the existing directory response fields, page format, and `no-store` policy. Keep the staff query unchanged.
After the protected-input check, use `OrdinaryUserQueryFilter` to check all supplied follow filter values before model binding. Reject invalid, blank, and conflicting values with `400`. Accept repeated values that agree.
Invalid input and a self-follow return `400`. Missing or invalid authentication returns `401`. The existing policy rejects callers without permission with `403`.
For creation, use the same `404` for missing, deleted, and currently banned targets. Check target visibility before checking for an existing follow.
Map a unique violation for `PK_UserFollows` to the same safe `409` as an existing follow. Do not expose database details.

## Migration and rollout

Generate an additive EF migration, designer, and model snapshot with the local `dotnet-ef` tool. Apply it with the existing startup process.
The migration adds an empty table. It does not backfill relationships or modify accounts or notifications. No separate deployment process is necessary.
The new routes and profile field are additive. An application rollback can leave the table in place. A down migration drops saved follows.

## Requirements coverage and verification

Use [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Reuse the HTTP and PostgreSQL fixtures, `SaveProbe`, and `AsyncGate` where necessary.
Use `UserFavoritesTests` for owner writes and deletion races, `DirectoryTests` for paged visibility, and `NotificationTests` for inbox checks.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0020-AC-01 | Follow and unfollow writes; Contracts and access control. | Follow over HTTP. Check one directed row and no reverse row. Follow in the reverse direction separately. |
| US-0020-AC-02 | Follow and unfollow writes; Contracts and access control. | Check authentication, permission, invalid IDs, self-follow, and identical unavailable results. Check that denied writes leave no rows or notifications. |
| US-0020-AC-03 | Notification overload. | Read the recipient's inbox. Check kind, actor ID, unseen status, and visibility to the recipient only. Mark it as seen through `POST /api/notifications/seen`. Inject a follow-save failure after the notification save and verify both roll back. |
| US-0020-AC-04 | Follow and unfollow writes. | Check `409` on a duplicate follow and `404` on an absent follow. Race two identical follow requests. Check one `201`, one `409`, and only one notification. |
| US-0020-AC-05 | Follow and unfollow writes. | Unfollow an existing banned target. Retain the reverse follow and prior notification. Follow again after the ban ends and check one new notification. |
| US-0020-AC-06 | Storage and reads. | Read the same profile as two viewers. Check the flag before follow, after follow, and after unfollow. |
| US-0020-AC-07 | Storage and reads; Contracts and access control. | Check both directions, mutual follows, false and omitted filters, and caller scope. Check blank and conflicting values. Combine a follow filter with directory search, ID, sort, and paging controls. |
| US-0020-AC-08 | Storage and reads; Follow and unfollow writes. | Verify bans hide entries without removing pairs. Race deletion with follow creation for either account. Check that completed deletion leaves no related pairs. |
| US-0020-AC-09 | Storage and reads; Follow and unfollow writes. | Read committed directed pairs after follow and unfollow. Verify actual feed results separately in #66. |

Review the additive migration for unchanged account and notification data. Use shared startup coverage under [SDD 0014](0014-integration-test-policy.md#migration-and-rollout).
Do not maintain an old schema model for an empty follow table.
Run the required repository checks after implementation. These checks have not run.

## Open questions and risks

- No design question remains open.
- A follow updates two account rows, which can increase contention for popular accounts. Retries are bounded and can end with a conflict.
- Separate list count and item reads can observe different commits, as in ordinary discovery.
- Feed results cannot be verified until #66 provides a feed query.

## Implementation sequence

1. Add the follow entity, EF configuration, and migration.
2. Add the transaction overload and the follow writes. Update the creation contract in SDD 0027.
3. Add deletion cleanup. Update the account deletion inventory in SDD 0007.
4. Add the write routes, ordinary directory filters, and viewer follow status on profiles.
5. Add the focused tests. Run the required checks on the completed build.
