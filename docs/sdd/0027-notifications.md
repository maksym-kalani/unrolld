# Notifications — SDD 0027

- Feature: `notifications`
- Status: Approved. The user approved Git blob `f371cbe20895950d1b1fa6b223043ac11063bb19` for US-0018-AC-13.
- Approved kind and context revision: The user approved draft Git blob `69b857e44944b9730efa0a4a9cb99cfac476c11a`.
- Approved inbox baseline: The user approved draft Git blob `82f98be627d73343d65e6743f8e1dcbf5ea603b9` and authorized implementation.
- Cleanup service revision: The user directed the job to reuse `NotificationsService`.
- Naming revision: The user approved seen terminology, campaign kind names, and empty-database creation with a 26-character string kind.
- PRD: [Notifications](../prd/0018-notifications.md).
- PRD source revision: Git blob `155c67508ff97dd2d1fa00cc6527be109a17c072`.
- Codebase inspected at: `493947952260bc355dc915367a345fbafe9b11ff` with the current notification changes.
- Related SDDs: [Project standards](0001-project-standards.md), [user deletion](0007-user-deletion.md), [shared list queries](0009-shared-list-queries.md), [API infrastructure](0010-api-infrastructure.md), [HTTP response caching](0023-http-response-caching.md), and [scheduled jobs](0028-scheduled-jobs.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

The API lets a signed-in user query, mark as seen, and count their own notifications. It does not expose notification creation.
The business layer provides internal creation methods. The new-follow trigger in [SDD 0030](0030-user-follows.md) uses the transaction overload.
Account recovery uses the separate `IPasswordResetTokenSender` and `ConsolePasswordResetTokenSender`. Their delivery and logging behavior do not change.
The in-app contract does not define a mobile push payload. A future push payload contains only `title` and `description`.
This change does not add push delivery or select events for push.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Reuse the shared page helper for both list modes. Use a separate count endpoint. | Clients can get the unseen count without loading any items. The page total retains its current meaning. | The user selected shared pagination and requested a separate unseen count. See [SDD 0009](0009-shared-list-queries.md). |
| Use one nullable UTC `SeenAt` timestamp for seen status and retention. | A null timestamp means unseen. A non-null value records the first seen status change. No separate seen flag needs synchronization. | The user selected retention from the first seen status change and no reset. |
| Use a conditional EF Core update for the selected collection. | The database can check the full selection and update unseen rows in one statement. It does not need to load tracked entities. | The user selected a conditional update and rejection of the whole request if any ID is unavailable. This is an exception to the tracked-write default in [SDD 0001](0001-project-standards.md#components-and-data). |
| Keep internal creation and require a kind and context. | Workflows can create a valid notification later without a public create route. Length limits bound stored text and page size in bytes. | The user selected internal creation, text limits of 200 and 5,000 characters, and the kinds and context rules in PRD 0018. |
| Store the kind as a string and context IDs in nullable columns. | The context columns use PostgreSQL scalar types. A `jsonb` column would add a new EF mapping pattern to this solution. | The user selected columns. `StoredFileConfiguration` is the precedent for enum-to-string conversion and scalar ID columns. |
| Hide expired rows at query time and delete them with one scheduled statement. | Visibility does not wait for a successful cleanup attempt. The job does not load rows or use a batch loop. | The user selected startup and daily cleanup, a 30-second time limit, and one delete statement. [SDD 0028](0028-scheduled-jobs.md) defines failure handling. |

## Components and data

### Storage and internal creation

Use the current `Notification`, `NotificationConfiguration`, and `AppDbContext.Notifications`. Store the fields below.

| Field | Storage rule |
|---|---|
| `Id` | Database-generated `bigint` identity primary key. |
| `RecipientId` | Required Identity user ID. Use a foreign key to `User` with `Restrict` on physical deletion. |
| `Title`, `Description` | Required text, with limits of 200 and 5,000 characters respectively. |
| `Kind` | Required `NotificationKind`. Store the stable name as a string with a maximum of 26 characters. |
| `ActorUserId`, `ParticipantUserId`, `PreviousMasterUserId`, `NewMasterUserId` | Nullable `bigint` columns. User IDs match the numeric Identity key. |
| `CampaignId`, `InvitationId`, `SessionId`, `RecapId` | Nullable `bigint` columns. `CampaignId` identifies the campaign, not the catalog `Game` entity. |
| `Year` | Nullable integer. It identifies the issue for `YearlyRecapReady`. |
| `CreatedAt` | Required UTC timestamp. |
| `SeenAt` | Nullable UTC timestamp. The first seen status change sets it. |

Index the recipient and the page order (`CreatedAt` descending and `Id` ascending). Add partial indexes for unseen counts by recipient and for cleanup by non-null `SeenAt`.
Use scoped `INotificationsService` and `NotificationsService` for user operations, internal creation, and cleanup. Register the service in `AddBusiness()`.
Validate `CreateNotificationRequest` with DataAnnotations and `RequestValidationHelper.Validate` before database access or tracked changes.
Require the recipient ID, both text fields, a defined kind, and a context. Reject blank required text, NUL characters, and text over the storage limits. Do not trim the input.
Use `RequestValidationHelper` to validate the nested `NotificationContext`, as it does for child data in game and profile requests.
Use the [kind table in PRD 0018](../prd/0018-notifications.md#business-rules) to require each listed ID and reject non-null IDs outside that set.
Reject nonpositive identifiers. Bind all context identifiers as nullable `long` values.
Require a calendar year and a recap ID for `YearlyRecapReady`, without any actor or campaign context.
See [SDD 0045](0045-personal-yearly-play-recap.md#recap-ready-notification).
Do not add foreign keys for context IDs or check whether the related records exist. Keep the recipient foreign key.
Extend `NotificationMapper` to map the creation fields to columns and the stored fields to one `NotificationContext` in the response.
Use the tracked account write from [profile favorites](0022-profile-favorite-games.md#validation-and-writes) as the precedent for creation. Standalone creation does not use the HTTP actor.

1. Begin an EF transaction. Load the recipient for a tracked write and reject a missing or deleted recipient.
2. Advance and save the recipient's Identity `ConcurrencyStamp` before insertion. Do not change the security stamp.
3. Insert the notification with a new ID, the current UTC time, and null `SeenAt`.
4. Save the new row and commit the transaction. Use the existing safe conflict result for an account concurrency failure.

The transaction overload validates and saves the notification on the shared context. The caller coordinates the recipient and owns the transaction. See [SDD 0030](0030-user-follows.md#notification-overload).

Account deletion removes the recipient's notification rows in the existing deletion transaction, after the account write. Include unseen, seen, and expired rows.
Use the recipient-scoped `ExecuteDeleteAsync` pattern from profile link cleanup in `UsersService.DeleteAsync`. Add notifications to the account deletion inventory in SDD 0007.
Creation and deletion use the same account row for coordination. A completed deletion cannot leave a newly inserted notification for the account.

### Reads and seen status

Resolve the recipient with `IAuthContext.GetUserIdOrThrow()`. Use that ID in each query and update predicate. Never use a recipient ID from the caller.
Use `ReviewService.QueryAsync` as the precedent for DTO validation, no-tracking reads, explicit mapping, and `ToPagedResponseAsync`. Unlike reviews, notifications have fixed sorting.
The query DTO uses the shared page size values and accepts only the notification filter and page controls. Pass the page controls to the shared page helper.
Use a sort map with `CreatedAt` descending and `Id` ascending. Do not expose caller-selected sorting.

Use one UTC time per operation. A notification is visible if `SeenAt` is null or is greater than the evaluation time minus 30 days.
For unseen mode and the unseen count, use the same recipient and null `SeenAt` predicates. The count endpoint does not load items.
Use the existing separate count and page reads for lists. A concurrent write can change membership between reads, as in SDD 0009.

Validate the mark-as-seen body before database access. Require a collection of 1 to 100 positive numeric IDs. Count entries before removing duplicates.
Mark the distinct IDs as seen with a conditional `ExecuteUpdateAsync`. Set `SeenAt` to the operation's UTC time only on selected unseen rows for the recipient.
The update statement uses a correlated count of the requested IDs available to the same recipient. It updates rows only if that count equals the distinct selection size.
If the update changes no rows, succeed only if all selected IDs match available seen rows for the recipient. Otherwise use the same not-found result for the entire request.
This preserves the original timestamp on retries and overlapping requests. Do not include individual IDs in rejection details.

The web mark-all action uses the existing selection contract. Do not add a bulk endpoint.
Read page 1 of `unseen` with `pageSize=100`. Submit those IDs to `POST /api/notifications/seen`.
Repeat from page 1 while unread rows remain. Bound the work by the initial count. Stop on failure or identity change.
Each batch commits separately. On a failure, retain saved batches, refresh the count and allow a retry for remaining items.

### Scheduled cleanup

Run the cleanup under [SDD 0028](0028-scheduled-jobs.md). Add `NotificationCleanupJob` to its own file in `Unrolld.Jobs`.
Start the first attempt after API startup migrations. Delay 24 hours after the attempt ends. Request cancellation after 30 seconds and await the attempt.
Do not retry a failed attempt. Log the failure and wait the regular interval. Host shutdown stops scheduling and does not count as an attempt failure.
Resolve scoped `INotificationsService` and call `DeleteExpiredAsync`. The method does not use the HTTP request or actor. Capture the UTC cutoff at the start of the attempt.
Use one `ExecuteDeleteAsync` statement for rows with non-null `SeenAt` at or before the cutoff. Do not delete unseen rows.
Use .NET `TimeProvider` for the operation clock and job delay so tests do not wait for real expiry or the daily interval.

## Contracts and access control

All actions require `RequireUser`. Apply `no-store` on successful list and count responses. Use the existing Problem Details pipeline for errors.

| Method and route | Request and result |
|---|---|
| `GET /api/notifications` | Accept `page`, `pageSize`, and `filter`. Accept `unseen` (default) or `all`. Return `200` with `PagedResponse<NotificationResponse>`. `totalCount` counts all matches for the selected mode. |
| `GET /api/notifications/unseen-count` | Return `200` with `{ "count": 0 }` when there are no unseen notifications, or the current unseen total. Do not return notification items. |
| `POST /api/notifications/seen` | Accept `{ "notificationIds": [42] }` with IDs from notification responses. Return `204` on success, including an already-seen collection that is still available. |

For `InvitationReceived`, include `pendingInvitation` only if the same recipient can still find that invitation in their pending list.
Use [the campaign invitation projection](0034-campaign-invitations.md#storage-and-reads). Do not change notification context or counting.

Each list item contains `id`, `title`, `description`, `createdAt`, `createdAtLocal`, `isSeen`, `kind`, and `context`.
Keep `createdAt` in UTC. Use the registered `DateTimeZone` to return `createdAtLocal` with the offset at that instant.
Extend the existing `NewFollower` projection to all events with an actor. Use `VisibleDirectoryUsers` at the same query instant.
Return optional `actor`, `participant` for removal, and `newMaster` for transfer as `UserResponse` outside `context`.
Omit each unavailable user separately. Never use a stored name or a staff lookup as a fallback.
For campaign events, project the current `campaignName` and the visible game's optional `gameLogoId` outside `context`.
Use `NotificationQueryRow` and `NotificationMapper`. Do not require a matching user, campaign or game to return the notification.
Keep the existing title, description, stored context and creation rules. Do not expose the recipient ID or `SeenAt`.
These optional list fields need no migration. Use [SDD 0046](0046-mobile-web-frontend.md#event-sentences-and-list-controls) for presentation.
`kind` is a string with the exact name in the PRD kind table. `context` is one `NotificationContext` object for all kinds.
Use `long?` for all context identifiers in that DTO.
Use the existing camelCase JSON names. Omit null context fields with local `JsonIgnore` conditions, as in `StaffUserResponse`.
Do not change global JSON settings. Do not add polymorphic context types, type metadata, or a custom context converter.
Invalid filters, page controls, or mark-as-seen bodies return `400`. Missing or invalid authentication returns `401`. The existing policy returns `403` for callers without a permitted role.
For marking as seen, an unknown, expired, or different recipient's ID returns the same `404` without changes. Staff have no exception.

## Migration and rollout

For an empty database, the [numeric baseline](0038-numeric-entity-identifiers.md#migration-and-rollout) creates `Kind` as `character varying(26)`. The maximum length remains 26.
Keep string persistence and the current `Campaign*` kind names. Preserve enum order and numeric values. No historical-data migration or legacy kind aliases are needed.
Startup still applies migrations before jobs run.
No new process, project, or scheduled task is necessary in Docker, NixOS, or devenv.
Keep three notification routes. Use `UnseenNotificationCountResponse`, `MarkNotificationsAsSeenRequest`, `CountUnseenAsync`, and `MarkAsSeenAsync` for the renamed contracts.
The former `isRead` field, `unread-count` and `acknowledge` routes, and four `Game*` kind names have no aliases.

## Requirements coverage and verification

Use [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Reuse the PostgreSQL and HTTP fixtures. Read committed state with a fresh context.
The test exception applies only to internal creation, which has no HTTP route. Exercise it through a scoped production service with the existing PostgreSQL fixture.
Keep the public scenarios on real HTTP. Do not add a test endpoint.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0018-AC-01 | Storage and internal creation. | Verify saved title, description, recipient, kind, context IDs, and null `SeenAt`. Check validation limits and rejection of missing or deleted recipients. |
| US-0018-AC-02 | Reads and seen status; Contracts and access control. | Check both list modes and the count with two users, including a staff caller. Check authentication and `no-store`. |
| US-0018-AC-03 | Reads and seen status. | Verify default and explicit unseen mode, all mode, stable ordering, page totals, and invalid filter and page inputs. |
| US-0018-AC-04 | Reads and seen status. | Mark one unseen item as seen. Check both lists, count, and the unchanged `SeenAt` on repeat. |
| US-0018-AC-05 | Reads and seen status. | Check a mixed seen and unseen batch, duplicate IDs, and the 100-entry limit. Check that overlapping requests preserve first-seen timestamps. |
| US-0018-AC-06 | Reads and seen status; Contracts and access control. | Mix an owned unseen ID with a foreign, missing, or expired ID. Verify matching `404` responses and unchanged rows. Check unauthenticated requests. |
| US-0018-AC-07 | Storage and internal creation. | Delete an account with notifications in each state. Check that other recipients' rows remain. Race creation with deletion and check that no notifications survive completed deletion. |
| US-0018-AC-08 | Scheduled cleanup; Reads and seen status. | Set the clock before and at the expiry boundary. Verify immediate omission and background deletion. Confirm no unseen rows are deleted. |
| US-0018-AC-09 | Reads and seen status; Contracts and access control. | Request the count without loading a page. Verify recipient scope, seen status changes, and zero when no unseen rows remain. |
| US-0018-AC-10 | Contracts and access control. | Read a saved notification through HTTP. Check the exact kind string, camelCase context names, required values, and omitted null fields. |
| US-0018-AC-11 | Storage and internal creation. | Check valid and invalid context combinations for all ten kinds. Check unknown kind, missing context, and invalid IDs before database access. |
| US-0018-AC-12 | Reads and seen status. | Check more than 100 messages, another recipient, a failed batch, retry and an empty inbox. |
| US-0018-AC-13 | Contracts and access control. | Check visible names, pictures, campaign logos, hidden accounts, hidden games and absent targets. Verify unchanged context keys and recipient isolation. |

Verify all ten kind strings against the fresh schema, including `CampaignParticipantRemoved`.
Check exact `isSeen` JSON, new routes, and unavailable former routes.
Verify PostgreSQL translation of the conditional batch update. Verify the scheduled-job controls in SDD 0028 without real-day waits.
Run the required build, formatting, integration, and package checks. Verify the three routes against a separate local API instance with disposable data. These checks are planned.

## Open questions and risks

- A large expired backlog can exceed the 30-second limit. A cancelled single delete can leave the backlog in storage. The list still excludes expired rows.
- Separate page count and item reads do not share a snapshot. The unseen count is current at its own read.
- The scheduler does not run while the API is stopped. Startup cleanup resumes physical deletion after migrations.

## Implementation sequence

1. Create the notification schema with string kinds and the 26-character limit.
2. Update the creation and response DTOs, shared validation, and mapper.
3. Extend the existing notification tests. Keep the retention and account deletion checks.
4. Run the required checks against the completed build.
