# Game system tags — PRD 0013

- Feature: `game-system-tags`
- Status: Approved
- Approved requirements: Draft Git blob `b57b0a9ba78843183b2818d113aea115120aba75`, approved by the user.
- Related PRDs/SDDs: [Tags SDD](../sdd/0020-game-system-tags.md) (planned); [catalog management](0003-game-system-management.md#business-rules); [catalog discovery](0004-game-system-discovery.md#business-rules); [soft delete and restore](0009-soft-delete-and-restore.md#business-rules).

## Problem and desired outcome

Users need to identify the main characteristics of a game system. Tags show those characteristics and help users find game systems that share them.

## Users and scenarios

Story ID: `US-0013`.

As a user, I want tags on game systems so that I can understand their characteristics.

- An Admin or Moderator adds or removes a tag on an active game system.
- A signed-in user reads the saved tags in the catalog.
- A signed-in user filters the catalog by one or more tag values.

## Scope

- Let each game system have zero or more tags.
- Add and remove one tag at a time through operations separate from regular catalog edits.
- Save tags with the game system and return them in catalog data.
- Filter catalog results by exact tag values.

## Non-goals

- A shared tag catalog or a list of permitted tag values.
- An operation to rename or replace a tag in place.
- Changes to catalog access, name search, or result ordering.

## Business rules

1. Only a signed-in Admin or Moderator can add or remove tags on an active game system. Existing catalog read permissions apply to tags and tag filters.
2. A tag must contain at least one non-whitespace character. It cannot contain a null character or have more than 64 characters.
3. The product keeps the supplied case and spaces. It uses exact, case-sensitive comparison for duplicate checks, removal, and filtering.
4. One game system cannot have the same tag more than once. Different systems can have the same tag.
5. Staff remove a tag by its value. If an active system does not have that value, the removal succeeds without changes.
6. Staff cannot change a tag value in place. A regular catalog edit does not change assigned tags.
7. Adding or removing a tag preserves other tags and all other game system data. Soft deletion and restoration preserve assigned tags.
8. Catalog lists and details return the saved tags. An entry with no tags returns an empty tag list.
9. A system must have all selected tags to match a tag filter. A system must also match any supplied name search.
10. Without a tag filter, existing search behavior applies. List totals count matching entries before page selection.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0013-AC-01 | An Admin or Moderator adds multiple valid tags to an active system. | Later list and detail reads return all saved values with their original case and spaces. Other game system data stays unchanged. |
| US-0013-AC-02 | Staff add an exact duplicate, a blank or missing value, a value with a null character, or a value longer than 64 characters. | The product rejects the addition without changes. A valid 64-character value or a value that differs only in case is accepted. |
| US-0013-AC-03 | Staff remove a tag by its exact value, then repeat the removal. | Only the selected tag is removed. The second request succeeds without changes. The other tags and game system data stay unchanged. |
| US-0013-AC-04 | Staff use the regular edit operation on a system with tags. | The regular edit leaves all assigned tags unchanged. No separate operation can rename a tag. |
| US-0013-AC-05 | A user without tag write permission tries to add or remove a tag. | The request fails. The game system and its tags stay unchanged. |
| US-0013-AC-06 | A permitted user filters by one or more tags, with or without a name search. | Results and totals include only active systems with every selected tag and any required name match. Partial tag values and values with different case do not match. |
| US-0013-AC-07 | A permitted user reads a system with no assigned tags or searches without a tag filter. | The system has an empty tag list. The absence of a tag filter does not restrict search results. |
| US-0013-AC-08 | Staff soft-delete a tagged system and later restore it. | Normal access and tag changes cannot use the deleted system. Restoration returns the same tags to normal discovery. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Use existing catalog roles and separate tag operations. | The user selected existing catalog rules. See [catalog management](0003-game-system-management.md#business-rules) and [catalog discovery](0004-game-system-discovery.md#business-rules). |
| Use exact, nonblank tag values up to 64 characters, without a tag catalog. | The user selected exact matching and the 64-character limit, with null characters excluded. |
| Do not offer an update or rename operation. Removing an absent value succeeds without changes. | The user explicitly excluded tag updates and selected removal without changes for an absent value. |
| Match all supplied tag values and combine the filter with name search. | The user selected all-tag matching. Existing catalog list permissions and page rules still apply. |
| Preserve details during deletion and restoration. | [Soft delete and restore](0009-soft-delete-and-restore.md#business-rules) preserves existing catalog data. |

## Open questions

None for the product behavior. The design, implementation, and verification are separate work.
