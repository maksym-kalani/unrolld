# Campaign invitations — SDD 0034

- Feature: `campaign-invitations`
- Status: Approved. The user approved Git blob `4025b18e55f3691b5405321ea8fbbffc848c9dc3` for WEB-48–49.
- Approved design: Draft Git blob `3e37d450620c6615b5bb9d0750e99af07b240728`, approved by the user.
- Task: [Unrolld #55](https://todo.laufin.xyz/tasks/281)
- PRD: [Campaign invitations](../prd/0024-campaign-invitations.md).
- PRD source revision: Git blob `9dbbe4c02c2f5e055eba0e5eab4702e1db1a9e4c`, which records the approval and links to this design.
- Codebase inspected at: `493947952260bc355dc915367a345fbafe9b11ff` with the current invitation changes.
- Related SDDs: [Project standards](0001-project-standards.md), [user deletion](0007-user-deletion.md), [notifications](0027-notifications.md), [user follows](0030-user-follows.md), and [campaign participation](0033-campaign-participation-and-master-transfer.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

`CampaignService` owns campaign group writes. Reuse its active-membership query, manager check, campaign version check, and account coordination. Unlike transfer or removal, a send coordinates only the sender and the selected recipient.

`UsersService.ChangeFollowAsync` is the precedent for visible target lookup and transaction-scoped notification creation. `NotificationsService.QueryAsync` is the precedent for private pagination. Unlike a notification, a pending invitation has no expiry and stores a final decision after the recipient responds.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use one send route, one paged recipient list, and one response route. | Use the campaign route for creation and the owner route for recipient operations. Do not add a detail lookup or an ID filter. | The user selected three resource routes and one paged collection read only. |
| Keep the final decision on the invitation. | Keep the original ID and reject later responses with `409`. The private list shows only pending invitations. | The user selected retention of the final outcome. |
| Return the sender ID and the current visible username. | Use the same visibility rule as the user directory. An invitation remains usable when the sender profile is not visible. | The user selected visible name and ID. |
| Use the same scoped context and transaction for each write and its notification. | The invitation response and join cannot commit separately. Do not add a second membership or notification writer. | [SDD 0033](0033-campaign-participation-and-master-transfer.md#internal-join-handoff) and [SDD 0030](0030-user-follows.md#notification-overload). |
| Remove pending invitations during account deletion. | Reuse the set-based follow cleanup. Keep final decisions and prior notifications to accounts that are not deleted. | [PRD 0024](../prd/0024-campaign-invitations.md#responding) and the deletion pattern in [SDD 0030](0030-user-follows.md#follow-and-unfollow-writes). |

## Components and data

### Storage and reads

Add `CampaignInvitation`, its EF configuration, and `AppDbContext.CampaignInvitations`. Store a database-generated `bigint` identity key, campaign ID, sender ID, recipient ID, and UTC creation time. Use the existing account ID type and restricted foreign keys to the campaign and both accounts.

Store a nullable `Decision` as a bounded string enum with values `Accepted` and `Declined`. A null decision is pending. Use PostgreSQL `xmin` for tracked response updates, as for campaign writes. Add a unique filtered index on campaign and recipient for pending rows. Index the pending list by recipient, creation time descending, and ID ascending.

The list uses the signed-in recipient ID and a pending-row predicate. Reuse `ToPagedResponseAsync` with no tracking and the notification sort order. Project only the fields in the contract. Read the sender username and picture ID through `VisibleDirectoryUsers` at one UTC instant. Keep an invitation in the results if that query does not return its sender.
Extend `CampaignInvitationMapper.Project` for the pending list and embedded invitations. Project the optional logo from visible games by campaign game ID.
A hidden game must not remove the invitation. These read changes require no migration.

### Sending

1. Validate the request before database access. Start a transaction. Use `CampaignService` to check actor eligibility, active manager authority, and campaign status.
2. Find the target with ordinary account visibility. Reject a target that has an open participation period. Do not check the participant count or a follow relationship.
3. Coordinate the sender and recipient account stamps in ordinal ID order. Advance the campaign version from the authority and membership check. This detects a concurrent change to the campaign before invitation insertion.
4. Check for a pending invitation for this campaign and recipient. The unique index also protects this rule. Save one invitation and one `InvitationReceived` notification before commit.

### Responding and account deletion

1. Validate the decision before database access. Start a transaction. Check the signed-in recipient's eligibility. Find the invitation by its ID and recipient ID. Reject a non-pending invitation.
2. Coordinate the recipient and original sender with the existing ordered account stamp writes. The sender does not need current campaign authority. Do not apply the responding actor's ban check to the sender.
3. On acceptance, call `CampaignService.JoinAsync` with the server's acceptance instant and the current transaction. The join checks Ended status, duplicate participation, and the 25-person limit. It advances the campaign version. Decline does not call join or check campaign status.
4. Save the decision and its notification in the same transaction. Commit once after all required writes. The invitation version prevents a stale response from overwriting a final decision.

Use the existing notification transaction overload and fixed text without profile data. Set the campaign ID and invitation ID in each context. Set the sender as actor for `InvitationReceived`. Set the invited account as actor for `InvitationAccepted` and `InvitationDeclined`. Send both response kinds to the original sender.

In `UsersService.DeleteAsync`, use `ExecuteDeleteAsync` to remove pending invitations where the deleted account is the sender or recipient. Use the existing transaction after the account write. Keep answered records and campaign history. The existing cleanup still removes the deleted account's notifications. Do not remove or rewrite notifications to other accounts. Update the inventory in SDD 0007.

## Contracts and access control

| Method and route | Request and result |
|---|---|
| `POST /api/campaigns/{id:long}/invitations` | Accept `{ "userId": 42 }`. Return `201 Created` with no body or `Location` header. |
| `GET /api/users/me/invitations` | Accept `page` and `pageSize`. Return `200` with `PagedResponse<CampaignInvitationResponse>`. Do not accept an invitation ID or a different recipient ID as a selector. |
| `PUT /api/users/me/campaign-invitations/{id:long}/response` | Accept `{ "decision": "accept" }` or `{ "decision": "decline" }`. Return `204 No Content` after the first successful response. |

A list item contains `id`, `campaignId`, `campaignName`, `campaignStatus`, `senderUserId`, `senderUsername`, `createdAt` and `createdAtLocal`. Keep the UTC instant and add its instance-local value with offset as in [notifications](0027-notifications.md#contracts-and-access-control). Include optional `senderProfilePictureId` and `gameLogoId` for [WEB-48–49](0046-mobile-web-frontend.md#event-sentences-and-list-controls).
Use the existing campaign status names. Omit `senderUsername` and `senderProfilePictureId` when the sender profile is not visible. Do not return decisions, recipient IDs, or other account data. Use the default and maximum page sizes from `PagedRequest`.

Use `RequireUser`, `no-store`, and shared Problem Details. Use a positive-ID range for the numeric target ID, and `[Required]` and `[AllowedValues]` for the decision. Apply `RequestValidationHelper.Validate` at the service entry points. Account IDs are positive `long` values.

Use `400` for invalid request fields or paging. Use `401` for missing or invalid authentication. Use `403` for an eligible signed-in sender without active campaign authority. A missing campaign or unavailable target returns `404`. A missing invitation and another recipient's invitation give the same `404`.

Use `409` for a duplicate pending invitation, an active target, or a response to an answered invitation. Sending or accepting in an Ended campaign also returns `409`. Use `409` for a full campaign on acceptance and for a concurrent write conflict. Follow the existing provider error handling. Map a unique violation for only the pending invitation index to the duplicate conflict. Map PostgreSQL deadlocks to a safe conflict. Do not retry a write or an uncertain commit.

## Migration and rollout

Generate one additive migration with the local `dotnet-ef` tool. Add the empty invitation table, foreign keys, and indexes. Do not backfill or rewrite existing data. Apply the migration with the existing startup path. The new routes are additive.

A database down migration drops all invitation records. It does not undo membership or notifications. An older application does not clean up pending invitations during account deletion. Do not roll back to that application while pending invitations exist.

## Requirements coverage and verification

Use [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Reuse the HTTP and PostgreSQL fixtures, the fixed clock, `SaveProbe`, and `AsyncGate`. Read committed state from a fresh context.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0024-AC-01 | Sending | Send as active creator and current master. Cover both modes and sending to a full Paused campaign. Check pending state and unchanged membership. |
| US-0024-AC-02 | Sending; contracts | Check staff without authority, an active target, and missing, deleted, or banned targets. Check unchanged invitations and notifications. |
| US-0024-AC-03, WEB-48–49 | Storage and reads; contracts | Check recipient-only pagination, visible and hidden senders, pictures and logo visibility in both lists. Expire the notification and verify the invitation remains accessible. Check `404` for another recipient's response. |
| US-0024-AC-04 | Sending | Race two campaign managers for the same recipient. Check one pending invitation and one received notification. |
| US-0024-AC-05 | Responding | Accept, leave, receive another invitation, and accept again. Check the stable participant, both periods, and the instance date near midnight. |
| US-0024-AC-06 | Responding | Check a full campaign at 25 and an already active recipient. Verify the invitation stays pending and no response notification appears. |
| US-0024-AC-07 | Responding; contracts | Check blocked send and accept in Ended. Check a successful decline in Ended and unchanged membership. |
| US-0024-AC-08 | Responding and account deletion | Check that a transfer or departure by the sender does not block acceptance. Delete a sender and a recipient in separate cases. Check pending cleanup without removal of prior decisions. |
| US-0024-AC-09 | Responding and account deletion | Check the three inbox events, exact context, and recipient. Check that both final decisions remove invitations from the pending list. |
| US-0024-AC-10 | Responding and account deletion | Race acceptance against decline and a response against account deletion. Inject a notification failure after join. Check that failures leave no partial result. |

Run the applicable repository checks in devenv after implementation. Verify the public routes on a standalone local API with disposable data. These checks are planned, not executed.

## Open questions and risks

- A retained inbox notification can refer to an invitation that is no longer pending. The list does not return historical or deleted invitations.
- Separate count and page reads can give different results if a response commits between them. This follows the existing pagination contract.

## Implementation sequence

1. Add the entity, configuration, and additive migration.
2. Add invitation reads, writes, and account deletion cleanup. Update the deletion inventory.
3. Add the three routes and the focused tests.
4. Run the final checks and standalone API verification.
