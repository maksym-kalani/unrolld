# User follows — PRD 0020

- Feature: `user-follows`
- Status: Approved
- Approved baseline: Draft Git blob `bb6fcf3ff3ed5885729fb8c47f9ab38094061af5`, approved by the user.
- Repeat-request revision: The user directed follows to match the rejection behavior of profile favorites.
- Directory revision: The user selected two filters on the ordinary directory instead of separate read operations.
- Validation revision: The user directed rejection of ambiguous follow filters after live verification.
- Release: v0.1
- Task: #58
- Related PRDs/SDDs: [User profiles](0014-user-profiles.md#business-rules), [user discovery](0005-user-discovery.md#business-rules), [notifications](0018-notifications.md#business-rules), and [shared list queries](../sdd/0009-shared-list-queries.md).
- Story SDD: `docs/sdd/0030-user-follows.md` (planned).

## Problem and desired outcome

Users need to choose whose activity they see in their personal feed. They can follow another user without making a friend request. The followed user receives an in-app notification.

## Users and scenarios

Story ID: `US-0020`.

As a user, I want to follow another user so that I can see their supported activity.

- A signed-in user follows or unfollows another account.
- The followed user opens the follower's profile from the in-app notification.
- A signed-in user checks their follow status on a profile or filters the directory by their own follows.

## Scope

- Follow and unfollow one user at a time.
- The signed-in viewer's follow status on a visible profile.
- Ordinary directory filters for accounts the caller follows and accounts that follow the caller.
- A `NewFollower` notification for each new follow.
- Saved follow relationships for use by the personal feed in #66.

## Non-goals

- Friend requests, friend-request responses, and friend lists. This story replaces the cancelled friend-request model.
- Feed presentation, event coverage, and end-to-end feed verification (#66).
- Notification inbox and acknowledgement changes (#9).
- Mobile push selection and delivery for this event (#78).
- Separate follow list operations or filters on another account's relationships.

## Business rules

1. A signed-in User, Moderator, or Admin can change only their own follows. Staff have no exception.
2. A follow has one direction. It does not require approval and does not create a follow in the other direction.
3. A user cannot follow their own account. A follow request uses ordinary profile visibility. Missing, deleted, and currently banned targets give the same unavailable result.
4. The product rejects a request to create an existing follow. It does not change the follow or create another notification.
5. A user can remove their own follow, including a saved follow of a banned account. The product rejects removal if no follow exists. Unfollowing does not change a follow in the other direction or remove an existing notification.
6. A new follow and its notification succeed together. The followed account owns the unread `NewFollower` notification. Its context contains `actorUserId`, which identifies the follower. The follower's profile keeps its existing access rules.
7. The notification uses the ownership, read-status, and retention rules in [PRD 0018](0018-notifications.md#business-rules). A new follow after unfollowing creates a new notification.
8. A visible profile shows whether the signed-in viewer follows that account.
9. The ordinary directory can filter by the accounts the caller follows, the accounts that follow the caller, or both directions. A true filter selects accounts with that relationship. A false filter excludes them. An omitted filter does not restrict that direction.
10. Follow filters combine with existing directory filters, sorting, and pagination. Directory visibility, item fields, and totals do not change. No matches gives an empty page. Reject blank, invalid, or conflicting values for a follow filter. Repeated values that agree do not change the result.
11. A current moderation ban keeps saved follows but hides the account from the directory and its activity from the feed. When the ban ends, the saved follows apply again. Account deletion removes follows in both directions.
12. The saved follow makes supported activity eligible for the follower's feed. A follow does not grant access to activity the follower otherwise cannot see. #66 defines supported activity and verifies that it appears in the feed.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0020-AC-01 | An eligible signed-in user follows another visible account. | The follow takes effect without approval. The other account does not follow the caller unless it makes its own follow. |
| US-0020-AC-02 | A caller tries to follow themselves, act without permission, or follow a missing, deleted, or currently banned account. | The request fails without a follow or notification. The result does not distinguish missing, deleted, and currently banned targets. |
| US-0020-AC-03 | A new follow succeeds. | The followed user receives one unread `NewFollower` notification. Its context contains only `actorUserId`. The ID opens the follower's profile when it is visible. The notification uses the shared rules in #9. |
| US-0020-AC-04 | A caller tries to create an existing follow or remove an absent follow. | Creation of a duplicate returns a conflict. Removal of an absent follow returns not found. Neither changes the relationship or creates a notification. |
| US-0020-AC-05 | A caller unfollows an account, including a banned account with a saved follow. | Only the caller's follow is removed. Prior notifications remain subject to #9. A later eligible follow creates a new notification. |
| US-0020-AC-06 | A signed-in viewer opens a visible profile before and after following or unfollowing. | The profile reports the viewer's current follow status, not the other account's follow status. |
| US-0020-AC-07 | A signed-in caller filters the ordinary directory by following, followers, or both. | Results show visible matches for the caller in the selected directions. Both true filters show only mutual follows. False excludes accounts with that relationship. Omission does not restrict that direction. Existing directory fields, filters, sort order, and pagination still apply. Blank, invalid, and conflicting filter values are rejected. |
| US-0020-AC-08 | Either account is banned, the ban ends, or either account is deleted. | A banned account does not appear in directory results. Existing follows apply again when the ban ends unless a user removed them. Deletion removes incoming and outgoing follows. |
| US-0020-AC-09 | A follow or unfollow succeeds. | The saved relationship is available to the feed after follow and is absent after unfollow. #66 verifies the resulting feed items. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Use one-way follows, not friend requests. | The supplied story specifies one-way follows without approval for v0.1. |
| Include unfollow and reject duplicate follows and absent removals. | The user selected unfollow and then directed both repeat requests to match [profile favorites](0015-profile-favorite-games.md#business-rules). |
| Use ordinary profile visibility. | The user selected rejection of self-follows and unavailable targets. A ban keeps the relationship. Deletion removes relationships in both directions. |
| Show follow status and filter the ordinary directory. | The user selected viewer follow status and two directory filters. Both true select mutual follows. False excludes accounts with the selected relationship. |
| Keep the ordinary directory controls. | The user selected existing item fields, filters, sorting, and pagination. |
| Use the shared notification contract. | The supplied story specifies `NewFollower`, `actorUserId`, and the existing #9 rules. |
| Save follows in #58 and verify feed items in #66. | The user selected the saved relationship as the handoff to the feed story. |

## Open questions

None for product behavior. The SDD will specify the API and storage design.
