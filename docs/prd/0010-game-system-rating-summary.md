# Game system rating summary — PRD 0010

- Feature: `game-system-rating-summary`
- Status: Approved
- Approved rating sort revision: Draft Git blob `eb5ad08fa5f22d63059b1e4a4cf494cffb1fd046`, approved by the user.
- Approved baseline: Draft Git blob `23f208db3bcad07dab5d7147704b3a55230ebb70`, approved by the user.
- Related PRDs/SDDs: [Game system discovery](0004-game-system-discovery.md#business-rules), access; [ratings and reviews](0008-game-system-ratings-and-reviews.md#business-rules), review rules; [user deletion](0006-user-deletion.md#business-rules), review retention; [soft delete and restore](0009-soft-delete-and-restore.md#business-rules), visibility; [rating summary SDD](../sdd/0017-game-system-rating-summary.md).

## Problem and desired outcome

Users need to know what other players think of a game system without reading each review.
The average rating and rating count show player opinion and the number of reviews that contribute to it.

## Users and scenarios

Story ID: `US-0010`.

As a user, I want to see a game system's average rating and rating count to understand player opinion.

- A signed-in user sees the summary while they browse game systems or read one system's details.
- A signed-in user can read the summary without opening the review list.
- A signed-in user sorts active game systems by rating count or average rating.

## Scope

- Add the rating summary to existing game system list and detail API responses.
- Add sorting by rating count and average rating to the active game system list.
- Use the existing discovery permissions and review retention rules.

## Non-goals

- User interface changes.
- Ranked lists and weighted ratings.
- Changes to review permissions, the rating scale, or review pagination.

## Business rules

1. A visible game system has a rating count and, if it has reviews, an average rating. With no reviews, its count is zero and it has no average.
2. Each retained review for the system contributes one rating on the existing 1–5 scale. Reviews by deleted authors still contribute.
3. The selected review page does not change the summary.
4. Calculate the arithmetic mean of the ratings. Round the result to the nearest tenth. If the result is halfway between two tenths, use the higher tenth.
5. The summary shows the effect of a successful review creation, edit, or deletion within five seconds. It can update sooner.
6. The list and details use the same current summary for a game system. Separate reads can differ if the summary changes between them.
7. Soft deletion hides the summary, including in staff recovery lists. Restoration makes the summary available again from the retained reviews.
8. The active game system list supports ascending and descending order by rating count and by average rating. The default order remains name ascending.
9. Rating count order uses a count of zero for systems without reviews.
10. Average rating order uses the same rounded value as the response. Systems without an average come last in both directions.
11. If two systems have the same selected sort value, their IDs determine the order, lowest first. This rule also applies between systems without an average.
12. The product rejects rating sorts in staff recovery lists, including lists that contain both active and deleted systems.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0010-AC-01 | A user with discovery access lists visible systems or reads a visible system's details. | Both results give the rating count and average rating for each visible system with reviews. Discovery access does not change. |
| US-0010-AC-02 | One system has ratings of 3, 4, 5, and 5. The user selects one review per page or requests an empty review page. | The summary shows a count of 4 and an average of 4.3. It does not change with the review page or include ratings from other systems. |
| US-0010-AC-03 | A review creation, edit, or deletion succeeds. | The summary shows the effect of the change within five seconds. |
| US-0010-AC-04 | A visible system has no reviews, or its last review is removed and the summary has updated. | The list and details show a count of zero and no average rating. |
| US-0010-AC-05 | A user reads the list and details with no intervening summary change. | The values match and use the same rounding rule. |
| US-0010-AC-06 | An author's account is deleted and their review remains. | The review still contributes to the average and count. Account deletion does not change the summary. |
| US-0010-AC-07 | A system with reviews is soft-deleted, then restored. | The summary is unavailable while the system is deleted, including in staff recovery lists. After restoration, the summary uses the retained reviews. |
| US-0010-AC-08 | The user sorts active systems by rating count in either direction. | The list orders all matching systems by their counts before selecting the page. Zero is a valid count. Equal counts use ascending system ID. |
| US-0010-AC-09 | The user sorts active systems by average rating in either direction. | The list orders all matching systems by the average it returns. It puts systems without reviews last. Equal averages and missing averages use ascending system ID. |
| US-0010-AC-10 | An authorized staff user requests a recovery list sorted by rating count or average rating. | The product rejects either sort for a list of deleted systems or a list of both active and deleted systems. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Add an API-only summary to the existing discovery responses. | The user confirmed the scope and adopted the [discovery access rules](0004-game-system-discovery.md#business-rules). |
| Use all retained ratings at equal weight. | The story excludes weighting. The user adopted the [review rules](0008-game-system-ratings-and-reviews.md#business-rules) and [account deletion rules](0006-user-deletion.md#business-rules). |
| Round to one decimal, with ties rounded up. | The user selected one decimal and confirmed the rounding rule. |
| Allow up to five seconds for updates. Use the same current summary in both responses. | The user selected the update limit and confirmed that both responses use the same summary. |
| Hide the summary during soft deletion. | The user adopted the [soft-delete rules](0009-soft-delete-and-restore.md#business-rules) and confirmed that staff recovery lists do not show deleted systems' summaries. |
| Add rating count and rounded average sorts to the active list. | The user confirmed both directions, ascending ID ties, and the current default sort. The user chose to put unrated systems last for average sorting. |
| Do not allow rating sorts in recovery lists. | The user selected active lists only. |

## Open questions

None for this PRD. The SDD will define the response fields and how the API gets the summary.
