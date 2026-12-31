# Personal yearly play recap — SDD 0045

- Feature: `personal-yearly-play-recap`
- Status: Approved baseline with user-selected v3 web viewer and responsive list placement.
- Approved design: The user approved draft Git blob `330b8662914f65bb6c401453b3d130414c40cf5d` and authorized implementation.
- Task: [Unrolld #80 (Vikunja 309)](https://todo.laufin.xyz/tasks/309).
- PRD: [Personal yearly play recap](../prd/0034-personal-yearly-play-recap.md).
- PRD source revision: Working Git blob `76666ff40a0bfbc72ce0a14ec2fb540c13712698`.
- Codebase inspected at: `df5698f7408e7958874cd94dbdd4b1e82bf014c7`.
- Related SDDs: [Project standards](0001-project-standards.md), [account deletion](0007-user-deletion.md), [shared list queries](0009-shared-list-queries.md), [notifications](0027-notifications.md), [scheduled jobs](0028-scheduled-jobs.md), [instance time zone](0029-instance-time-zone.md), [session accounting](0039-automatic-campaign-session-accounting.md), [profile statistics](0042-profile-statistics.md), and [game wishlists](0043-game-wishlists-and-selection-counts.md).

## Context and constraints

`CampaignService.GetUserPlayStatisticsAsync` is the closest play query. Reuse its campaign scope and `CampaignSessionQueryExtensions.SessionProjection`. Add reporting dates and more metrics for the recap. Do not change the all-time read.

`CampaignSessionGenerationJob` is the scheduling precedent. Reuse its startup and daily attempts, timeout, and failure handling. Recaps catch up by issue year, not by replaying job ticks.

`NotificationsService.CreateAsync` already accepts a transaction. Reuse that overload to save each recap and notification together. `NotificationsController.Query` and `NotificationsService.QueryAsync` provide the owner-only list precedents.

Favorites, wishlist entries, and reviews already have date fields. Query these records at generation. Do not copy records, add history tables, or change catalog and review writers.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Store one JSON snapshot per user and year. | The API reads all metrics together. Keep ownership and year filters on scalar columns. Do not add tables for each metric. | The user selected one JSON snapshot. |
| Store ranked IDs and scores, not display names. | A name change does not alter the snapshot. Clients use existing access rules to resolve names. | The user selected IDs and scores. |
| Use one progress row and run at startup and daily. | The row distinguishes a new instance from a resumed issue, including issues with no eligible accounts. No scheduler table or job history is necessary. | The user selected both options. Reuse SDD 0028. |
| Use existing rows for catalog additions and review creations. | The query cannot count removed selections or deleted reviews. No backfill or new capture is necessary. | The user selected existing records only. |
| Use one owner-only list. Open a notification with the year filter. | The notification can open its issue without a separate detail route. | The user selected `GET /api/recaps` with the caller from the auth context and default pagination. |

## Components and data

### Stored data

- Add `UserRecap` with an identity `Id`, required `UserId`, `Year`, `PeriodStartDate`, `PeriodEndDateExclusive`, `GeneratedAt`, and `Metrics`. Use the existing numeric user key and add a restrictive user foreign key.
- Add a unique index on `(UserId, Year)`. Store period boundaries as dates and `GeneratedAt` as a UTC timestamp. The read uses the saved dates, not the current schedule.
- Map `Metrics` to PostgreSQL `jsonb`. Use `System.Text.Json` to serialize the typed metrics in Business. The entity holds the JSON payload. Read it into the response type, not a quoted JSON string.
- Add one `YearlyRecapProgress` row with an identity key, `FirstIssueYear`, and `NextIssueYear`. The recap job is its only writer. No row means the feature has not initialized its first issue.

### Schedule and progress

Run `YearlyRecapJob` in `Unrolld.Jobs`. Register it with `AddJobs()`. Call the scoped recap service after startup migrations. Use the existing daily job's 30-second limit and 24-hour delay after an attempt ends. Use `TimeProvider` for the clock and delay. On failure, wait until the next regular attempt or host restart. Do not add an immediate retry.

1. Read the progress row at the start of the attempt. If missing, set both years to the instance's current year or 2027, whichever is later. Save this row before processing users.
2. Calculate the planned first Friday of December for `NextIssueYear`. Stop if the instance date is before that Friday.
3. Use December 1 of the preceding year as the start for `FirstIssueYear`. For other issues, use the preceding issue's planned first Friday. Use the current issue's planned Friday as its exclusive end.
4. Select missing owners in ascending account ID batches. Use the existing queue precedent of ten IDs per batch. Process each owner in a separate transaction.
5. When no eligible owner lacks a recap, advance `NextIssueYear`. Repeat if another issue is due and the attempt has time left. Apply the same advance when the issue has no eligible owners.

Use `InstanceCalendarHelper` and the registered instance zone. For UTC timestamp queries, convert both local period boundaries with Noda Time at the start of each date. Compare with `>= start` and `< end`. Select a session directly by its stored local date. Do not shift dates for a late run.

Eligible users have `CreatedAt` before the planned end instant and no deletion date. Do not filter by activity, current bans, or current membership. Use the unique recap key in the missing-owner predicate. After interruption, query missing owners again. Do not rely on a saved batch offset or notification state.

### Metrics queries and calculation

Build the feature queries in the scoped recap service. Use no-tracking EF Core reads. Use the existing account-to-campaign scope, then the bounded date filter and shared `SessionProjection`. Keep only held sessions with the owner in `CoveredUserIds`. Select the date, campaign ID, game ID, historical master ID, and covered user IDs. Do not load full campaign, session, or user entities for metrics.

| Metric group | Calculation |
|---|---|
| `playActivity` | Count credited sessions, distinct catalog games, and distinct campaigns. Group by game ID and campaign ID for their session rankings. Count the retained game ID even when the catalog entry is hidden. |
| `sessionRoles` | Count a master session when the historical master is the owner. Count all other credited sessions as player sessions. Rank a master only when that master is also covered and the owner is a player. |
| `sharedPlay` | For each credited session, use the other covered account IDs. Count distinct other accounts and rank them by shared session count. Do not check their current membership or account visibility. |
| `calendarActivity` | Group by calendar year and month. Return months in ascending order, including zeroes. Select all months tied for the highest positive count. Count active months. Divide the session count by the number of reporting days divided by seven. Do not round for display in the service. |
| `catalogInterests` and `reviews` | Count distinct `GameId` values by `AddedAt` in each existing selection table. Count existing review rows by `CreatedAt`. Use the owner's ID and the UTC bounds. Disable only the catalog soft-delete filter for these count queries so hidden but retained records still count. Do not return the underlying records. |

For the week streak, map each credited date to its Monday. Count consecutive distinct Mondays separated by seven days. Count partial boundary weeks only if the input includes a credited date in the period. Return zero with no qualifying date.

For tags, query the current visible catalog tags for distinct credited game IDs. Group by tag value and count distinct game IDs in PostgreSQL. Keep the catalog visibility filter for tag values. A hidden game still counts as a played game, but its tags do not enter the ranking.

For every ranking, sort counts from highest to lowest. Assign one consecutive position per distinct count. Keep positions 1 through 3, or 1 through 5 for tags. Include all ties at the last position. Within a tie, sort by ascending numeric ID or ordinal tag value. Return empty lists and zero totals when no input qualifies.

### Atomic save and deletion

1. Begin a transaction for one user. Recheck eligibility and the unique recap key. Skip a deleted, ineligible, or already processed account.
2. Use `UserTrackingHelper.TrackForWriteAsync` for the owner, as for notification creation. This coordinates with account deletion without changing the security stamp.
3. Calculate the metrics. Store the JSON, issue year, boundaries, and UTC generation timestamp. Save to obtain the recap ID.
4. Call the notification transaction overload for `YearlyRecapReady`. Commit only when both saves succeed.

Use the existing database isolation and transaction conventions. Different queries can see source commits during generation. The stored output does not change after commit. Keep the change tracker bounded between owners. On failure, roll back the current owner's transaction and leave the issue pending. A retry skips committed recaps. It does not recreate notifications that the inbox has since removed.

Extend `UsersService.DeleteAsync` to delete the owner's recap rows in the account deletion transaction after the account write. The existing cleanup deletes their notifications. No change applies to other owners' stored snapshots or campaign history.

## Contracts and access control

### Recap list

`GET /api/recaps` requires `RequireUser` and returns `Cache-Control: no-store`. Resolve the owner from `IAuthContext`. Do not accept an owner ID. Staff have no exception. The read does not call calculation or job methods.

Accept `page`, `pageSize`, and optional `year`. Default to page 1 and 20 items per page. Follow `CampaignInvitationQueryRequest` and SDD 0009 for page validation. Validate `year` as a calendar year from 1 through 9999 before database access. Apply the owner and optional year predicates before calling the shared page helper. Sort by `Year` descending with the shared ID tie-breaker. Do not expose sort controls.

Return `200` with `PagedResponse<UserRecapResponse>`, including for no matches. An invalid request returns `400`. Apply existing `401` and `403` handling. The item fields are `id`, `year`, `periodStartDate`, `periodEndDateExclusive`, `generatedAt`, and `metrics`.

| Metrics field | Child fields |
|---|---|
| `playActivity` | `sessionCount`, `gameCount`, `campaignCount`, `topGames`, `topCampaigns`, `topTags`. |
| `sessionRoles` | `masterSessionCount`, `playerSessionCount`, `topMasters`. |
| `sharedPlay` | `coPlayerCount`, `topCoPlayers`. |
| `calendarActivity` | `monthlySessions`, `mostActiveMonths`, `activeMonthCount`, `averageSessionsPerWeek`, `longestWeekStreak`. |
| `catalogInterests`, `reviews` | `favoriteAdditionCount`, `wishlistAdditionCount`; `reviewCount`. |

A ranking item contains `position`, `count`, and the applicable `gameId`, `campaignId`, `userId`, or `tag`. A monthly item contains `year`, `month`, and `sessionCount`. A most-active month contains `year` and `month`. Counts use 64-bit integers; calendar values and positions use integers. Do not return saved or current usernames, profile data, or game and campaign names. Clients can resolve currently permitted names separately.

### Recap-ready notification

Extend `NotificationKind`, `NotificationContext`, the notification entity and mapper, and `RequestValidationHelper`. Require `recapId` and `year` for `YearlyRecapReady`. Do not accept an actor or campaign context for this kind. Keep the actor requirement for existing kinds. Reject recap fields for every other kind. Keep context as nullable scalar columns with local JSON omission as in SDD 0027.

Use the existing inbox text limits and notification retention. The stored kind name fits the existing limit. No new notification route or delivery channel applies. The client can open `GET /api/recaps?year=<year>` from the notification context.

### Web list and viewer

Reuse `ProfilePage`, `LoadState`, `Pager`, and the responsive column pattern in `CampaignPage`. On wide screens, size the statistics column to its content and limit the recap column width. Mount the list only on the owner's Statistics tab. Load its page separately from the statistics. A recap list error must not hide the statistics.

Open `/recaps/:year` from the list and the recap-ready notification. Request `GET /api/recaps?year=<year>` through the shared authenticated client. Keep the return targets local: Statistics or Notifications. Give the back arrow an accessible name. Render the card counter as text, not as a control. Use the saved period boundaries. Display the last included date, not the exclusive end.

Use artwork from the v3 handoff without demo data. Render the stored metrics in Vue. Keep all ranked entries, including ties that need more than one card. Resolve display names and images through the existing protected reads. Use an unavailable label and neutral art when the resources cannot be read. Do not cache private results or protected media. Use SVG for the displayed card and export only that card to a 1080 × 1800 PNG in the browser. Do not add an upload or sharing route.

## Migration and rollout

Generate an additive migration with the local `dotnet-ef` tool. Add the recap and progress tables and two nullable notification columns. Keep current rows and notification kinds unchanged. Do not backfill, copy application data, or seed any recap.

The API applies the migration before the hosted job starts. The job saves only its progress row before the first issue is due. No separate process, new deployment option, or package is necessary. An application rollback can leave the new tables in place; do not apply a down migration to a database that must retain recaps.

## Requirements coverage and verification

Reuse PostgreSQL, authenticated HTTP, and `ScheduledJobClock` tests under [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Keep tests for elapsed job time on the test clock. Exercise public reads and notifications through HTTP. Do not add a test-only route.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0034-AC-01, US-0034-AC-15 | Schedule and progress | Start during the 2026 rollout and before the 2027 Friday, then cross the local date boundary. Check a later first startup after its Friday. Verify each first year and both saved dates. |
| US-0034-AC-02, US-0034-AC-03 | Schedule and progress | Resume a partially completed issue with an unchanged recap. Catch up later issues in order, including an empty issue. Check a zero-activity owner, deleted owner, and registration at the cutoff. |
| US-0034-AC-04, US-0034-AC-05, US-0034-AC-06 | Metrics queries and calculation | Check both period boundaries, distinct games and campaigns, existing session exclusions, both roles, and shared attendance. Include a return and a master transfer. Reuse the session suite for unchanged credit rules. |
| US-0034-AC-07, US-0034-AC-08, US-0034-AC-09 | Metrics queries and calculation | Check distinct game contributions to a tag, ties at the final position, two Decembers, highest-month ties, zeroes, and the full-period average. Verify streaks across New Year and partial weeks. |
| US-0034-AC-10, US-0034-AC-11 | Metrics queries and calculation | Verify current selection dates, removals, additions again, edits, and deleted reviews. Check timestamps at both local bounds. Verify the API has no removal counters. |
| US-0034-AC-12 | Atomic save and deletion; Recap-ready notification | Fail the save after inserting a recap but before commit. Verify neither row commits. Repeat with the same issue and verify one recap and one notification with only the expected context. |
| US-0034-AC-13 | Recap list | Check owner isolation, year filter, sorting, pages, empty results, invalid controls, authentication, and `no-store`. Correct source data after publication and verify that the response does not change. |
| US-0034-AC-14 | Atomic save and deletion | Delete an owner and verify that their rows and notifications are gone. Check that another owner's shared credit is unchanged. |
| US-0034-AC-16, US-0034-AC-17 | Web list and viewer | Check the wide and phone layouts, owner-only list, empty and unavailable results, both entry points, card navigation, ties, and PNG export. |

Verify query translation with PostgreSQL. Run the solution tests and format verification in devenv. Check the list and notification link on a separate local API with disposable data. These checks are planned, not run.

## Open questions and risks

- Review the tag visibility boundary: hidden games count as played, but the design does not expose their hidden tag values.
- The daily job makes the scheduled date a due date, not an exact completion time. Downtime or failure can delay publication without moving the reporting dates.
- One large owner's calculation can exceed the attempt limit. Review the local query plan and measured run cost before adding indexes or changing the limit.
- This design assumes one API instance, as required by SDD 0028. It does not coordinate multiple job runners.

## Implementation sequence

1. Add recap and progress storage. Extend the typed notification context and generate the migration.
2. Add the scoped recap calculation and atomic save. Extend account deletion cleanup and its documented inventory.
3. Register the hosted job and add the owner-only list.
4. Run focused tests, solution checks, and local HTTP verification.
