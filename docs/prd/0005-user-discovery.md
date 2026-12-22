# User discovery — PRD 0005

- Feature: `user-discovery`
- Status: Approved
- Approved account ID filter revision: Draft Git blob `9bbc3190c25b54ad9b08af32d6697642b354515d`, approved by the user.
- Approved deleted account results: Draft Git blob `27f6a7002e7ab9ce532f45982fac7b62549d2e04`, approved by the user.
- Approved baseline: Draft Git blob `c5dddf819630d6cb6bdfa5c1532552af1aa5f5d2`, approved by the user under REVIEW-01.
- Related PRDs/SDDs: [User discovery SDD](../sdd/0006-user-discovery.md); [User deletion PRD](0006-user-deletion.md#business-rules); [User moderation PRD](0007-user-moderation.md#business-rules).

## Problem and desired outcome

Users need to find other people to play with without exposing private account details.
Staff need additional account information for administration and moderation.

## Users and scenarios

**US-0005**

As a user, I want to find other users so that I can find people to play with.

- A User searches for another account by username.
- A signed-in caller uses a known account ID to find the matching account in the list.
- A Moderator or Admin searches usernames or email addresses and applies staff filters.
- Staff identify deleted accounts by the original ID and the replacement username.

Here, recognized roles are User, Moderator, and Admin. Staff means Moderator or Admin.

## Scope

- Separate ordinary and staff account discovery.
- Audience-specific account details, search, filters, and result order.
- Paged results, access rules, and input limits.
- An exact account ID filter on the existing user list.
- Deleted-account privacy within staff discovery.

## Non-goals

- Anonymous discovery, public profiles, or a single-account detail view.
- Profile editing, avatars, links, or other profile features.
- Account deletion, role changes, or moderation actions.
- A combined view of deleted and non-deleted accounts.
- Frozen results across concurrent changes.

## Business rules

1. User, Moderator, and Admin can use ordinary discovery after authentication.
2. Ordinary results contain only account identifier, username, and creation time.
3. Ordinary search matches username substrings only. It does not match email.
4. Ordinary callers cannot use email, role, account-status, service, or deleted-account filters.
5. Ordinary sorting uses visible fields only. Ordinary page controls are not service filters.
6. Protected filter or sort attempts by ordinary Users receive HTTP 403, even when their values would otherwise be ignored.
7. Protected inputs cannot silently change ordinary results or totals.
8. Staff use a separate contract for email, roles, account statuses, service filters, and deleted-account discovery.
9. Staff search matches username or email substrings without case sensitivity.
10. Staff role filters match exact role names. All supplied filters apply together.
11. Ban status refers to a current moderation ban, not failed-password lockout. Expired and lifted bans are not current.
12. Ordinary discovery always excludes deleted accounts. Staff discovery excludes them unless the deleted-only view is selected.
13. Deleted entries show the original account ID and the unique replacement username. They do not show the former username, email address, or other former profile details.
14. Default order uses username, ascending. Both audiences can sort username and creation time in either direction.
15. Staff can also sort email in either direction. Unchanged data has stable result order.
16. Pages contain up to 100 accounts. The default page starts at one and contains up to 20 accounts.
17. Search and staff role text each permit up to 256 characters. Neither permits NUL.
18. Blank search and staff role filters do not filter results. Other filter text retains surrounding spaces.
19. Substring, casing, and spacing behavior remains unchanged. Database-specific matching and ordering have one authoritative implementation.
20. Each response uses one ban-evaluation time for filtering and displayed status.
21. Totals and items need not share a snapshot. Concurrent changes can alter totals, membership, and later pages.
22. The account ID filter matches the full ID exactly. All other filters and access rules still apply.
23. The filter does not change response fields or pagination. If no visible account matches all filters, the product returns HTTP 200 with an empty page.
24. If the caller omits the account ID, the list does not filter by ID. An empty or whitespace-only ID returns HTTP 400.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0005-AC-01 | A caller requests ordinary or staff discovery. | Recognized authenticated roles can use ordinary discovery. Only Moderator and Admin can use staff discovery. Other callers cannot access either contract. |
| US-0005-AC-02 | A caller receives account results. | Ordinary results contain only identifier, username, and creation time. Non-deleted staff results also include email, roles, ban status, and deletion status. |
| US-0005-AC-03 | A caller searches by part of a username or email. | Ordinary search matches usernames only. Staff search also matches email. Matching ignores case; blank search does not filter. Other spaces remain significant. |
| US-0005-AC-04 | Staff supply a role filter with other filters. | Each result has that exact role and meets all other filters. A blank staff role filter has no effect. |
| US-0005-AC-05 | Staff select banned or non-banned accounts. | Results use current moderation bans. Expired and lifted bans do not count. Filtering and displayed status use one evaluation time. |
| US-0005-AC-06 | A caller requests deleted-account discovery. | Ordinary Users receive HTTP 403. Staff can select deleted accounts only. Both normal contracts exclude deleted accounts. |
| US-0005-AC-07 | A caller selects result order or leaves it unspecified. | Ordinary sorts use visible fields only. Staff also support email. Username ascending is the default; unchanged data has stable ordering. |
| US-0005-AC-08 | A caller requests a valid page. | Results include that page and totals. Beyond-range pages are empty. Concurrent changes can alter totals, membership, and subsequent pages. |
| US-0005-AC-09 | A permitted caller supplies invalid text or list controls. | The product rejects overlong text, NUL, invalid sort directions, and unsupported sorts. Pages start at one; sizes range from one through 100. |
| US-0005-AC-10 | An ordinary User supplies protected filters or sorts. | The product returns HTTP 403, including blank, false, malformed, or otherwise ignored protected inputs. They cannot change results or totals. |
| US-0005-AC-11 | Staff discover deleted accounts. | Staff see the original ID and the same replacement username assigned at deletion. Results do not show former profile details. |
| US-0005-AC-12 | A permitted caller supplies a nonblank account ID, with or without other filters. | The normal paged response includes only the exact ID match if it is visible, meets all filters, and falls on the selected page. If no visible account matches all filters, the product returns HTTP 200 with an empty page and a total of zero. |
| US-0005-AC-13 | A permitted caller omits the ID or supplies an empty or whitespace-only ID. | An omitted ID does not change the list. A supplied blank ID returns HTTP 400. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Restrict ordinary fields and search; reserve protected capabilities for staff. | [Review register](../specification-review.md#confirmed-answers), DEC-02, DEC-02a, and DEC-43; TECH-05 full answer. |
| Keep separate profiles outside this story. | [USER-05](../specification-review.md#user-05--are-separate-public-profiles-included). |
| Keep IDs and show replacement usernames in deleted-only results. | The user confirmed the [deletion rules](0006-user-deletion.md#business-rules) without changing staff access. |
| Permit non-snapshot lists with stable unchanged-data order. | [TECH-07](../specification-review.md#tech-07--must-list-totals-and-page-items-share-a-snapshot). |
| Preserve matching semantics and use one ban time per response. | [TECH-08](../specification-review.md#tech-08--what-search-sort-and-time-semantics-are-portable-guarantees). |
| Reject invalid inputs without changing valid-input behavior. | [TECH-09](../specification-review.md#tech-09--what-uniform-input-validation-contract-is-required). |
| Add an exact ID filter to the existing list, not a detail endpoint. | The user confirmed that the ID combines with other filters and that a supplied blank ID returns HTTP 400. |

## Open questions

No discovery policy question remains in the register.
REVIEW-01 applies to the baseline only.
Current-code differences and verification limits belong to the linked SDD.
