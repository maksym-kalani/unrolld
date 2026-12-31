# User discovery — PRD 0005

- Feature: `user-discovery`
- Numeric key revision: [SDD 0038](../sdd/0038-numeric-entity-identifiers.md) applies to account and picture identifiers.
- Status: Approved
- Approved file API revision: Draft Git blob `99ec7c0dc9a852994ccce71150dfed75ee3d4744`, approved by the user.
- Approved directory visibility revision: Draft Git blob `ce21babe9e1bab2ceacbcbff59bd65972674a06f`, approved by the user.
- Approved account ID filter revision: Draft Git blob `9bbc3190c25b54ad9b08af32d6697642b354515d`, approved by the user.
- Approved deleted account results: Draft Git blob `27f6a7002e7ab9ce532f45982fac7b62549d2e04`, approved by the user.
- Approved baseline: Draft Git blob `c5dddf819630d6cb6bdfa5c1532552af1aa5f5d2`, approved by the user under REVIEW-01.
- Related PRDs/SDDs: [User discovery SDD](../sdd/0006-user-discovery.md); [User deletion PRD](0006-user-deletion.md#business-rules); [User moderation PRD](0007-user-moderation.md#business-rules); [File uploads PRD](0011-file-uploads.md#business-rules).

## Problem and desired outcome

Users need to find other people to play with without exposing private account details.
Staff need additional account information for administration and moderation.

## Users and scenarios

**US-0005**

As a user, I want to find other users so that I can find people to play with.

- A User searches by username for an account that is not deleted and has no current moderation ban.
- A signed-in caller uses a known account ID to find the matching account in a list they can access.
- A Moderator or Admin searches usernames or email addresses and applies staff filters.
- Staff use the original ID to find a deleted account and see its replacement username.

Here, recognized roles are User, Moderator, and Admin. Staff means Moderator or Admin.

## Scope

- Separate ordinary and staff account discovery.
- Audience-specific account details, search, filters, and result order.
- Paged results, access rules, and input limits.
- An exact account ID filter on both lists, including the staff deleted-only view.
- Deleted-account privacy within staff discovery.

## Non-goals

- Anonymous discovery, public profiles, or a single-account detail view.
- Profile editing, profile picture upload and download, or other profile features. Profile reads and links are in [User profiles PRD](0014-user-profiles.md).
- Account deletion, role changes, or moderation actions.
- A combined view of deleted and non-deleted accounts.
- Frozen results across concurrent changes.

## Business rules

1. User, Moderator, and Admin can use ordinary discovery after authentication.
2. Ordinary results contain only account ID, username, and the current profile picture ID if present. They retain creation-time sorting.
3. Ordinary search matches username substrings only. It does not match email.
4. Ordinary callers cannot use email, role, account-status, service, or deleted-account filters.
5. Ordinary sorting uses username and creation time only. Ordinary page controls are not service filters. [PRD 0020](0020-user-follows.md#business-rules) adds follow filters to ordinary discovery.
6. The ordinary list returns HTTP 403 for protected filters or sorts from any caller who can use that list.
7. The denial takes priority over input validation. It applies to blank, false, repeated, malformed, or otherwise ignored protected inputs. Those inputs cannot change ordinary results or totals.
8. Staff use a separate contract for email, account statuses, service filters, and deleted-account discovery. That contract also includes role names.
9. Staff search matches username or email substrings without case sensitivity.
10. Staff role filters match exact role names. All supplied filters apply together.
11. Ban status refers to a current moderation ban, not failed-password lockout. Expired and lifted bans are not current.
12. Ordinary items and totals exclude deleted accounts and accounts with a current moderation ban. The default staff list includes both banned and non-banned accounts, but excludes deleted accounts. The staff deleted-only view includes only deleted accounts.
13. Deleted staff entries contain only the original ID, stored replacement username, creation time, deletion status, and current moderation ban status. Former usernames and email addresses do not affect search, order, or totals.
14. Default order uses username, ascending. Both audiences can sort username and creation time in either direction.
15. Staff can also sort email in either direction. Unchanged data has stable result order.
16. Pages contain up to 100 accounts. The default page starts at one and contains up to 20 accounts.
17. Search and staff role text each permit up to 256 characters. Neither permits NUL.
18. Blank search and staff role filters do not filter results. Other filter text retains surrounding spaces.
19. Substring, casing, and spacing behavior remains unchanged. Database-specific matching and ordering have one authoritative implementation.
20. Each response uses one ban-evaluation time for filtering and displayed status.
21. Totals and items need not share a snapshot. Concurrent changes can alter totals, membership, and later pages.
22. Both lists match the positive numeric account ID exactly, including in the staff deleted-only view. All other filters and access rules still apply.
23. The filter does not change response fields or pagination. If no visible account matches all filters, the product returns HTTP 200 with an empty page.
24. If the caller omits the account ID, the list does not filter by ID. An empty or whitespace-only ID returns HTTP 400.
25. The staff list returns a picture ID only for accounts with a picture visible in ordinary discovery. A profile picture ID does not change search, order, or access rules.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0005-AC-01 | A caller requests ordinary or staff discovery. | Recognized authenticated roles can use ordinary discovery. Only Moderator and Admin can use staff discovery. Other callers cannot access either contract. |
| US-0005-AC-02 | A caller receives account results. | Ordinary results include only ID, username, and the optional profile picture ID. Staff items omit the picture ID for missing pictures, current bans and deleted accounts. |
| US-0005-AC-03 | A caller searches by part of a username or email. | Ordinary search matches usernames only. Staff search also matches email. Matching ignores case; blank search does not filter. Other spaces remain significant. |
| US-0005-AC-04 | Staff supply a role filter with other filters. | Each result has that exact role and meets all other filters. A blank staff role filter has no effect. |
| US-0005-AC-05 | A caller lists accounts, or staff filter by ban status. | A current moderation ban excludes the account from ordinary items and totals, but not from the default staff list. Staff can select banned or non-banned accounts. Each response uses one evaluation time for ban checks and any displayed status. Expired and lifted bans and failed-password lockout do not count. |
| US-0005-AC-06 | A caller requests deleted-account discovery. | The ordinary list returns HTTP 403 for a deleted-account filter. Staff can select the deleted-only view on the staff list. Both normal views exclude deleted accounts. |
| US-0005-AC-07 | A caller selects result order or leaves it unspecified. | Ordinary sorts use username and creation time only. Staff also support email. Username ascending is the default; unchanged data has stable ordering. |
| US-0005-AC-08 | A caller requests a valid page. | Results include that page and totals. Beyond-range pages are empty. Concurrent changes can alter totals, membership, and subsequent pages. |
| US-0005-AC-09 | A permitted caller supplies invalid text or list controls. | The product rejects overlong text, NUL, invalid sort directions, and unsupported sorts. Pages start at one; sizes range from one through 100. |
| US-0005-AC-10 | A permitted caller supplies protected filters or sorts on the ordinary list, including role filters or sorts. | The product returns HTTP 403 before input validation. Blank, false, repeated, malformed, or otherwise ignored protected inputs also cause denial. They cannot change results or totals. |
| US-0005-AC-11 | Staff discover deleted accounts. | Each item contains only the original ID, stored replacement username, creation time, deletion status, and current moderation ban status. Former usernames and email addresses cannot affect results, order, or totals. |
| US-0005-AC-12 | A permitted caller supplies a positive numeric account ID on either list, including the staff deleted-only view. | The page contains only the exact ID match if it is visible, meets all filters, and falls on the selected page. If no visible account matches all filters, the product returns HTTP 200 with an empty page and a total of zero. |
| US-0005-AC-13 | A permitted caller omits the ID or supplies an empty or whitespace-only ID. | An omitted ID does not change the list. A supplied blank ID returns HTTP 400. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Restrict ordinary fields and search; reserve protected capabilities for staff. | [Review register](https://github.com/maksym-kalani/unrolld/blob/a519e738141c3e5d922e8f981dc59732ce3d173d/docs/specification-review.md#confirmed-answers), DEC-02, DEC-02a, and DEC-43; TECH-05 full answer. |
| Keep separate profiles outside this story. | [USER-05](https://github.com/maksym-kalani/unrolld/blob/a519e738141c3e5d922e8f981dc59732ce3d173d/docs/specification-review.md#user-05--are-separate-public-profiles-included). |
| Keep IDs and show replacement usernames in deleted-only results. | The user confirmed the [deletion rules](0006-user-deletion.md#business-rules) without changing staff access. |
| Permit non-snapshot lists with stable unchanged-data order. | [TECH-07](https://github.com/maksym-kalani/unrolld/blob/a519e738141c3e5d922e8f981dc59732ce3d173d/docs/specification-review.md#tech-07--must-list-totals-and-page-items-share-a-snapshot). |
| Preserve matching semantics and use one ban time per response. | [TECH-08](https://github.com/maksym-kalani/unrolld/blob/a519e738141c3e5d922e8f981dc59732ce3d173d/docs/specification-review.md#tech-08--what-search-sort-and-time-semantics-are-portable-guarantees). |
| Reject invalid inputs without changing valid-input behavior. | [TECH-09](https://github.com/maksym-kalani/unrolld/blob/a519e738141c3e5d922e8f981dc59732ce3d173d/docs/specification-review.md#tech-09--what-uniform-input-validation-contract-is-required). |
| Use an exact ID filter on both lists, not a detail endpoint. | The user confirmed both lists, including the staff deleted-only view. The ID combines with other filters. A supplied blank ID returns HTTP 400. |
| Deny protected inputs on the ordinary list for every recognized role. | The user confirmed HTTP 403 for all callers who can use the ordinary list. |
| Limit deleted staff entries to retained account data and current statuses. | The user confirmed the original ID, stored replacement username, creation time, deletion status, and current moderation ban status. |
| Show currently banned accounts only in staff discovery. | The user confirmed that a current moderation ban hides the account from ordinary discovery but not from staff discovery. |
| Show role names on the ordinary list without role controls. | The user confirmed role display only. Role filtering and sorting remain protected. |
| Use ordinary picture visibility in both lists. | [WEB-32](0035-mobile-web-frontend.md) requires staff avatars without additional file access. |

## Open questions

No discovery policy question remains open. REVIEW-01 applies to the baseline only.
Current-code differences and verification limits belong to the linked SDD.
