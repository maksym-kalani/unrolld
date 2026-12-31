# Game system ratings and reviews — PRD 0008

- Feature: `game-system-ratings-and-reviews`
- Status: Approved
- Approved author ID and sorting revision: Draft Git blob `7807e77e89be1eb94c0180f64d5170dcfee99230`, approved by the user.
- Approved baseline: Draft Git blob `1dd9827f40ab0d7491dc937b05f9cbca54f61562`, approved by the user.
- Approved author attribution revision: Draft Git blob `1ec2bb374fbaba364c1326721b64919d3e95ae72`, approved by the user.
- Related PRDs/SDDs: [Ratings and reviews SDD](../sdd/0016-game-system-ratings-and-reviews.md) (planned); [Game system discovery PRD](0004-game-system-discovery.md#business-rules), access and page rules; [User deletion PRD](0006-user-deletion.md#business-rules), linked records; [Game system management SDD](../sdd/0004-game-system-management.md#contracts-and-access-control), current deletion rules.

## Problem and desired outcome

Users need a way to share their opinions about a game system.
Other users can read these opinions to learn what players think of that system.

## Users and scenarios

Story ID: `US-0008`.

As a user, I want to leave a rating and review for a game system so that others can see my opinion.

- A signed-in user reads reviews for a game system.
- An author posts a review, changes it, or deletes it.
- A Moderator or Admin removes another author's review.

## Scope

- One review includes a rating and written text.
- Users can read a paged list of reviews for one game system.
- Authors can edit and delete their own reviews.
- Moderators and Admins can remove reviews by other authors.
- Reviews have rules for author account deletion and game system soft deletion.

This story can ship only after game system soft deletion replaces permanent deletion through the API.

## Non-goals

- Average ratings or rating summaries.
- Comments, a global review feed, additional review filters, or sorting by other fields.
- Changes to account moderation or to who can delete or restore a game system.
- A separate endpoint to look up a user by ID. The [user lookup task](https://todo.laufin.xyz/tasks/293) schedules it after game system soft deletion.

## Business rules

1. Signed-in users with the Admin, Moderator, or User role can post and read reviews.
2. Users without valid authentication or a recognized role cannot post, read, edit, or delete reviews.
3. Each user can have one review per game system. If a user posts again, the product rejects the post and directs the author to edit the existing review.
4. A review requires a whole-number rating from 1 through 5 and text that contains at least one non-whitespace character. The text limit is 2,000 characters.
5. Only the author can edit the rating or text. A valid edit keeps the original posting date.
6. The author, a Moderator, or an Admin can delete a review. Removal by a Moderator or Admin does not prevent the author from posting again.
7. The list shows reviews for one visible game system, newest first by default. Readers can sort by original posting date or rating in ascending or descending order.
8. The default list starts at page 1 and shows up to 20 reviews. Users can request page sizes from 1 through 100.
9. Each review shows the rating, text, author ID, and original posting date. Lists also identify the game and show the name and available avatar of a visible author. Do not show email addresses or edit dates.
10. If an author's account is deleted, the review stays visible on a visible game system. It still shows the original author ID without a username.
11. If a game system is soft-deleted, the product keeps its reviews but does not let users read, post, edit, or delete them.
12. If a game system is restored, its preserved reviews become visible again.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0008-AC-01 | A signed-in Admin, Moderator, or User posts a valid first review for a visible game system. | The review appears in that system's review list. Other signed-in users with a recognized role can read it. |
| US-0008-AC-02 | A person without valid authentication or a recognized role tries to read or change reviews. | The product denies access. The request does not create, change, or remove a review. |
| US-0008-AC-03 | An otherwise eligible user posts or edits a review with invalid input. | The product rejects a missing or invalid rating and missing, blank, or overlong text. It does not create or change a review. |
| US-0008-AC-04 | An author with an existing review tries to post again for the same game system. | The product rejects the post and directs the author to edit. The existing review remains unchanged. |
| US-0008-AC-05 | An author edits a review, or another user tries to edit it. | The product saves a valid change by the author and keeps the original posting date. It rejects a change by any other user. |
| US-0008-AC-06 | An author requests deletion of their review, or another user requests deletion of it. | The author, a Moderator, or an Admin can remove the review from the list. The product rejects deletion by another user without those roles. |
| US-0008-AC-07 | A Moderator or Admin removes a review, and the author posts a valid review for the same visible system. | If the author can still post, the product accepts the new review. The removal does not block it. |
| US-0008-AC-08 | A reader opens a review list or requests a different page. | Only reviews for that game system appear. The default is page 1 with up to 20 reviews, newest first. Valid page sizes range from 1 through 100. |
| US-0008-AC-09 | A reader opens a list that contains a review from an author whose account is not deleted. | The list identifies the game. Only visible authors have a username and optional avatar. Email addresses and edit dates stay private. |
| US-0008-AC-10 | An author's account is deleted and another user reads the review list for a visible game system. | The review still shows its rating, text, original posting date, and original author ID. It shows neither the former nor the replacement username. |
| US-0008-AC-11 | A game system with reviews is soft-deleted, and a user tries to read, post, edit, or delete a review for it. | No reviews are visible. The product does not create, change, or remove a review for that system. |
| US-0008-AC-12 | A game system is restored after soft deletion. | The review list shows the preserved reviews with their ratings, text, and original posting dates. |
| US-0008-AC-13 | A reader selects a sort field and direction. | Reviews follow the selected order by original posting date or rating. Both fields support ascending and descending order. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| The first release covers posting, reading, editing, and removal. | The user confirmed the scope and permission rules. The [Game system discovery PRD](0004-game-system-discovery.md#business-rules) supplies the recognized roles. |
| Each user can post one review per system. A rating and text are required. | The user confirmed the 1–5 scale, the 2,000-character limit, the nonblank rule, and the rejection of a second post. |
| Staff can remove another author's review but cannot edit it. | The user confirmed Moderator and Admin removal and allowed authors to post again after removal. |
| Show the newest reviews first by default. | The user selected both directions for posting date and rating. Page limits follow [game system discovery](0004-game-system-discovery.md#business-rules). |
| A review shows the author ID and original posting date with its rating and text. | The web review adds visible author names and avatars to list results. Keep the original ID and exclude edit dates. |
| Reviews keep the original author ID after account deletion. | The user confirmed the [deletion rules](0006-user-deletion.md#business-rules). Reviews show no username for a deleted or banned author. |
| Game system soft deletion must ship before reviews. | The user confirmed that soft deletion hides and preserves reviews, blocks all review actions, and lets reviews return if the system is restored. |
| Looking up a user by ID is separate work. | The user excluded it from this story and scheduled it after game system soft deletion in the [user lookup task](https://todo.laufin.xyz/tasks/293). |

## Open questions

None for this PRD. The soft-deletion and user lookup stories define their own requirements.
