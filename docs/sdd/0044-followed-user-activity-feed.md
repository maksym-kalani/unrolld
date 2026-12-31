# Activity feed for followed users — SDD 0044

- Feature: `followed-user-activity-feed`
- Status: Approved. The user approved Git blob `886d2bdaa0420b8e212548fd6c468daae1b8fa85` for US-0033-AC-13.
- Approved design: The user approved draft Git blob `86bb3bfb5c7e19efabc98759bbfd761832cb5eaf` and authorized implementation.
- Task: [Unrolld #66 (Vikunja 292)](https://todo.laufin.xyz/tasks/292).
- PRD: [Activity feed for followed users](../prd/0033-followed-user-activity-feed.md).
- PRD source revision: Git blob `a16fcc44f63db5d666fe57a2b13d680b40496a98`.
- Codebase inspected at: `493947952260bc355dc915367a345fbafe9b11ff` with the current feed changes.
- Related PRDs/SDDs: [Project standards](0001-project-standards.md), [shared list queries](0009-shared-list-queries.md), [notifications](0027-notifications.md), [user profiles](0021-user-profiles.md), [instance time zone](0029-instance-time-zone.md), [user follows](0030-user-follows.md), [campaign history](0032-campaign-history.md), [session accounting](0039-automatic-campaign-session-accounting.md), and [profile statistics](0042-profile-statistics.md).

## Context and constraints

`NotificationsController.Query` and `NotificationsService.QueryAsync` are the closest private read. Reuse caller identity, `RequireUser`, `no-store`, and shared page handling. The feed uses current follows instead of stored recipient rows.

`CampaignService.GetHistoryAsync` combines source rows before it selects a page. Reuse its EF Core projection, `Concat`, and stable ordering pattern. The feed combines activity across campaigns and reviews instead of facts for one campaign.

`CampaignService.SessionProjection` is the source of held-session and attendance credit rules. Share this expression with the feed and keep existing session and statistics behavior unchanged. The feed selects an earliest date instead of counting sessions or using their master attribution.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Expose `GET /api/feed`. | It is a private collection for the caller. It has no user ID input. | The user selected a separate private route and specified `/api/feed`. |
| Use recorded participation times for completion attribution. | It uses all available history without a migration. A start at the completion time counts. An end at that time does not. | The user selected recorded times over saving new completion participant lists. |
| Put first plays after timed events on the same date. | A session has a date but no recorded time of day. | The user selected timed items first. |
| Compute the feed on read with EF Core. | Changes to follows, names, and corrected session credit appear on the next read. Cost increases with matching history. | Reuse the combined read in SDD 0032 and the current-record accounting in SDD 0042. Do not store feed items. |

## Components and data

### Access and source projection

Add `FeedController`, `IFeedService`, and scoped `FeedService` in the current API and Business layers. Register the service in `AddBusiness`. Keep the combined query inside `FeedService`. Use an internal projection and an explicit response mapper.

Validate the request before database access. Get the viewer ID from `IAuthContext`. Capture one UTC instant with `TimeProvider`. Use it for `VisibleDirectoryUsers` and to calculate the current instance date through `InstanceCalendarHelper`.

Use the visible accounts that match `UserFollow.FollowerId` for the viewer and `UserFollow.FollowedId` for the account. Apply this restriction to all source queries before count and page selection. Do not use the privileged user directory or ignore catalog filters.

| Source | Select and identify each row |
|---|---|
| Review posts | Read current reviews through the existing review and game visibility rules. Use the author, review ID, game ID and name, and original `CreatedAt`. |
| Campaign joins | Read participation periods with `StartCause` equal to `InvitationAccepted`. Use the participant, period ID, `StartedAt`, and the campaign ID and name. |
| Campaign completions | Read `ManualCompletion` records. For each followed participant in that campaign, require a period with `StartedAt <= RecordedAt` and no end or `EndedAt > RecordedAt`. Use an existence check so one participant matches a completion only once. Use the completion ID and its `RecordedAt`. |
| First plays | Use the shared session projection. Keep `Held` sessions where the participant is in `CoveredUserIds`. Require a visible catalog game. Group by user and game ID and select the minimum session date. |

For joins and completions, project the visible game's optional logo into `FeedEventRow.GameLogoId` before combining queries.
Use a nullable lookup by campaign game ID. Do not require a matching game or load game details per event.
Campaign sources do not require the linked game to be visible. Campaign names come from current campaign records. Use the current username and `ProfilePictureId` from the same visible user row for each followed account. Reuse the profile response convention. Do not load the file, its metadata, or a separate profile. Do not return old profile values or review content.

### Shared session accounting

Move the existing session projection expression to a shared Business query extension. Follow the existing query extension pattern. Use the same expression from `CampaignService` and `FeedService`. Do not add a second held-status or attendance predicate. Match candidate participants and sessions by campaign before grouping first plays. Do not materialize session or attendance lists for this read. Do not change session writers, statistics counters, or campaign access.

### Ordering and page selection

Project the four sources to the same no-tracking row shape. Combine them with `Concat` before count or page selection. Keep the queries in PostgreSQL. Do not load complete source lists or merge them in the application.

For timed items, use an EF Core translation of `TimeZoneInfo.ConvertTimeBySystemTimeZoneId` and `DateOnly.FromDateTime` to calculate the instance calendar date. Use the configured instance zone ID, not the PostgreSQL session zone. A first play already has its session date. It has no timestamp.

Sort by calendar date descending, timed items first, and UTC time descending. Break ties by kind, source ID, and followed user ID in ascending order. Use review, period, completion, or game ID as the internal source ID. Do not return the internal key.

Use the shared count and offset page helper with fixed ordering. Count and page reads are separate statements, as in campaign history. Changes between reads can affect totals or membership. Do not add a read transaction or a cache.

## Contracts and access control

Use `GET /api/feed` with `RequireUser` and `Cache-Control: no-store`. `FeedQueryRequest` follows the campaign history request: `page` defaults to 1, and `pageSize` defaults to 20 with values from 1 through 100. Do not add sort, filter, or target-user inputs.

Return `200` and `PagedResponse<FeedItemResponse>` even for an empty result. Use the existing Problem Details conventions for invalid paging (`400`), missing or invalid authentication (`401`), and a caller without the required role (`403`). Staff use the same caller and visibility rules.

| Field | Rule |
|---|---|
| `kind` | `ReviewPosted`, `CampaignJoined`, `CampaignCompleted`, or `GameFirstPlayed`. |
| `userId`, `userName` | The followed account ID and current username. For a completion, this is the followed participant, not necessarily the person who completed it. |
| `profilePictureId` | The followed account's current numeric profile picture reference. Return `null` without a picture, as in the ordinary profile. File access uses the existing route and rules. |
| `recordedAt` | UTC posting, join, or completion timestamp. Omit it for a first play. |
| `recordedAtLocal` | Convert `recordedAt` in `FeedMapper` with the instance `DateTimeZone` as in `NotificationMapper`. Include the offset. Omit this field for a first play. |
| `playedOn` | Instance calendar date for a first play only. Omit it for timed items. |
| `context` | For a review: `reviewId`, `gameId`, `gameName`. For a join or completion: `campaignId`, `campaignName`. For a first play: `gameId`, `gameName`. Include `gameLogoId` for each kind when the game is visible and has a logo. Omit fields that do not apply. |

Use the existing campaign history context pattern for fields that do not apply. Keep identifiers numeric and update the generated API contract through the new action and DTOs.

## Migration and rollout

The feed is an additive read with no migration, new index, backfill, job, or write change planned. Keep existing routes and clients unchanged. Review the query plan against disposable local PostgreSQL data. Use existing indexes unless measurement shows a need for a change. Do not use a production database.

## Requirements coverage and verification

Use the existing PostgreSQL fixture and fixed clock. Follow [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Verify the new contract through HTTP and reuse existing accounting checks for unchanged rules.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0033-AC-01, US-0033-AC-02 | Access and source projection; Contracts and access control. | Check caller isolation, rejection without access, `no-store`, and changes after following and unfollowing. Include activity before the follow and an incoming-only follow. |
| US-0033-AC-03, US-0033-AC-04 | Access and source projection. | Check bans, account deletion, review edits and removal, and game soft deletion and restoration. Verify hidden events do not count. |
| US-0033-AC-05 | Access and source projection. | Check invitation-based joins, return, and the exclusion of the initial creation period. |
| US-0033-AC-06, US-0033-AC-07 | Access and source projection. | Check participant attribution before and after membership changes. Check equal start and end timestamps, multiple manual completions, and exclusion of automatic closure. |
| US-0033-AC-08, WEB-41 | Ordering and page selection; Contracts and access control. | Check mixed pages, tied timestamps, a local date boundary, date-only placement, invalid paging, and an empty result. Check current names, UTC instants and local offsets. |
| US-0033-AC-09, US-0033-AC-10, US-0033-AC-11 | Shared session accounting; Access and source projection. | Check credited master and player sessions across campaigns for one game. Change credit to move or remove the item. Soft-delete and restore the game. |
| US-0033-AC-12 | Access and source projection; Contracts and access control. | Verify the current picture reference and explicit `null` on items. Replace and remove the picture, then read existing items again. |
| US-0033-AC-13 | Access and source projection; Contracts and access control. | Check join and completion logos for both modes. Hide the game and verify unchanged campaign events without logos. |

Verify SQL translation and the query plan with local PostgreSQL. Run the applicable solution checks in the project devenv shell. Exercise representative feed requests on a separate local API with disposable data. These checks are planned, not run.

## Open questions and risks

The recorded-time rule cannot recover a finer order when records have equal timestamps. PostgreSQL and the application must recognize the same instance time zone ID. Verify date grouping around an offset change. Return for design review if the provider cannot translate the approved query without a new mechanism.

## Implementation sequence

1. Share the existing session projection without changing its accounting behavior.
2. Add the feed query, response mapper, and private API action.
3. Add focused integration checks. Verify the query plan, solution, and standalone API with local data.
