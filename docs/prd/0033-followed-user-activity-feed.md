# Activity feed for followed users — PRD 0033

- Feature: `followed-user-activity-feed`
- Status: Approved
- Approved campaign logos: The user approved Git blob `bc662a5214c4604bed606cceea6c121484decedf`.
- Approved profile picture revision: The user approved draft Git blob `a5440a7011743f40e48b7ffcdff291682df21271`.
- Approved baseline: The user approved draft Git blob `e5dbe2f01f71014f039a0447e306846e1f0e901e`.
- Task: [Unrolld #66 (Vikunja 292)](https://todo.laufin.xyz/tasks/292).
- Story SDD: [Activity feed for followed users](../sdd/0044-followed-user-activity-feed.md).
- Related PRDs/SDDs: [User follows](0020-user-follows.md#business-rules), [profile visibility](0014-user-profiles.md#business-rules), [reviews](0008-game-system-ratings-and-reviews.md#business-rules), [campaign discovery](0021-campaign-creation-and-discovery.md#business-rules), [campaign history](0022-campaign-history.md#business-rules), [campaign participation](0023-campaign-participation-and-master-transfer.md#joining-and-returning), [campaign status](0025-campaign-status.md#history-and-notification), [session attendance](0028-automatic-campaign-session-accounting.md#held-status-and-attendance), [profile statistics](0031-profile-statistics.md#business-rules), and [shared list queries](../sdd/0009-shared-list-queries.md#components-and-data).

## Problem and desired outcome

Users need one place to see reviews, campaign activity, and first recorded plays from the people they follow.

## Users and scenarios

Story ID: `US-0033`.

As a signed-in user, I want an activity feed for the people I follow so that I can track their reviews and campaign participation.

- A viewer opens their feed to see recent activity.
- A viewer finds earlier visible activity from someone they just followed.
- A viewer discovers a game that someone they follow played for the first time in the application records.
- A viewer uses a feed item to open the related profile, review, campaign, or game.

## Scope

- One personal feed for the signed-in viewer.
- Review posts, campaign joins, campaign completions, and first recorded plays.
- One newest-first list with numbered pages.

## Non-goals

- Friendship, mutual follow requirements, or changes to follow actions and notifications.
- Changes to review writing, campaign operations, or session accounting.
- Campaign creation, additions to the game catalog, or a separate item for each scheduled or held session.
- Feed alerts, extra filters, alternate sorts, or a client interface in this repository.

## Business rules

### Access and visibility

1. A signed-in User, Moderator, or Admin can read only their own feed. Staff have no exception.
2. The feed uses the viewer's current one-way follows. It includes visible activity from before a follow. Unfollowing removes that account's items from the feed.
3. A current ban hides the followed account's items. When the ban ends, visible items return if the follow still exists. Account deletion removes the follow and its items.
4. A follow does not grant new access. A review item is visible only while the viewer can read the review. A campaign item uses the existing campaign read rules. A first-play item is visible only while the viewer can read the game in the ordinary catalog.

### Included activity

1. A followed user posts a review for a game system. The item uses the original posting time. An edit does not add an item or change its time.
2. A followed user accepts an invitation that starts participation in a oneshot or recurring campaign. A return counts as a new join. Initial membership from creation does not count.
3. A user manually completes a oneshot or recurring campaign. Show one item for each followed account that was an active participant at that completion. The participant does not need to be the person who completed the campaign.
4. A later join or departure does not change who was active at an earlier completion. A later manual completion can add more items. Closure from account deletion adds no feed item.

### First recorded play

1. Show one first-play item for each followed user and visible catalog game with attendance credit. Use the earliest credited session date across all campaigns for that game.
2. Use the same attendance rules as profile statistics. Both master and player credit count in either mode. A session without attendance credit does not count.
3. Use the current records. If a correction changes the earliest credited date, the item shows the new date. If no credit remains, remove the item.

### Item details and pages

1. An item identifies its activity type and followed account. It shows the current username and profile picture if available. A review item identifies the review and game system and shows the current game name. A campaign item identifies the campaign and shows its current name and available game logo. A first-play item identifies the game and shows its current name.
2. Campaign joins and completions use the time the application recorded each event. A first-play item shows the credited session's calendar date in the instance time zone, without a time of day. Show the latest date first. Timed items on the same date use the latest time first. Keep a stable order while the data does not change.
3. Combine all visible items before selecting a page. Use the existing numbered pages and count only visible items. No matches gives an empty list with a zero total.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0033-AC-01 | An eligible signed-in user or a caller without permission requests a feed. | Each eligible viewer can read only their own feed. Staff have no exception. Anonymous callers and callers without a recognized role cannot read it. |
| US-0033-AC-02 | A viewer follows an account that has visible older activity, then unfollows it. | Its eligible activity appears after the follow and disappears after the unfollow. An incoming follow alone does not add items. A mutual follow is not required. |
| US-0033-AC-03 | A followed account is banned, the ban ends, or the account is deleted. | Its items are absent while the account is banned. Visible items return when the ban ends if the follow still exists. Account deletion removes its items. |
| US-0033-AC-04 | A followed user posts or edits a review. The review is later deleted, or its game is hidden and restored. | The post adds one item with its original time. Edits add no item. A deleted review does not appear. A hidden game hides its review item until restoration. |
| US-0033-AC-05 | A followed user joins either campaign mode by invitation or returns by a new invitation. | Each successful invitation-based join adds one item. A pending, declined, or failed invitation does not. Campaign creation alone does not. |
| US-0033-AC-06 | A campaign in either mode is manually completed while some followed users are active and others are absent. | The feed shows one item for each followed user who was active at the time. Later participation changes do not change that attribution. |
| US-0033-AC-07 | A campaign is reactivated and manually completed again, or account deletion closes it. | Each manual completion has its own items. Reactivation alone and closure from account deletion add none. |
| US-0033-AC-08 | The viewer opens a page with mixed activity or an empty feed. | Items contain the specified references and current names. All kinds share the same newest-first order and pages. Ties are stable while data is unchanged. An empty feed has a zero total. |
| US-0033-AC-09 | A followed user receives master or player credit in more than one campaign for the same catalog game. | One item shows the earliest credited date, without a time of day. Sessions without credit do not set the date. Later sessions do not add another item. |
| US-0033-AC-10 | An attendance correction, cancellation, restoration, or session deletion changes the user's earliest credited date. | The item shows the earliest date that still gives credit. The item is absent if no credit remains. |
| US-0033-AC-11 | A game with first-play items is soft-deleted and later restored. | Its first-play items are absent while the game is hidden. Restoration shows them if attendance credit still exists. |
| US-0033-AC-12 | A followed user has no profile picture, adds or replaces it, or removes it. | Every visible item for that user shows the current picture if available. The feed does not show an earlier picture after replacement or removal. |
| US-0033-AC-13 | A user reads a join or completion for a campaign or oneshot. | Show the current logo of the visible game when available. Keep the item and its campaign name if the game is hidden or has no logo. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Show game logos for both campaign modes. | The user selected [WEB-49](0035-mobile-web-frontend.md#acceptance-criteria). |
| Use one-way follows and the three original activities. | [Task #66](https://todo.laufin.xyz/tasks/292) replaces the historical friend feed and its event list. |
| Keep existing visibility rules. | [User follows](0020-user-follows.md#business-rules) defines how bans, deletion, and permissions affect feed eligibility. |
| Include returns, not campaign creation. | The user selected each invitation-based join. [Campaign participation](0023-campaign-participation-and-master-transfer.md#joining-and-returning) defines this operation. |
| Count manual completions for active participants. | The user selected participation at completion and excluded closure from account deletion. |
| Include older visible activity and show current names. | The user selected all visible history and display names. [User profiles](0014-user-profiles.md#business-rules) uses the account's username. |
| Use one newest-first list. | The user selected the existing numbered pages, with 20 items by default and up to 100 per page, without filters or alternate sorts. |
| Add first recorded play as a fourth activity. | The user selected current attendance records and both session roles. [Profile statistics](0031-profile-statistics.md#business-rules) defines credit and game identity. The feed does not show hidden games. |
| Show the followed user's profile picture on each item. | The user requested the picture. [User profiles](0014-user-profiles.md#business-rules) shows the current picture when available. |

## Open questions

None for product behavior. The SDD will define the API contract, the position of date-only items among same-day items, and how to determine historical participation at completion.
