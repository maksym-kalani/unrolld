# Campaign creation and discovery — SDD 0031

- Feature: `campaign-creation-and-discovery`
- Status: Approved. The user approved Git blob `634a63ba3dad47fc42deb484af58da875d39c3fd` for WEB-49.
- Approved design: Draft Git blob `a75608f18f032237d27bd770f22dac374a24c953`, approved by the user.
- Eligibility revision: The user directed that the account eligibility check remain separate from `UserTrackingHelper`.
- Task: #5
- PRD: [Campaign creation and discovery](../prd/0021-campaign-creation-and-discovery.md).
- PRD source revision: Git blob `ea0c1af16cd464eb2f3d0f0312e5d59de91567cf`, which records approval of draft blob `b9d6d2787929800a78684c7c0c7b18f45cd97e9c`.
- Codebase inspected at: `493947952260bc355dc915367a345fbafe9b11ff` with the current campaign changes.
- Related SDDs: [Project standards](0001-project-standards.md), [user deletion](0007-user-deletion.md), [shared list queries](0009-shared-list-queries.md), [API infrastructure](0010-api-infrastructure.md), [soft delete](0015-shared-soft-delete.md), [profile favorites](0022-profile-favorite-games.md), [HTTP caching](0023-http-response-caching.md), and [instance time zone](0029-instance-time-zone.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

`Campaign` is the participation entity. `Game` is the catalog entity. Keep one campaign ID for both modes. This design does not add status transitions, membership changes, sessions, or a `CampaignHistory` journal.

The closest implementations are `GameService.QueryAsync` for directory reads and `UsersService.ChangeFavoriteGameAsync` for writes that depend on an account and a game. Reuse `UsersService.DeleteAsync` for atomic account cleanup and `ReviewConfiguration` for the EF version check. Unlike the catalog directory and the profile favorites detail, campaign detail needs one snapshot across all its reads. Unlike favorites and reviews, campaigns stay visible when the game is soft-deleted.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Keep a stable participant, separate periods, and an open master assignment. | A new period does not replace the participant. The open assignment defines the current master without a second stored value. | Task #5 design. |
| Use the review version pattern for campaign writes. | A stale update to any part of the campaign must not commit. No client version, explicit lock, or new coordination table is necessary. | Task #5 design and [ReviewConfiguration](../../src/Unrolld.Data/Configurations/ReviewConfiguration.cs). |
| Reuse account and catalog checks in the creation transaction. | The existing tracked writes check the current rows without changing the account security stamp or the game's visibility. | Task #5 design and [SDD 0022](0022-profile-favorite-games.md#validation-and-writes). |
| Use catalog query controls and an ID-only summary. | A page can use shared query code without loading history or catalog metadata. | [PRD 0021](../prd/0021-campaign-creation-and-discovery.md#business-rules) and [SDD 0009](0009-shared-list-queries.md). |
| Use a no-tracking EF split query in PostgreSQL `Repeatable Read` for detail. | One snapshot covers all reads. Separate collections do not multiply rows in a single result set. | The user selected split reads with a shared snapshot. |
| Extend the existing deletion transaction. | Account deletion and campaign cleanup have one commit. Closed history and account links remain valid. | Task #5 design and [SDD 0007](0007-user-deletion.md#deletion-inventory-and-invariants). |

## Components and data

### Storage and invariants

Add these entities, separate EF configurations, and sets in `AppDbContext`. Use database-generated `bigint` identity primary keys. Use `Restrict` on account and game references, as for reviews. Do not add a campaign soft-delete filter.

| Entity | Stored fields and rules |
|---|---|
| `Campaign` | `Id`, `Name` (required, length 200), `GameId`, `CreatorUserId`, `IsOneshot`, `Status`, `CreatedAt`, and `Version`. Do not make names unique. Store `Ongoing`, `Paused`, and `Ended` as strings with a maximum length of seven. Keep `CreatorUserId` unchanged. Map `uint Version` with `IsRowVersion()` to PostgreSQL `xmin`. |
| `CampaignParticipant` | `Id`, `CampaignId`, and `UserId`. The alternate key `(CampaignId, UserId)` permits one stable participant per account per campaign, even after a period closes. |
| `CampaignParticipationPeriod` | `Id`, `ParticipantId`, `StartedOn`, `StartedAt`, nullable `EndedOn`, and nullable `EndedAt`. An open period has no end date or time. A filtered unique index permits at most one open period per participant. |
| `CampaignMasterAssignment` | `Id`, `CampaignId`, `UserId`, and the same start and end fields as a period. The pair `(CampaignId, UserId)` refers to the participant in that campaign. A filtered unique index permits at most one open assignment per campaign. |
| `CampaignCompletion` | `Id`, `CampaignId`, `ActorUserId`, `CompletedOn`, and `RecordedAt`. Append a completion; do not replace an earlier row. |

Use `EndedAt IS NULL` for the open-record predicates. Set the end date and time together. Derive active participation and the current master from the open rows, not from status or from a calculation against today's date. Write both sets of rows in one transaction. The application ensures that an open master assignment belongs to an active participant.

Store effective dates as `DateOnly` in PostgreSQL `date` columns. Store recording times as UTC `DateTime` in `timestamp with time zone` columns. Capture one instant per creation or deletion. Use `TimeProvider` and the registered Noda Time `DateTimeZone` from [SDD 0029](0029-instance-time-zone.md#calendar-calculations-and-utc). Derive the local date from that instant. Do not recalculate saved dates at read time.

### Creation and coordination

Expose the create and read operations through a scoped `ICampaignService`. Keep EF operations in the service and map responses with `CampaignMapper`.

1. Run `RequestValidationHelper.Validate` before accessing the database or changing tracked state. Get the creator account ID and security stamp from `IAuthContext`.
2. Open an EF transaction. Use `UserEligibilityHelper.LoadAsync` for the same checks as favorites and follows. Require a non-deleted account, matching security stamp, current recognized role, and no active ban. Keep these checks separate from concurrency writes.
3. Call `UserTrackingHelper.TrackForWriteAsync` to save the new Identity concurrency stamp inside the transaction. Call `GameTrackingHelper.TrackForWriteAsync` to load the active game and include its `DeletedAt` token in the next save.
4. Add the Ongoing campaign, one stable participant for the creator, one open period, and one open master assignment. Use the submitted name and mode unchanged. Do not add a completion or a notification.
5. Save the graph and commit. Return the summary only after the commit succeeds.

Use the profile favorites limit of three total attempts for an account-stamp conflict at step 3. Roll back, clear tracked state, and repeat fresh checks. Do not retry a catalog conflict or a failed or uncertain commit. Use the existing safe `409` path for a terminal concurrency conflict. This design coordinates only the writers that already use these checks. It does not complete the deferred account or catalog coordination work.

### Directory and detail queries

Use `AsNoTracking()` for both reads. The directory queries campaigns without loading games, accounts, or history collections.
For [WEB-49](0046-mobile-web-frontend.md#event-sentences-and-list-controls), project the visible game's nullable logo ID into `CampaignCurrentRow` by `GameId`.
Return optional `gameLogoId` in directory items through `CampaignMapper`. Keep it separate from `pictureId`.
Do not require a visible game to return the campaign. This read needs no schema change.
 Apply the `Name` predicate with `PostgresLikePattern.ForLiteralSubstring` and PostgreSQL `ILike`, as in `GameService.QueryAsync`. Preserve nonblank spaces. Treat `%`, `_`, and the escape character as literal search text. Do not apply a name filter for blank input.

Combine the exact `GameId` and `Status` predicates with an `Any` predicate for `MemberUserId` and an open period. Apply filters before `ToPagedResponseAsync` counts and pages the results. Use `SortMap` with `Name` and `CreatedAt`, default `Name Asc`, and `Id Asc` for ties. Use the shared defaults, limits, and validation. Count and page reads do not share a snapshot.

For detail, start `Repeatable Read` before the first query. Materialize the campaign, game availability, and all periods, master assignments, and completions within that transaction. Use `AsSplitQuery()` for the collections. Disable only the named `SoftDelete` filter in the game availability subquery. Project availability from `DeletedAt` without joining the game into the campaign result. Do not expose the game's deletion time, name, or other metadata.

Map the current master from the same assignment collection that the response returns. Return all saved participants and periods, including former participants. Order participants by participant ID. Order periods and master assignments by start date, start recording time, and ID, ascending. Order completions by effective date, recording time, and ID, ascending. Do not paginate the histories or make additional reads after materialization.

### Account deletion

Add the campaign cleanup to `UsersService.DeleteAsync` after the account write and before the existing commit. Do not change the endpoint or its authorization. Query affected campaigns by an open participation period for the deleted account. Do not join the active game filter or read closed history for this write.

Capture the deletion instant with `TimeProvider` when setting `User.DeletedAt`. Use that instant for the recording times and its instance-local date for the effective dates. Close the sole participant's period and master assignment without removing either row. Set the campaign status to `Ended` if it was not already `Ended`. In that case, append one completion with the authenticated deletion actor's account ID. Keep any earlier completions.

Save tracked changes in the account deletion transaction. Include an EF campaign update even when `Status` stays `Ended`, so EF checks and advances the campaign version for the child changes. A version conflict rolls back account and campaign changes and returns the existing safe `409`. Do not enqueue departure, removal, or completion notifications. Do not change `CreatorUserId` or remove account references.

Only #84 can introduce another participant. It must extend this cleanup and maintain the master invariant before it enables join. #5 does not select the policy for that case.

## Contracts and access control

| Method and route | Request and result |
|---|---|
| `POST /api/campaigns` | Accept `CreateCampaignRequest` with `name`, `gameId`, and `isOneshot`. Return `201 Created`, a `CampaignResponse` body, and `Location` for detail. |
| `GET /api/campaigns` | Bind `CampaignQueryRequest` from query parameters. Return `200 OK` with `PagedResponse<CampaignResponse>`. |
| `GET /api/campaigns/{id:long}` | Return `200 OK` with `CampaignDetailResponse`, or `404` for a missing campaign. |

Use `RequireUser` for all three actions and `[ResponseCache(NoStore = true)]` as on the catalog actions. No owner or staff condition applies to reads. Do not add staff actions or accept an actor or creator ID from the client.

Use `[Required]`, `[MaxLength(200)]`, and `[NoNullByte]` on `Name`. Use `[Required]` on nullable `GameId` and `IsOneshot` so that omission fails and `false` is a valid recurring choice. The query extends `PagedRequest`. It adds optional `Name`, `MemberUserId`, `Status`, and `GameId` fields. Reject NUL on filter text and undefined `CampaignStatus` values with DataAnnotations. The member filter uses an exact ID, not a username or substring.

`CampaignResponse` has `id`, `name`, `gameId`, `isOneshot`, `status`, and `createdAt`. Map the status to its string name explicitly, as the notification mapper does for kinds. `CampaignDetailResponse` adds `isGameAvailable`, `creatorUserId`, nullable `masterUserId`, `participants`, `masterAssignments`, and `completions`.

A participant has `id`, `userId`, and `periods`. A period has `id`, `startedOn`, `startedAt`, `endedOn`, and `endedAt`. A master assignment has the same dates and times, its own `id`, and `userId`. A completion has `id`, `completedOn`, `recordedAt`, and `actorUserId`. Return empty arrays for empty collections. Do not expose version tokens, profile fields, character fields, or session fields.

Use the shared Problem Details path. Invalid input returns `400`. Missing or invalid authentication returns `401`; insufficient permission returns `403`. A missing or hidden game during creation uses the same `404`. Expected concurrency conflicts return `409` without database details.

## Migration and rollout

Generate one EF migration, its designer, and the model snapshot update with the local `dotnet-ef` tool. Add only the campaign tables and their keys, foreign keys, and integrity indexes. Keep EF's foreign key index conventions. No data backfill, seed change, or new dependency is necessary. Use the existing startup migration process.

Review the additive migration for data safety. Use the shared template and empty-database startup smoke under [SDD 0014](0014-integration-test-policy.md#migration-and-rollout).
Do not maintain a preceding-schema replica for these empty tables.
Application rollback can leave the tables in place. A down migration removes the campaign data, so do not use it to preserve saved campaigns.

## Requirements coverage and verification

Follow [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Use real HTTP and isolated PostgreSQL for integration tests. Reuse the existing catalog, favorites, and deletion fixtures and their command and save interceptors.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0021-AC-01 | Creation and coordination; Contracts and access control. | Create in both modes. Check `201`, `Location`, and one campaign, participant, open period, and open assignment in committed data. |
| US-0021-AC-02 | Storage and invariants; Contracts and access control. | Check whitespace, NUL, the UTF-16 boundary, unchanged valid text, and duplicate campaign names. |
| US-0021-AC-03 | Creation and coordination. | Check missing or invalid mode, unavailable games, and stale eligibility. Interleave creation with game deletion or deletion of the creator. Inject a save failure and verify rollback. |
| US-0021-AC-04 | Contracts and access control. | Check anonymous create, list, and detail. Compare another user's read with a staff read. Check that no management action exists. |
| US-0021-AC-05 | Directory and detail queries. | Check literal name search, retained spaces, default and explicit sorts, ties, and empty or beyond-last pages. Check invalid controls. |
| US-0021-AC-06 | Directory and detail queries. | Combine the three filters before count and page selection. Verify that a closed period alone does not match the member filter. |
| US-0021-AC-07 | Directory and detail queries; Contracts and access control. | Check summary fields and complete detail. Commit a cleanup between split statements and verify that the detail is entirely before or after the change. |
| US-0021-AC-08 | Storage and invariants; Account deletion. | Use a fixed instant near UTC midnight and a configured zone with a different local date. Verify the saved start and end dates and UTC recording times. |
| US-0021-AC-09, WEB-49 | Directory and detail queries. | Soft-delete and restore a linked game. Check campaign visibility, stable IDs, logo visibility and the independent campaign picture. |
| US-0021-AC-10 | Account deletion. | Delete the only participant. Verify the same creator and participant IDs, the closed records, no master, and Ended status. |
| US-0021-AC-11 | Account deletion. | Start with earlier completions. Verify one new completion for a campaign not already Ended and no new completion for an Ended campaign. Check the date, actor, and absence of new notifications. |
| US-0021-AC-12 | Account deletion. | Inject a late save or campaign version conflict. Use a fresh context to check that earlier Identity and campaign writes did not commit. |

Review generated PostgreSQL queries on a disposable local database with synthetic campaign data. Check the directory count and page with and without combined filters, and the detail statements with longer histories. Inspect plans and measured timings before adding a query performance index. Record any measured need and the effect of the index. Do not access the production database.

Keep campaign verification in [Campaigns](../../tests/Unrolld.IntegrationTests/Campaigns/).
Keep execution results outside this specification. Shared startup coverage does not prove every supported data transformation.

Local PostgreSQL 16 plans covered 10,000 synthetic campaigns and a campaign with 250 earlier history records of each type. The nine generated statements took 0.05 to 7.28 ms each in the sampled run. The review did not identify a need for an additional performance index. These timings do not set a production performance target.

## Open questions and risks

- Detail history is not bounded. Its cost increases with the history size. Split queries avoid multiplication of rows, but do not limit payload size.
- The catalog token checks the saved deletion state. It does not detect a complete delete-and-restore cycle between lookup and save. Broader account and catalog guarantees remain deferred until after v0.1.
- #84 must extend account deletion cleanup before it introduces multi-participant campaigns. #79 and #85 can add journaling and user-driven status changes separately.

## Implementation sequence

1. Add entities and EF configuration. Generate and review the migration.
2. Add request and response DTOs, mappings, and the authorized controller actions.
3. Add directory and snapshot detail queries. Add creation with the existing account and game checks.
4. Extend `UsersService.DeleteAsync` and update the existing deletion inventory.
5. Add focused tests, review the queries on local data, and verify the final build.
