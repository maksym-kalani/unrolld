# Campaign participation and master transfer — SDD 0033

- Feature: `campaign-participation-and-master-transfer`
- Status: Approved
- Approved design: Draft Git blob `f8860c7885334e283d3bce3bdd32dd0cfaf53f70`, approved by the user.
- Ownership revision: The user directed that `CampaignService` own campaign cleanup without a general campaign write helper.
- Task: [Unrolld #84](https://todo.laufin.xyz/tasks/313)
- PRD: [Campaign participation and master transfer](../prd/0023-campaign-participation-and-master-transfer.md).
- PRD source revision: Git blob `23c90d174d739004259a389defee81150c57cbab`. It includes the user-approved limit of 25 active participants and retains the original approval record.
- Codebase inspected at: `84fd0b8cc810ba5adf003ab52dfff9e5c706c3a9`.
- Related PRDs/SDDs: [Project standards](0001-project-standards.md), [user deletion](0007-user-deletion.md), [notifications](0027-notifications.md), [instance time zone](0029-instance-time-zone.md), [follows](0030-user-follows.md), [campaign creation](0031-campaign-creation-and-discovery.md), and [campaign history](0032-campaign-history.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

`CampaignService.CreateAsync` is the precedent for campaign writes. Reuse its actor eligibility checks, EF context, clock, and instance time zone. Group operations use an existing campaign and do not check catalog game availability.

The sole-participant cleanup in `UsersService` is the precedent for deletion. Keep `UsersService.DeleteAsync` as the transaction owner. Move group cleanup and succession to `CampaignService`.

`NotificationsService.CreateAsync` already has a transaction overload. Reuse the account coordination and atomic notification pattern from `UsersService.ChangeFollowAsync`. This feature can notify more than one recipient.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use resource routes and return `204` on success. | Separate voluntary departure from removal. Replace the campaign's current master without a second confirmation request. | The user selected resource routes in the SDD interview. |
| Return `409` on a concurrent write conflict. Do not retry public group writes. | The caller can reload the campaign before it submits another request. The server does not apply a decision to new state without the caller's knowledge. | The user selected the conflict response in the SDD interview. |
| Keep the campaign version and existing open-row constraints. | Use tracked EF writes for one campaign version check. Do not add a lock table, a client version, or a separate writer. | [SDD 0031](0031-campaign-creation-and-discovery.md#creation-and-coordination) and task #84. |
| Save group facts and notifications in the caller's transaction. | There is no second commit, event dispatcher, or history write. Reuse the notification context and account coordination rules. | [SDD 0027](0027-notifications.md#storage-and-internal-creation), [SDD 0030](0030-user-follows.md#notification-overload), and [SDD 0032](0032-campaign-history.md#writes-and-consistency). |
| Keep join internal and accept the caller's transaction. | #55 can save the invitation response and participation together. #84 adds no invitation writer or route. | Task #84 and [SDD 0032](0032-campaign-history.md#context-and-constraints). |
| Put deletion-driven campaign changes in `CampaignService`. | The account service owns the deletion transaction. The campaign service owns membership, succession, completion, and campaign notifications. | The user directed the ownership revision. |

## Components and data

### Current state and history

Use `CampaignParticipant` as the stable account record in the campaign. An open `CampaignParticipationPeriod` identifies an active participant. An open `CampaignMasterAssignment` identifies the current master. Open rows have no `EndedAt` value.

Read the tracked campaign, required open periods, and current assignment in one query. Do not load closed history or join the game table. Read the stable participant separately for a join that needs to reuse a former participant's record.

Use the existing history cause values and authoritative sources in [SDD 0032](0032-campaign-history.md#event-ownership-and-context). Write end date, time, actor, and cause on a period when it closes. Write date, time, and actor when an assignment closes. A successor assignment stores its own cause and the previous assignment ID. Use one operation instant for the facts. Derive the effective date from the instance time zone.

### Group writes and coordination

1. Validate inputs before database access. Start a transaction and check the actor with `UserEligibilityHelper.LoadAsync`. Get the actor ID and security stamp from `IAuthContext`.
2. Load the current campaign state. Check the campaign and participant rules before tracked changes. Calculate the notification recipients from the proposed result.
3. Coordinate the eligible actor and required recipients with `UserTrackingHelper.TrackForWriteAsync`. Write each distinct account stamp in ordinal account ID order. Do not change security stamps or apply the actor's ban rules to recipients. If a selected recipient has since been deleted, return a conflict.
4. Mark `Campaign.Status` as modified and save to advance the campaign version before changing child rows. Save even if the status does not change. This prevents a stale writer from inserting a child row before EF detects its stale campaign version.
5. Apply the requested change. For a transfer, `CampaignService` explicitly saves the previous assignment's end before adding its successor. This avoids two open assignments during the write. Save the domain facts and required notifications before committing.

`Campaign.Version` remains mapped to PostgreSQL `xmin`. Keep the unique open-period and open-assignment indexes. Use the same version check for group writes, joining, and deletion. Map EF concurrency conflicts to the existing safe conflict response. If PostgreSQL aborts one of these transactions for a deadlock, return the same `409` without database details. Do not retry a failed or uncertain commit.

### Internal join handoff

Add an internal join method to the scoped `ICampaignService`. It requires the caller's transaction. It accepts the campaign ID, accepting account ID, acceptance instant, and current transaction. The accepting account is the actor for the start fact. Validate the account ID and require the current transaction on the same `AppDbContext`.

The #55 caller checks the invitation and accepting account and coordinates the account before join. It supplies the server's acceptance instant. It owns the commit or rollback. The join operation owns the campaign status, duplicate participation, and capacity checks. It counts open periods, including those of the creator and master. The limit is 25 active participants, as specified in [PRD 0023](../prd/0023-campaign-participation-and-master-transfer.md#joining-and-returning). It does not inspect or reserve invitations.

Check the campaign version before inserting the new period. Reuse the stable participant if present. Otherwise create one with a new ID. Insert one period with `InvitationAccepted`. Do not send an invitation notification or write session credit. Return only after the period is saved in the supplied transaction.

### Account deletion

Keep the existing account deletion endpoint and transaction. `UsersService` saves the account changes and calls `ICampaignService.EndParticipationForDeletedUserAsync` with the account, actor, deletion instant, and transaction. `CampaignService` uses the current transaction on the same scoped `AppDbContext`. It saves campaign changes but does not commit or roll back the transaction.

Load campaigns where the deleted account has an open period. Include the active participants and current master for each such campaign, including Ended campaigns.

1. Determine all required successors and notification recipients before writing campaign changes. Keep the master if it is not the deleted participant. Otherwise prefer the active creator among the remaining participants.
2. If the active creator is not a candidate and participants remain, find the earliest current `StartedOn` date. Select uniformly among the participants with that date. Do not use the recording time as a tie-breaker.
3. Coordinate distinct notification recipients before the campaign version checks. Preserve the existing deletion account write and recipient notification cleanup. Check every affected campaign version before saving its child changes.
4. Close only the deleted account's period. If the master changes, close the previous assignment before saving its successor. Use `AccountDeletion` for the period end and `AccountDeletionSuccession` for the new assignment.
5. If no participant remains, close the final assignment without a successor. If the status was not Ended, add one `LastParticipantAccountDeletion` completion and change the status to Ended. Keep all earlier completions.

Save all facts and required succession notifications before the deletion transaction commits. A conflict or failed write rolls back the account deletion, campaign facts, and notifications. Preserve the existing single-attempt deletion behavior. Do not close an assignment solely because of campaign completion.

### Notifications

Build each campaign notification in `CampaignService`. Specify its kind, text, and context together. Call the existing transaction overload once for each distinct required recipient, excluding the actor. The overload uses the current scoped context and does not commit. Do not add a batch contract or dispatch mechanism.

| Kind | Recipients after the change | Context beyond `actorUserId` and `campaignId` |
|---|---|---|
| `CampaignParticipantLeft` | Remaining active participants. | None. |
| `CampaignParticipantRemoved` | Removed participant and remaining active participants. | `participantUserId`: removed account. |
| `CampaignMasterChanged` | Current active participants. | `previousMasterUserId` and `newMasterUserId`. |

For succession, use the authenticated deletion actor. Send no departure or removal notification for deletion. Use generic title and description text without account profile data. Keep the existing notification timestamps, visibility, and retention rules.

## Contracts and access control

| Method and route | Request | Success |
|---|---|---|
| `DELETE /api/campaigns/{id:long}/participation` | No body. Use the current user as the participant. | `204 No Content` |
| `DELETE /api/campaigns/{id:long}/participants/{userId}` | No body. Use the target account ID from the route. | `204 No Content` |
| `PUT /api/campaigns/{id:long}/master` | `{ "userId": 42 }` | `204 No Content` |

Use `RequireUser` and `no-store` on the existing campaign controller. Do not accept actor or effective date inputs. Validate the numeric transfer ID with `[Range(1, long.MaxValue)]` and `RequestValidationHelper.Validate`. Use `RequestValidationHelper.ValidateId` for the removal account ID. Bind account IDs as positive numeric values.

Use shared Problem Details. Invalid input, including removal of oneself through the removal route, returns `400`. Missing or invalid authentication returns `401`. A caller without the required active campaign role returns `403`. A missing campaign or target without an active period returns `404` for an otherwise authorized request.

Return `409` for an Ended campaign, protected removal, master departure, selection of the current master, or a concurrent write conflict. The internal join also reports a conflict for a duplicate active period or full campaign. No public join route exists. Do not change directory or history responses.

## Migration and rollout

No schema migration, data rewrite, or dependency is needed. Use the existing foreign keys, version, open-row indexes, and history fields. The public routes add to the existing contract.

Deploy the multi-participant deletion support with the group operations, before #55 permits public invitation acceptance. After a campaign has multiple active participants, do not roll back to code that assumes one participant.

## Requirements coverage and verification

Follow [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Reuse `CampaignTests`, its fixed clock, `SaveProbe`, and the PostgreSQL and HTTP fixtures. Check stored results from a fresh context. Test the internal join in a scoped production service with a real transaction, as for internal notification creation. Do not add a test-only HTTP route.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0023-AC-01 | Group writes; contracts. | Transfer as master and as active creator. Cover creator self-appointment. Check the immediate directory result, predecessor link, and one history change. |
| US-0023-AC-02 | Group writes; current state and history. | Leave and remove in Ongoing or Paused campaigns. Check ended periods, causes, and unchanged campaign status. |
| US-0023-AC-03 | Contracts and access control. | Check anonymous, unauthorized, protected target, and Ended requests. Check unchanged rows, including notifications. |
| US-0023-AC-04 | Group writes; internal join. | Transfer away from the creator. Check rights before departure, after departure, and after rejoining. Check the same creator and both periods. |
| US-0023-AC-05 | Internal join. | Exercise the internal operation in the caller's transaction. Check a saved join and a caller rollback. Check the absence of a public route. |
| US-0023-AC-06 | Internal join. | Check the join from 24 to 25 active participants, rejection at 25, and duplicate active participation. |
| US-0023-AC-07 | Current state and history. | Use the fixed clock near midnight to check the local date and UTC recording time. Check retained attribution after deletion. |
| US-0023-AC-08 | Account deletion. | Delete a non-master and a master with remaining participants. Check the unaffected assignments or succession and unchanged prior facts. Include an Ended campaign. |
| US-0023-AC-09 | Account deletion. | Check creator preference and earliest current period by date. For a tie, check that the selection belongs to the eligible set. |
| US-0023-AC-10 | Account deletion. | Reuse the sole-participant cases. Check the final assignment end and the existing completion rules in Ongoing and Ended states. |
| US-0023-AC-11 | Notifications. | Read the inboxes for departure, removal, transfer, and succession. Check each recipient set, actor exclusion, and exact context. |
| US-0023-AC-12 | Group writes; account deletion; internal join. | Race two joins and two transfers. Inject a late notification failure. Race account deletion with a campaign write that notifies the deleted account. Check rollback and final invariants. Run the separate `40P01` check below. |

### PostgreSQL deadlock response and rollback

Use one account deletion that would replace the campaign master and notify two remaining participants. Send the deletion through the existing HTTP fixture. With `SaveProbe`, inject a `DbUpdateException` that contains a `PostgresException` with SQLSTATE `40P01` (`DeadlockDetected`). Inject it once, during the second notification save. At that point, the transaction has saved account and campaign changes and one notification, but has not committed.

1. Use `HttpAssert.ProblemAsync` to verify `409` and the existing Problem Details format. Check that the body omits the SQLSTATE, provider message, and database details.
2. Use a fresh context to compare membership periods, master assignments, history facts, and notifications with their pre-request state. Verify unchanged history through the campaign history route.
3. Verify that account deletion also rolls back. Check that the account remains active and its existing notifications remain.
4. Count deletion attempts with the existing probe. Verify one attempt and one injection. A second attempt must be detectable even after the one-shot fault clears.

Keep this check separate from the `DbUpdateConcurrencyException` version-conflict tests. Those tests do not prove the `40P01` response. Do not create a real lock cycle or add coordination infrastructure for this check.

Run the applicable repository checks in devenv after the changes are stable. Verify the new public routes on a standalone local API with disposable data. Verify the internal join and deletion races in the integration suite. These checks are planned, not executed.

## Open questions and risks

- No design question remains open in this draft.
- Several campaigns can share recipients. Concurrent deletions can lock accounts in different orders because each deletion writes its target first. A database deadlock aborts one transaction; it does not allow a partial result.
- Task #55 must use the same context and transaction for acceptance and join. There is no public join to use as a fallback.

## Implementation sequence

1. Add the campaign version write and assignment save order. Connect campaign cleanup to the existing deletion transaction. Update the deletion inventory in SDD 0007.
2. Add the internal join and verify it in the caller's transaction.
3. Add public group writes, notification calls, and controller routes.
4. Complete the focused unit and integration checks. Run the final repository checks and standalone API verification.
