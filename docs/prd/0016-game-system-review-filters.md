# Game system review filters — PRD 0016

- Feature: `game-system-review-filters`
- Status: Approved
- Approved requirements: Draft Git blob `0789263b90d706fb28296e29e2b95e736a7a0715`, approved by the user.
- Previous approved requirements: Draft Git blob `7ca863138ebc8e5e4e7857c4dbb1bb5017d7b8c6`, approved by the user before the route replacement.
- Story SDD: [Game system review filters and routes](../sdd/0024-game-system-review-filters.md).
- Related PRDs/SDDs: [Game system ratings and reviews](0008-game-system-ratings-and-reviews.md#business-rules); [ratings and reviews design](../sdd/0016-game-system-ratings-and-reviews.md#list-query); [user deletion](0006-user-deletion.md#business-rules); [soft delete and restore](0009-soft-delete-and-restore.md#business-rules).

## Problem and desired outcome

The existing list shows reviews for one game system at a time. Readers need one list to find an author's reviews across visible game systems.

## Users and scenarios

Story ID: `US-0016`.

As a user, I want to filter reviews by author so that I can read that author's reviews across game systems.

- A reader browses reviews from all authors across visible game systems.
- A reader selects an author, a game system, or both.
- A reader finds retained reviews by the original author ID after account deletion.

## Scope

- A general paginated review list in the API.
- Optional filters by author ID and game system ID.
- One review API for listing, creating, editing, and removing reviews. It replaces the nested game system review API.

## Non-goals

- Changes to review permissions, editable fields, or stored reviews.
- Compatibility routes for the old API, a separate review detail operation, or other filters or sort fields.
- A separate author lookup.

## Business rules

1. Signed-in users with the User, Moderator, or Admin role can read the general list. Other callers cannot read it.
2. Without either filter, the list includes reviews from all authors across visible game systems.
3. The author filter selects reviews with the specified author ID. The game system filter selects reviews with the specified game system ID.
4. If a reader uses both filters, each result must match both IDs. Page items and totals use the same filters. If no review matches an author filter, the list is empty.
5. The list does not show or count reviews of soft-deleted game systems. Restoration makes preserved reviews visible again when they match the filters.
6. Account deletion does not hide retained reviews on visible game systems. Retained reviews still show and match the original author ID without showing a username.
7. The general list uses the review fields from [PRD 0008](0008-game-system-ratings-and-reviews.md#business-rules) and the existing page rules. The default is page 1 with up to 20 reviews, newest first.
8. Readers can select a page size from 1 through 100. They can sort by original posting date or rating in either direction.
9. Readers use the game system filter to read reviews for one system. No visible matches produce an empty list.
10. To create a review, the author specifies the game system and supplies a rating and text. To edit or remove a review, the caller specifies the review ID only.
11. Review creation, editing, and removal keep the rules in [PRD 0008](0008-game-system-ratings-and-reviews.md#business-rules). An edit cannot move a review to another game system.
12. The product no longer offers the nested review operations for one game system.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0016-AC-01 | A signed-in User, Moderator, or Admin requests the general list. | The list uses the same review fields, page rules, and sort options as the existing list. |
| US-0016-AC-02 | A caller without valid authentication or a recognized role requests the general list. | The product denies access. |
| US-0016-AC-03 | Reviews exist from different authors on different visible game systems, and the reader uses no filters. | The list includes reviews from all authors and all visible game systems, subject to paging. |
| US-0016-AC-04 | The reader selects only an author with reviews on more than one visible game system. | The list contains only that author's reviews. It does not restrict them to one game system. |
| US-0016-AC-05 | The reader selects a visible game system, with or without an author filter. | The list shows and counts only reviews for that game system. If the reader also selects an author, it shows and counts only that author's reviews for that game system. |
| US-0016-AC-06 | The reader uses an author filter and no visible review matches the request. | The list contains no items and the total count is zero. |
| US-0016-AC-07 | A game system with reviews is soft-deleted and later restored. | While deleted, its reviews do not appear in items or totals, with or without filters. After restoration, matching reviews appear again. |
| US-0016-AC-08 | An author's account is deleted and a permitted reader filters by the original author ID. | Matching retained reviews on visible game systems remain available. They show the original author ID and no username. |
| US-0016-AC-09 | A reader requests reviews for a missing or soft-deleted game system through the general list. | The list is empty and the total count is zero. |
| US-0016-AC-10 | A caller tries to list, create, edit, or remove reviews through the old nested API. | The old review operations are not available. The caller must use the general review API. |
| US-0016-AC-11 | An authorized caller creates, edits, or removes a review through the general review API. | Creation uses the selected game system. Edits and removals select the review by its ID without a game system ID. Permissions and review visibility are unchanged. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Replace the nested review API without compatibility routes. | The user selected replacement. The game system filter keeps the ability to read reviews for one game system. |
| Specify the game system for creation and use the review ID for editing and removal. | The user selected writes by review ID for existing reviews. The [existing review rules](0008-game-system-ratings-and-reviews.md#business-rules) still apply. |
| Accept either filter alone or both together. | The user confirmed the four cases: no filters, author only, game system only, and both. |
| Keep the existing review access, fields, page rules, and sort options. | The user confirmed reuse of the [existing review rules](0008-game-system-ratings-and-reviews.md#business-rules). |
| Keep the existing game system visibility and retained author attribution rules. | The user confirmed reuse of the [review visibility rules](0008-game-system-ratings-and-reviews.md#business-rules) and [account deletion rules](0006-user-deletion.md#business-rules). |

## Open questions

None for the agreed product scope. The SDD will define the API contract.
