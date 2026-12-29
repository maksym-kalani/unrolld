# Campaign history foundation — SDD 0032

- Feature: `campaign-history`
- Status: Approved baseline with a user-directed campaign response revision.
- Approved design: Draft Git blob `d0351f0576e9009fe5663b295c9d9ff2657237f4`, approved by the user.
- User-directed revision: Keep the history query in `CampaignService`. Do not use a separate query class.
- Task: [Unrolld #79](https://todo.laufin.xyz/tasks/308)
- PRD: [Campaign history foundation](../prd/0022-campaign-history.md).
- PRD source revision: Git blob `74526d0d88a2bf25d4d76c2c3b6656536ba5e863`. It includes the user-directed response revision.
- Codebase inspected at: `ba231ebe266fe1ae5b4569989bc84a0c06337329` for design and `18a8a716812823b79969bcb27381adde920cdba3` after rebase.
- Related SDDs: [Project standards](0001-project-standards.md), [user deletion](0007-user-deletion.md), [shared list queries](0009-shared-list-queries.md), [notifications](0027-notifications.md), [instance time zone](0029-instance-time-zone.md), and [campaign creation and discovery](0031-campaign-creation-and-discovery.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

`CampaignService.CreateAsync` saves the campaign, first period, and first master assignment in one transaction. Keep its account and game checks and existing retry boundary.
`UsersService.DeleteAsync` owns the account deletion transaction. Extend `EndCampaignParticipationAsync`. Keep its campaign version check and notification behavior.
Remove `CampaignService.GetByIdAsync` and `CampaignDetailResponse`. Project current campaign data for directory items and map creation responses through the same `CampaignResponse`.
Reuse the fixed-order paging pattern in `NotificationsService.QueryAsync`. Move `PagedQueryExtensions` to `Unrolld.Business/Extensions` and keep its existing contracts.

Task #79 extends the implementation delivered by #5. The completed task and its approved documents stay unchanged.
Tasks #84, #85, and #51 implement their own producers. #55 invokes the participation operation from #84 when it accepts an invitation.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use four authoritative sources, not a catch-all journal. | Each source owns its domain facts. A read representation does not require duplicate writes or replay. | Revised design and event ownership for #79. |
| Read current campaigns from the directory. Keep paginated history separate. | The ID filter provides a single-campaign lookup in the normal page response. History stays separate. | The user directed one campaign response and removal of the separate detail route. |
| Sort by effective date and recording time descending. | The newest changes appear first. Internal keys break ties without exposing an item ID or cursor. | Revised #79 history order and navigation rules. |
| Keep the existing transaction owners and EF model conventions. | No separate writer, commit, process, or account coordination mechanism is necessary. | Revised design for #79, [SDD 0031](0031-campaign-creation-and-discovery.md), and [SDD 0001](0001-project-standards.md#components-and-data). |
| Use an additive schema migration. | There are no existing campaign records to convert. | The user confirmed the deployment starting state. |

## Components and data

### Authoritative storage

Keep the existing entity and table names and primary keys. Add `CampaignLifecycleChange`, `CampaignLifecycleChangeConfiguration`, and `AppDbContext.CampaignLifecycleChanges`.
Use database-generated `bigint` identity keys, `DateOnly` effective dates, and UTC `DateTime` recording times. Store kinds, causes, and statuses as bounded strings, as in the existing EF configurations.
Use retained Identity IDs for actors. Map new actor references with `Restrict` on physical deletion, as for `CampaignCompletion`. Do not read account profile fields for history.
Require metadata where the domain always supplies it. Keep end fields null on open records. The initial assignment has no predecessor. Keep mode fields null for lifecycle kinds that do not use them.

| Source | Stored facts and added metadata |
|---|---|
| `CampaignParticipationPeriod` | Reuse the participant, `StartedOn`, `StartedAt`, `EndedOn`, and `EndedAt`. Add separate start and end actor IDs and causes. A return uses another period, not another type of fact. |
| `CampaignMasterAssignment` | Reuse the master and start and end dates and times. Add the actor and cause of assignment and the end actor. The new assignment links to the previous assignment by its ID. The link must point to an assignment in the same campaign. |
| `CampaignCompletion` | Reuse the actor, `CompletedOn`, and `RecordedAt`. Add previous status and cause. This fact represents the transition to Ended. Do not write that transition to the lifecycle table. |
| `CampaignLifecycleChanges` | Store the campaign, kind, actor, effective date, and recording time. Store the initial mode for creation and the two modes for conversion. The kind defines the fixed status values for creation, pause, resume, and reactivation. |

Use a self-reference on master assignments for the previous assignment link. Use the explicit same-campaign key pattern in `CampaignMasterAssignmentConfiguration` as the precedent for same-campaign integrity. Preserve the unique open-assignment index.
Keep `Campaign.Status` and `Campaign.IsOneshot` for current reads. Later domain calculations read the authoritative facts directly. They do not call the history API.

### Event ownership and context

`CampaignHistoryItem` is an output type, not an EF entity. Use a separate `CampaignHistoryContext` with nullable fields. The table defines the applicable context for each kind. Leave unrelated fields empty. Do not change the typed #9 notification contexts.

| Source | Kind | Applicable context or transition |
|---|---|---|
| Participation period start | `CampaignParticipationStarted` | Participant and cause: `CampaignCreation` or `InvitationAccepted`. Return also uses `InvitationAccepted`. |
| Participation period end | `CampaignParticipationEnded` | Participant and cause: `VoluntaryDeparture`, `Removal`, or `AccountDeletion`. |
| Initial master assignment | `CampaignMasterAssigned` | Master and cause `CampaignCreation`. |
| Successor assignment | `CampaignMasterChanged` | Previous master, new master, and cause `ManualTransfer` or `AccountDeletionSuccession`. Resolve the previous master through the explicit assignment link. |
| Master assignment end without a successor | `CampaignMasterAssignmentEnded` | Master and cause `AccountDeletionWithoutSuccessor`. An assignment referenced as a predecessor produces no separate end item. |
| Completion | `CampaignCompleted` | Previous status, new status Ended, and cause `ManualCompletion` or `LastParticipantAccountDeletion`. |
| Lifecycle change | `CampaignCreated` | Initial mode and new status Ongoing. Do not copy the initial participant or master into this fact. |
| Lifecycle change | `CampaignPaused` | Previous status Ongoing and new status Paused. |
| Lifecycle change | `CampaignResumed` | Previous status Paused and new status Ongoing. |
| Lifecycle change | `CampaignReactivated` | Previous status Ended and new status Ongoing. |
| Lifecycle change | `CampaignModeChanged` | Previous and new mode for [oneshot-to-recurring conversion](0040-oneshot-to-recurring-conversion.md). Conversion of an Ended oneshot also records a separate reactivation. |

### Writes and consistency

1. During creation, use the existing operation instant and instance date for all three facts. Put the creator ID in the participation start, initial assignment, and creation lifecycle facts. Save them in the existing creation transaction.
2. During account deletion, close the open period and assignment with the deletion actor, date, and recording time. Keep the existing campaign version check and write the participation end cause.
3. If the campaign was not Ended, capture the previous status, change it to Ended, and append one completion with `LastParticipantAccountDeletion`. Otherwise, do not add a completion.
4. Save all changes before the existing commit. A failed write rolls back the operation, including earlier Identity writes. Keep the existing concurrency response and retry behavior.

There is no campaign notification for either #5 operation. Future producers stage required notifications in their owning transaction. They also use that transaction for all source records. Do not add a separate history commit or a general event dispatch mechanism.
A repeated authorized status request is a no-op. Pause and resume do not write completions. Reactivation does not alter previous completions.

### History query and pagination

1. Filter each source by the requested campaign ID. Project the applicable facts into one scalar row shape with matching database types. Do not materialize each source separately.
2. Project each participation start and each closed period's end. Project the initial or successor assignment from its own row. Project an assignment end only if it has no successor. Check the predecessor link in the database before counting or paging.
3. Combine the projections with EF Core `Concat` (`UNION ALL`). Do not use `UNION` to remove rows based on equal output fields. Distinct facts can have the same visible values.
4. Count the combined query before paging. `TotalCount` counts projected facts, including applicable boundaries and excluding suppressed assignment ends. Do not count source rows or page items.
5. Order by effective date descending, then recording time descending. Break ties by source rank, source primary key, and boundary rank, ascending. Use lifecycle, participation, master, then completion for source ranks. For one source row, rank the start before the end. Apply offset and limit before materialization.

`CampaignService` builds the database query and passes it to `ToPagedResponseAsync`. `CampaignMapper` maps the materialized page rows to `CampaignHistoryItem`.
Use the internal keys only in the query. Do not expose them in the response. History order does not determine same-day session master attribution.

Reuse the `NotificationsService.QueryAsync` binding pattern. Bind validated page inputs and use `PagedRequest` internally. Keep the existing offset and response construction in `ToPagedResponseAsync`.
The current `SortMap` supports one primary key and one ascending tie-breaker. Extend the shared paging operation with a fixed query ordering that accepts all required keys. Keep the existing sort-map behavior for other lists.

### Current campaign query

Apply the exact optional `id` filter with the other directory filters before counting and paging. Project the current fields after selecting the page. Use a no-tracking query.
Project the current master from the open assignment. Project `CampaignParticipant.UserId` for participants with an open period. Return the account IDs in `userIds`. Use an empty array when no participants are active.
Do not load historical collections or game availability. Return the stored `gameId`. A soft-deleted game does not prevent a campaign read.

## Contracts and access control

| Request | Success response |
|---|---|
| `GET /api/campaigns/{id:long}/history` | `200 OK` with `PagedResponse<CampaignHistoryItem>`. The campaign ID is in the route, not repeated on each item. |
| `GET /api/campaigns?id={id}` | `200 OK` with `PagedResponse<CampaignResponse>`. The optional ID filter returns at most one item. A missing or nonmatching ID returns an empty page. |
| `POST /api/campaigns` | `201 Created` with `CampaignResponse`. `Location` points to the directory filtered by the new campaign ID. |

Reads keep the existing `RequireUser` and no-store policies. History for a missing campaign returns `404`. An empty or beyond-last history page for an existing campaign returns `200`.
Remove `GET /api/campaigns/{id:long}`. Its removal changes the response contract. `CampaignResponse` adds `creatorUserId`, `masterUserId`, and `userIds`. It does not include `isGameAvailable` or participant or history objects.

The history contract exposes `page` and `pageSize`, not client sort controls or a cursor. Page numbering starts at 1. Defaults are page 1 and size 20. Valid sizes are 1 through 100.
Use the shared validation and Problem Details conventions. Invalid page controls or an offset above `int.MaxValue` return `400`. Navigation metadata uses the count-read total, including for an empty later page.

Each history item has `kind`, `actorUserId`, `effectiveOn`, `recordedAt`, and `context`. There is no item `id`. Kind and cause use the names in the ownership table. Use account IDs, the existing oneshot boolean, and status names in context. Omit unused context fields locally. The client replaces the displayed items when it changes pages.

Follow [SDD 0009](0009-shared-list-queries.md#time-and-consistency). Count and page queries are separate reads. Concurrent writes can change totals or page membership. The directory and history are separate requests. They do not share a database snapshot.

### API examples

`GET /api/campaigns/1/history?page=1&pageSize=1`:

```json
{
  "items": [
    {
      "kind": "CampaignCreated",
      "actorUserId": 42,
      "effectiveOn": "2026-12-28",
      "recordedAt": "2026-12-28T12:30:00Z",
      "context": { "initialIsOneshot": false, "newStatus": "Ongoing" }
    }
  ],
  "page": 1,
  "pageSize": 1,
  "totalCount": 3,
  "totalPages": 3,
  "hasNextPage": true,
  "hasPreviousPage": false
}
```

The total includes creation, the initial participation start, and the initial master assignment. The page contains only one item.

`GET /api/campaigns?id=1`:

```json
{
  "items": [
    {
      "id": 1,
      "name": "Evening campaign",
      "gameId": 2,
      "isOneshot": false,
      "status": "Ongoing",
      "createdAt": "2026-12-28T12:30:00Z",
      "creatorUserId": 42,
      "masterUserId": 42,
      "userIds": [42]
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 1,
  "totalPages": 1,
  "hasNextPage": false,
  "hasPreviousPage": false
}
```

## Migration and rollout

Generate an additive EF migration with the local tool. Create the lifecycle table and add metadata columns and foreign keys to the existing sources. Keep the original tables and keys.
Use the existing startup migration process. There are no campaign rows at the upgrade boundary. Do not add data recovery, backfill, or nullability for older data. Keep nullability required by the current domain.
Do not add indexes beyond relationship and integrity needs without measured evidence.

Verify startup migrations from the preceding schema with empty campaign tables and from an empty database. Use only disposable local data. A down migration removes the added history metadata and lifecycle facts. It is not a data-preserving rollback.

## Requirements coverage and verification

Follow [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Reuse `CampaignTests`, its fixed clock and save and query interceptors, and the existing migration and notification cleanup tests. Use local PostgreSQL.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0022-AC-01 | Authoritative storage; writes; event ownership. | Create campaigns in both modes through HTTP. Read the three facts and verify one creation lifecycle row without copied participation or master data. |
| US-0022-AC-02 | Writes; event ownership. | Delete the only active account. Check both end facts, one completion, its previous status, and the deletion actor. Verify no campaign notification. |
| US-0022-AC-03 | Writes; event ownership. | Delete the only active account of an Ended campaign with an earlier completion. Check the two end facts and unchanged completions. |
| US-0022-AC-04 | Writes and consistency. | Inject a creation save failure and reuse the deletion version-conflict case. Check committed rows and account state from a fresh context. |
| US-0022-AC-05 | Contracts and access control. | Check directory and history access for anonymous and eligible callers. Check the removed detail route, missing campaign, and history scoped by campaign ID. |
| US-0022-AC-06 | Authoritative storage; writes. | Use the fixed clock and instance time zone near midnight. Check retained actor IDs after deletion. Run notification cleanup and verify history is unchanged. |
| US-0022-AC-12 | History query and pagination; contracts. | Check defaults, explicit pages, invalid bounds and offset, and an empty later page. Seed complete facts with period boundaries and a linked transfer. Check that `TotalCount` excludes the suppressed assignment end. Inspect the count and page SQL. |
| US-0022-AC-13 | History query and pagination; contracts. | Use facts with different effective dates, different recording times on the same date, and exact ties. Verify the sort across page boundaries and the absence of public item IDs and internal keys in JSON. |
| US-0022-AC-14 | Current campaign query; contracts. | Follow the creation Location. Check exact ID with other filters before paging. Check master and active user IDs before and after deletion. Check that a soft-deleted game does not remove the campaign. |
| US-0022-AC-08 | Event ownership and context; history query and pagination. | Check predecessor links, one master change, and no separate end item for transfer in the projected query. Verify the operation outcomes under #84 and #55. |
| US-0022-AC-09 | Event ownership; writes. | Under #85, check each transition, no-op, reactivation, and later completion against both current state and history. |
| US-0022-AC-10 | Event ownership and context. | Under #51, check mode direction and separate reactivation on Ended oneshot conversion. Check unchanged previous completions. |
| US-0022-AC-11 | Writes and consistency. | Under each later producer task, inject a write failure and verify that state, source facts, and required notifications do not commit. |

## Open questions and risks

- No open design decision remains for the #79 scope in this draft. Producer operations and same-day session master attribution belong to their own tasks.
- Count queries and large offsets can cost more as history grows. Verify PostgreSQL translation and local query plans before adding indexes. Do not add a cursor.
- Removing the detail route changes the response contract. The separate history request does not share a snapshot with the directory.

## Implementation sequence

1. Add the fourth EF source and source metadata. Generate and review the additive migration.
2. Extend `CampaignService.CreateAsync` and `UsersService.EndCampaignParticipationAsync` within their existing transactions.
3. Add the combined query, fixed-order paging, and history route. Use the current-state projection for directory pages and remove the detail route.
4. Extend the focused campaign, migration, and cleanup checks. Verify the final solution build and tests in devenv.
