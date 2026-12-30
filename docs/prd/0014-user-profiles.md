# User profiles — PRD 0014

- Feature: `user-profiles`
- Status: Approved
- Link revision approval: The user approved Draft Git blob `d592cef94e50e7788af1bf2b19f66f7f23b985c8` and explicitly directed use of standard `[Url]` validation as for game-system links.
- Access revision approval: The user approved Draft Git blob `0df4497805cfb677ee21b1b7116285e51665662a`.
- Previous approval: Draft Git blob `f879c36ae01309b63711868c4b0297d871a0ed9d` records the previous owner-only scope.
- Related PRDs/SDDs: [User profiles SDD](../sdd/0021-user-profiles.md); [user discovery](0005-user-discovery.md#business-rules); [user deletion](0006-user-deletion.md#business-rules); [user moderation](0007-user-moderation.md#business-rules); [file uploads](0011-file-uploads.md#business-rules); [game system links](0012-game-system-links.md#business-rules).

## Problem and desired outcome

Users need a separate profile to learn about other users and find their external pages.
Owners need to manage their links. Admins need to correct or remove links on other accounts, including accounts with a current ban.

## Users and scenarios

Story ID: `US-0014`.

As a user, I want to view other users’ profiles and manage my profile links so that we can learn about each other.

- A signed-in user opens a profile for an account that they can find through ordinary discovery.
- An owner adds a link, edits its label or address, or removes it.
- A Moderator or Admin reads a banned account's links in the staff directory.
- An Admin replaces links on another account, including an account with a current ban.
- A signed-in user reads a profile with no avatar or no links.

## Scope

- A separate API profile view with the existing username, current avatar, account creation date, role names, and saved links.
- Link changes by the owner or an Admin.
- Saved links in staff directory results for accounts that are not deleted.
- Move creation date and role names from ordinary directory results to the profile.

## Non-goals

- A client page or link editing controls.
- Username changes, separate display names, or changes to account roles.
- Changes to avatar management, file storage, or avatar download access.
- Changes to directory access, visibility, search, filters, sorting, or paging. Staff directory fields other than links and visible avatar references stay unchanged.
- Anonymous profile access, a separate staff profile, or automatic visits to external addresses.
- Favorite games, profile statistics, campaign information, or session dates.

## Business rules

1. User, Moderator, and Admin can view profiles after authentication. The same account visibility rules apply as in ordinary discovery. Staff do not get an exception.
2. Deleted accounts and accounts with a current moderation ban do not have a visible profile. An unavailable profile does not distinguish these accounts from a missing account.
3. A visible profile shows the existing username, current avatar if present, creation date, role names, and saved links.
4. Ordinary directory results contain only account ID, username, and the current avatar reference if present. The ordinary directory still supports sorting by creation date.
5. Account owners can change their own links. Admins can change links on any account that is not deleted, including an account with a current ban. A Moderator cannot change another account's links unless the Moderator also has the Admin role.
6. A profile can have zero to ten saved links. At the limit, edits and removals are still possible, but an eleventh link is not allowed.
7. Each link requires a label and an address. The address follows the catalog's standard `[Url]` rule. It accepts HTTP, HTTPS, and FTP prefixes. It does not require a host or full URI syntax. There is no fixed list of services.
8. A label can contain up to 200 characters. An address can contain up to 2000 characters. Both use the catalog link character-count rule.
9. Neither field can be blank or contain NUL. The product keeps valid text as entered. It does not visit addresses to check them.
10. More than one link can use the same address. Each saved link counts toward the limit.
11. A link change replaces the entire list. Readers see links in the order of the last successful replacement. Links do not have individual identifiers visible to callers.
12. A rejected change does not change saved links.
13. A moderation ban hides the profile but does not remove its links. When the account is visible again, its profile shows the current links, including any changes an Admin made during the ban.
14. Account deletion removes saved links under the existing account privacy rules. No caller can change links on a deleted account.
15. Moderator and Admin can see saved links in staff directory results for accounts that are not deleted. This includes accounts with a current ban. Deleted staff results do not include links.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0014-AC-01 | A caller requests a visible profile. | A signed-in User, Moderator, or Admin can view it. Anonymous callers and callers without a recognized role cannot. |
| US-0014-AC-02 | A permitted caller requests a profile for a missing, deleted, or currently banned account. | The profile is unavailable. The response does not disclose which condition applies. |
| US-0014-AC-03 | A permitted caller opens a visible profile. | It shows the existing username, creation date, role names, and saved links. It shows the current avatar when present. No saved links is a valid result. |
| US-0014-AC-04 | A permitted caller reads ordinary or staff directory results. | Ordinary items contain only account ID, username, and the optional avatar reference. Creation-date sorting still works. The staff directory includes links and any avatar reference available in ordinary discovery. |
| US-0014-AC-05 | A caller attempts to add, edit, or remove profile links. | An owner can change their own links. An Admin can also change another account's links, even during a ban. Other callers cannot change those links. No caller can change links on a deleted account. |
| US-0014-AC-06 | An authorized caller tries to add an eleventh link, then edits, removes, or adds links within the limit. | The eleventh link is rejected without data changes. Edits and removals remain available at the limit. The caller can add a link after freeing a slot. |
| US-0014-AC-07 | An authorized caller saves links with valid or invalid labels and addresses. | Valid text at or below each limit is kept as entered. Missing, blank, NUL-containing, overlong, or unsupported-prefix inputs are rejected without changing saved links. FTP and other prefix-based values accepted by `[Url]` are valid. |
| US-0014-AC-08 | An authorized caller replaces the list with multiple links, including a repeated address, then submits them in a different order. | Each read shows the last saved list in the submitted order. Links show their labels and addresses without individual identifiers. |
| US-0014-AC-09 | A moderation ban ends or an account is deleted. | A profile that becomes visible again shows the current links, including any changes an Admin made during the ban. Deletion removes the account's links. |
| US-0014-AC-10 | A Moderator or Admin reads staff results for accounts with links, no links, a current ban, or account deletion. | Results for accounts that are not deleted show their saved links or no links if none are saved. A current ban does not hide links in staff results. Results for deleted accounts omit links. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Use ordinary visibility and the current avatar. | The profile ticket and the user confirmed reuse of [user discovery](0005-user-discovery.md#business-rules) and [file uploads](0011-file-uploads.md#business-rules). |
| Move creation date and role names to the profile. | The user selected removal of both fields from ordinary results. This replaces the field set in [user discovery](0005-user-discovery.md#business-rules), rule 2 and AC-02. Sorting and staff results do not change. |
| Allow ten links and reuse catalog field lengths and URL validation. | The user selected the link cap and explicitly adopted the field limits and standard `[Url]` rule from [game system links](0012-game-system-links.md#business-rules). |
| Allow repeated addresses and use the submitted order. | The user selected catalog-style replacement without individual link identifiers. The user selected submitted order instead of the catalog's unspecified order. |
| Allow Admin link changes, including during a ban. | The user selected owner or Admin access and confirmed that Admins can change links on banned accounts. |
| Include links in the staff directory. | The user selected the existing staff directory for link reads by Moderator and Admin, including links on banned accounts. The ordinary profile rules do not change. |
| Keep the ordinary profile hidden during a ban and remove links on deletion. | Reuse [user moderation](0007-user-moderation.md#business-rules) for ordinary visibility and the [account privacy rules](0006-user-deletion.md#business-rules) for deletion. |

## Open questions

None.
