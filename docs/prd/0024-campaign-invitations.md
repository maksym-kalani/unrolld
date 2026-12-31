# Campaign invitations — PRD 0024

- Feature: `campaign-invitations`
- Status: Approved
- Approved requirements: Draft Git blob `af02289060090ef80d189f7be97db196e553115f`, approved by the user.
- Task: [Unrolld #55](https://todo.laufin.xyz/tasks/281)
- Story SDD: [Campaign invitations](../sdd/0034-campaign-invitations.md).
- Related PRDs/SDDs: [Notifications](0018-notifications.md#business-rules), [user follows](0020-user-follows.md#business-rules), and [campaign participation and master transfer](0023-campaign-participation-and-master-transfer.md#business-rules).

## Problem and desired outcome

Groups form outside Unrolld. Campaign managers need to invite platform users. Recipients need to respond without losing access to pending invitations when notifications expire.

## Users and scenarios

Story ID: `US-0024`.

As an active campaign creator or current master, I want to invite a platform user so that our group can record participation together.

As a recipient, I want to find and respond to my pending invitations.

## Scope

- Sending an invitation to one account for one campaign.
- A private list of the recipient's pending invitations, with enough information to identify each campaign and sender.
- Acceptance, decline, and return after an earlier participation period ends.
- In-app notifications for sending and responding.

## Non-goals

- Public joining, recruitment, sender cancellation, and invitation expiry.
- New campaign status or mode operations, changes to character data, and session credit.
- Changes to notification retention or mobile push delivery.

## Business rules

### Sending and access

1. Only the active creator or current master can send an invitation. A staff role does not give this permission.
2. Both campaign modes permit invitations. An invitation stays linked to the same campaign after a mode change.
3. An invitation targets one visible account that is not an active participant. Missing, deleted, and currently banned targets give the same unavailable result.
4. A friendship or follow is not necessary. A pending invitation does not reserve a place. Check the participant limit at acceptance, not at sending.
5. Keep at most one pending invitation for each campaign and recipient. Reject a duplicate from either campaign manager without changing the invitation or sending another notification.
6. Only the recipient can see their pending list or respond to an invitation. Staff have no exception. The list does not depend on notification retention.

### Responding

1. Ongoing and Paused campaigns permit sending and responding. In an Ended campaign, the recipient can decline but cannot accept. No one can send an invitation until reactivation.
2. A pending invitation has no time limit. It stays available if its sender loses campaign authority. It becomes unavailable if the sender or recipient account is deleted.
3. Acceptance starts one participation period on the acceptance date in the instance time zone. A former participant keeps earlier periods and saved character details. Participation does not start before acceptance.
4. Reject acceptance if the recipient is already active or 25 participants are active. A rejected acceptance does not change the invitation, membership, or notifications.
5. A decline does not change membership. Each invitation permits only one successful response. An accepted or declined invitation leaves the pending list.
6. A former participant can return only after accepting a new invitation. Task #52 owns attendance credit and does not credit earlier sessions or gaps in participation.

### Notifications and consistency

| Action | Notification | Recipient | Actor |
|---|---|---|---|
| Send | `InvitationReceived` | Invited account | Sender |
| Accept | `InvitationAccepted` | Original sender | Invited account |
| Decline | `InvitationDeclined` | Original sender | Invited account |

1. Each successful action creates one notification. Use the context and retention rules in [PRD 0018](0018-notifications.md#business-rules). A received notification identifies its invitation.
2. The invitation change, any new participation, and the required notification succeed or fail together. Concurrent requests do not create duplicate pending invitations or successful responses.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0024-AC-01 | The active creator or current master invites a visible nonmember in an Ongoing or Paused campaign. | One pending invitation appears for the recipient. No participation or reserved place results. Friendship and follow status do not affect the result. |
| US-0024-AC-02 | A caller without campaign authority sends an invitation, or a manager targets an active participant or unavailable account. | The request fails without an invitation or notification. Unavailable targets give the same result. |
| US-0024-AC-03 | The recipient opens their pending list after the inbox notification expires. | The invitation is still visible and can receive a response under the usual rules. Other users cannot see it in their pending list or respond to it. |
| US-0024-AC-04 | Two sends target the same campaign and recipient before the recipient responds. | Only the first successful send creates a pending invitation and notification. The other send fails, including when the sends overlap. |
| US-0024-AC-05 | The recipient accepts a pending invitation to an eligible campaign, including after prior participation ended. | Exactly one active period starts on the instance calendar date of acceptance. Earlier periods and saved character details remain unchanged. |
| US-0024-AC-06 | The recipient accepts while already active or when 25 participants are active. | Acceptance fails. The invitation remains pending and no participation or response notification is added. |
| US-0024-AC-07 | Someone attempts to send, accept, or decline while the campaign is Ended. | Sending and acceptance fail without changes. An eligible recipient can decline without changing membership. |
| US-0024-AC-08 | The sender loses campaign authority, or the application deletes the sender or recipient account. | Loss of campaign authority does not change pending invitations. Deletion makes the affected pending invitations unavailable for response. |
| US-0024-AC-09 | A send, acceptance, or decline succeeds. | The applicable account receives one notification with the correct actor, campaign, and invitation. A successful response removes the invitation from the pending list. |
| US-0024-AC-10 | A required write fails, or responses to one invitation overlap. | A failed action leaves no partial result. At most one response succeeds and creates a notification. A decline creates no membership. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Use #84's membership rules and the existing notification contract. | [Task #55](https://todo.laufin.xyz/tasks/281), [PRD 0023](0023-campaign-participation-and-master-transfer.md#joining-and-returning), and [PRD 0018](0018-notifications.md#business-rules). |
| Keep a private pending list and reject duplicate pending invitations. | The user selected both rules during task #55 refinement. |
| Keep invitations after campaign authority changes, but not after account deletion. Do not add a lifetime or sender cancellation action. | The user selected both rules during task #55 refinement. |
| Invite visible nonmembers and check capacity only at acceptance. Use a limit of 25 active participants. | The user selected the send rules and raised the limit during task #55 refinement. See [PRD 0023](0023-campaign-participation-and-master-transfer.md#joining-and-returning). |
| Permit decline in an Ended campaign. | The user selected decline without a membership change during task #55 refinement. |

## Open questions

None for product behavior. The SDD will specify the API, storage, and concurrency design.
