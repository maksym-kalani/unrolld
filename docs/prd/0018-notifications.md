# Notifications — PRD 0018

- Feature: `notifications`
- Status: Approved
- Approved display details: The user approved Git blob `a82a3812dcf95748e762da2d1142f00a5eea799a` and confirmed avatar placement.
- Approved `CampaignModeChanged` revision: Git blob `4aeea32b32093350ec51250bd23d3f3d0e18845f`, approved by the user.
- Approved `CampaignDaysChanged` revision: Draft Git blob `dc3aa8b40fd601995a0c464f47dc0783246f368d`, approved by the user.
- Approved kind and context revision: The user approved draft Git blob `dd5bd1f834fdf951048d5f4799145cf75bba3460`.
- Approved inbox baseline: The user approved draft Git blob `754e47192b34d29840e4532570d0fb95c451c092`.
- Previous approval: The user approved draft Git blob `bef2841d9096d7fc6735204fd3a271d92a91fcd6`.
- Naming revision: The user approved seen terminology and campaign kind names without changes to event meaning.
- Related PRDs/SDDs: [Notifications SDD](../sdd/0027-notifications.md); [shared list queries](../sdd/0009-shared-list-queries.md); [user deletion](0006-user-deletion.md#business-rules); [profile favorite games](0015-profile-favorite-games.md#business-rules).

## Problem and desired outcome

Users need to see their notifications and identify unseen messages. Seen status helps users identify which messages still need their attention. The notification kind and context let clients identify the event and navigate to the related resource.

## Users and scenarios

Story ID: `US-0018`.

As a user, I want to view my notifications and identify unseen messages so that I can track what needs my attention.

- A signed-in recipient queries a page of their notifications.
- A signed-in recipient checks their unseen count without loading a page.
- A signed-in recipient marks selected notifications as seen.
- A signed-in user tries to change a notification for a different recipient.

## Scope

- Store notifications with a title, a description, one recipient, a seen status, a kind, and navigation context.
- One query operation for the recipient's paged notifications, with unseen-only and all modes.
- Mark a specified collection or all of the recipient's unseen notifications as seen.
- One separate operation that returns the recipient's unseen count without a notification page.
- Automatically delete seen notifications after 30 days. Remove all of the recipient's notifications when their account is deleted.

## Non-goals

- Notification triggers and the workflows for follows, invitations, campaigns, sessions, master roles, and characters. The new-follow trigger belongs to #58.
- Friend-request workflows. They are cancelled.
- Frontend notification UI and real-time delivery.
- Mobile push delivery, including FCM and APNs. The selection of events for push is separate work.
- A user action to mark a notification as unseen.

Historical API and schema sketches do not define requirements for this story.

## Business rules

1. Each notification has a text title and a separate text description. It has one recipient and a seen status.
2. New notifications are unseen. The application stores each notification and its current seen status.
3. The query, mark-as-seen operation, and unseen count use the signed-in recipient. The caller cannot select a different recipient. Staff have no exception.
4. The query shows unseen notifications by default. The recipient can select all to include both seen and unseen notifications that have not expired.
5. Both modes show the newest notifications first and use the existing pagination rules. Notifications with the same creation time keep a stable order while the data does not change.
6. The separate count operation returns the total number of unseen notifications for the recipient. The count does not depend on a query page or filter. It is zero when the recipient has no unseen notifications.
7. A selection requires 1 to 100 notification IDs. It marks only the selected unseen notifications as seen. The separate mark-all action applies to all unread messages for the signed-in recipient across all pages.
8. The operation succeeds without a change if all selected notifications are available and already seen. If any selected notification is missing, expired, or has a different recipient, the operation rejects the entire request. The rejection does not identify which notifications were unavailable.
9. After a successful seen status change, subsequent list and count requests use the saved status.
10. A seen notification expires 30 days after it was first marked as seen. Later requests do not change the expiry time.
11. The query does not show expired notifications. The application deletes them automatically without a user request. Unseen notifications do not expire under this rule.
12. Account deletion removes the deleted account's notifications.
13. Each new notification must have one of the kinds below and a context. For each kind, all listed context fields are required. Other context fields must be absent from the in-app response. Reject creation if the kind is unknown or the context does not match the kind.
14. A future mobile push payload contains only the title and description. It does not contain the kind, the context, or navigation IDs. The server can use the kind to select events for push.

| Kind | Required context fields |
|---|---|
| `NewFollower` | `actorUserId` |
| `InvitationReceived` | `actorUserId`, `campaignId`, `invitationId` |
| `InvitationAccepted` | `actorUserId`, `campaignId`, `invitationId` |
| `InvitationDeclined` | `actorUserId`, `campaignId`, `invitationId` |
| `SessionDateChanged` | `actorUserId`, `campaignId`, `sessionId` |
| `SessionCancelled` | `actorUserId`, `campaignId`, `sessionId` |
| `CampaignDaysChanged` | `actorUserId`, `campaignId` |
| `CampaignModeChanged` | `actorUserId`, `campaignId` |
| `CampaignCompleted` | `actorUserId`, `campaignId` |
| `CampaignParticipantLeft` | `actorUserId`, `campaignId` |
| `CampaignParticipantRemoved` | `actorUserId`, `campaignId`, `participantUserId` |
| `CampaignMasterChanged` | `actorUserId`, `campaignId`, `previousMasterUserId`, `newMasterUserId` |
| `YearlyRecapReady` | `recapId`, `year` |

[PRD 0028](0028-automatic-campaign-session-accounting.md#schedule-setup-and-changes) defines when to send `CampaignDaysChanged`.
[PRD 0029](0029-oneshot-to-recurring-conversion.md#business-rules) defines when to send `CampaignModeChanged`.
[PRD 0034](0034-personal-yearly-play-recap.md#delivery-retention-and-access) defines when to send `YearlyRecapReady`.

`campaignId` identifies the campaign, not the catalog game.
Show current names for visible users and available campaigns in the inbox. Keep display details separate from the required context.
Do not show a hidden account's name, picture or profile link. Keep the message available without these details.

For `NewFollower`, `actorUserId` identifies the follower. For `InvitationReceived`, it identifies the sender. For `InvitationAccepted` and `InvitationDeclined`, it identifies the user who responded. For all other kinds with an actor, it identifies the user who did the action. `YearlyRecapReady` has no actor.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0018-AC-01 | The application stores a new notification. | It keeps the title and description as separate text fields. It assigns the notification to one recipient and stores it as unseen. |
| US-0018-AC-02 | A signed-in user views notifications and gets the unseen count. | Both lists and the count include only that user's notifications. A caller who is not signed in cannot use these operations. Staff cannot view another user's notifications. |
| US-0018-AC-03 | The recipient queries notifications with no filter, selects unseen only, or selects all. | An omitted filter and unseen only both exclude seen notifications. All includes seen and unseen notifications that have not expired. Both modes show newest first, use the shared pagination rules, and keep a stable order for equal creation times. The pagination total counts all matches for the selected mode. When none match, the list is empty and the pagination total is zero. |
| US-0018-AC-04 | The recipient sends one unseen notification ID and requests the lists and count again. | The selected notification stays in the full list as seen. It leaves the unseen list, and the unseen count decreases by one. Other notifications do not change. Repeating the action before expiry succeeds without a change. |
| US-0018-AC-05 | The recipient sends multiple IDs for available notifications, some of which are already seen. | The application marks all selected unseen notifications as seen in one operation. The unseen count decreases by the number of notifications that changed. Unselected notifications do not change. A request with no IDs or more than 100 IDs changes nothing and is rejected. |
| US-0018-AC-06 | A caller is not signed in, or the collection includes a missing, expired, or different recipient's notification. | The application rejects the entire request and does not change any notification. A missing, expired, or different recipient's notification gives the same result. The response does not identify the unavailable IDs. Staff have no exception. |
| US-0018-AC-07 | The application deletes an account with notifications. | The application removes that account's notifications. Notifications for other recipients do not change. |
| US-0018-AC-08 | The recipient marks a notification as seen in a request with one or more IDs. | The all list shows it until 30 days have elapsed since it was first marked as seen, unless the account is deleted. At expiry it leaves the all list. The application deletes it automatically. Later requests do not extend retention. Unseen notifications remain available, and expiry does not change the unseen count. |
| US-0018-AC-09 | A signed-in recipient requests the unseen count without querying a list. | The count includes all unseen notifications for the recipient and no notifications for other recipients. It does not return notification items. It decreases after a successful seen status change and is zero when no unseen notifications remain. A caller who is not signed in cannot get a count. |
| US-0018-AC-10 | A recipient reads a notification from the inbox. | The response contains the kind as a stable string and the context with only the fields for that kind. |
| US-0018-AC-11 | The application tries to create a notification with an unknown kind or missing or incompatible context data. | Creation fails without a database change. |
| US-0018-AC-12 | A recipient marks all notifications as seen. | Mark all their unseen messages, even if there are more than 100. Preserve previous seen times and other recipients' messages. An empty inbox requires no change. |
| US-0018-AC-13 | The recipient reads an event about a person or campaign. | Show current visible names and the available game logo for either campaign mode. Keep each visible user's avatar before their username. Keep the notification if the related user, campaign or logo is unavailable. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Show available event details without changing access. | The user requested linked names and game logos in [WEB-48–49](0035-mobile-web-frontend.md#acceptance-criteria). |
| Keep notification access private and exclude delivery and triggers. | The supplied description and acceptance criteria define the scope. The new-follow trigger remains in #58. |
| Use the shared pagination rules. | The user selected unseen only by default and an all option. |
| Provide a separate unseen count operation. | The user requested a count endpoint in addition to the query and mark-as-seen endpoints. |
| Show newest notifications first in both modes. | The user selected newest first with a stable order for equal creation times. |
| Keep selection and mark-all actions separate. | [WEB-38](0035-mobile-web-frontend.md#acceptance-criteria) adds mark-all. Keep the 100-ID limit and validation for explicit selections. |
| Allow retries of seen status changes. | The user selected a successful result without a change if all selected notifications are available and already seen. |
| Delete seen notifications after 30 days. | The user selected automatic deletion 30 days after the first seen status change. Later requests do not restart the clock. |
| Remove notifications on account deletion. | The user selected removal, as for [profile favorites](0015-profile-favorite-games.md#business-rules). |
| Add kind and context to in-app notifications only. | The user specified the ten kinds and their context fields. The user limited future mobile push to title and description. |

## Open questions

None for the in-app inbox. The selection of events for mobile push is outside this story.
