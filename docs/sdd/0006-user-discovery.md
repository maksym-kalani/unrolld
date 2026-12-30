# User discovery — SDD 0006

- Feature: `user-discovery`
- Status: Draft — file API revision.
- Approved directory separation revision: Draft Git blob `c7e394a1fecb0c350c00be87efef4162529378a3`, approved by the user.
- Approved account ID filter revision: Draft Git blob `f60f88f67beeb138e50320869448a0fd87b3664a`, approved by the user.
- Approved visible account ID revision: Draft Git blob `d3d415637dd061f2cb97169384c9eadef0bfe9cb`, approved by the user.
- Approved internal account ID revision: Draft Git blob `04b0be7f80f838c53bf2ca644d890025a513f950`, approved by the user.
- Approved baseline: Draft Git blob `cedf5a08fd382390dd8c0e29d8b582ecb4927e6f`, approved by the user under REVIEW-01.
- PRD: [User discovery PRD](../prd/0005-user-discovery.md)
- PRD source revision: Git blob `2c1b350b42f2c7d82aef886578a6621fa427e355`; approved file API draft blob `99ec7c0dc9a852994ccce71150dfed75ee3d4744`.
- Codebase inspected at: `57c065d` for the baseline; `86f946dce58c48c3dc178699db2cd85854334f17` and the unreleased upload changes for this revision.
- Related SDDs: [Project standards](0001-project-standards.md), [Shared list queries](0009-shared-list-queries.md), [API infrastructure](0010-api-infrastructure.md), [User deletion](0007-user-deletion.md), [User moderation](0008-user-moderation.md), and [File uploads](0018-file-uploads.md#discovery-responses).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

This design separates ordinary and staff discovery. The approved PRD governs directory behavior.
The [historical review register](https://github.com/maksym-kalani/unrolld/blob/a519e738141c3e5d922e8f981dc59732ce3d173d/docs/specification-review.md#confirmed-answers) records the baseline decisions.
Earlier plans for a shared staff directory do not govern this design.
Use ordinary directory visibility for picture IDs in both lists. Uploads, downloads, and account deletion for files are in [SDD 0018](0018-file-uploads.md).
It does not change directory filters, ordering, roles, or visibility.

### Baseline code evidence

[UsersController](../../src/Unrolld.Api/Controllers/UsersController.cs) serves one list at `GET /api/users` under `RequireUser`.
[UsersService](../../src/Unrolld.Business/Services/UsersService.cs) accepts one request and returns one response type for all recognized roles.
The query permits username or email search, role and status filters, and email sorting.
[UserMapper](../../src/Unrolld.Business/Mappers/UserMapper.cs) returns all seven staff fields for every result.
The default query excludes deleted accounts but does not exclude accounts with a current moderation ban.
The [account ID filter commit](https://github.com/maksym-kalani/unrolld/commit/d4b1f4c89fa5f86a5ecc20e7fedf0908be1c6d03) added `Id` to the shared request and applies exact equality before paging.
That commit did not separate the contracts. Rejected PR #24 did not deliver this feature.
The current list uses PostgreSQL `ILIKE` with escaped substring patterns and shares one UTC time across ban filtering and display.
The current deletion flow stores a replacement username and email. This design does not change those writes.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use separate HTTP actions, typed requests, responses, mappers, and service methods. | The ordinary contract cannot expose staff fields. The existing `IUsersService` can retain both methods without combining their inputs. | PRD 0005, AC-01 and AC-02; user-confirmed service boundary. |
| Retain `GET /api/users`. Add `GET /api/users/staff`. | Existing ordinary clients keep the route. Staff clients move to an explicitly authorized action. | User-confirmed route. |
| Use an action-scoped MVC resource filter for protected input. | It checks the raw query before model binding and validation can discard inputs. | PRD 0005, AC-10; user-confirmed resource filter. |
| Exclude currently banned accounts only from ordinary discovery. | Staff can still find and filter banned accounts. Ordinary items do not show ban status. | PRD 0005, AC-05. |
| Show role names on ordinary items without role filtering or sorting. | Role display does not grant role query controls. Other staff fields remain absent. | PRD 0005, AC-02, AC-07, and AC-10; user-confirmed amendment. |
| Show visible picture IDs in both lists. | Use the account row and the current ban status without a file query. | PRD 0005, AC-02 and [WEB-32](../prd/0035-mobile-web-frontend.md). |
| Keep exact ID filtering on both lists. | A caller can combine the ID with authorized filters. No detail endpoint is necessary. | PRD 0005, AC-12 and AC-13. |
| Omit email and roles from deleted staff items. | Staff can identify the account without seeing former profile details. | PRD 0005, AC-11. |
| Give all deleted rows equal email sort keys. | Email cannot change deleted result order. The ID tie-breaker applies in both directions. | User-confirmed deleted email order. |
| Reuse PostgreSQL matching, shared paging, and one ban-evaluation time per response. | Stable ordering does not require a shared database snapshot. | PRD 0005, AC-03, AC-05, AC-07, and AC-08. |

## Components and data

### Query separation

The ordinary request accepts `Id`, `Search`, and the shared `PagedRequest` controls. [SDD 0030](0030-user-follows.md#storage-and-reads) defines its two follow filters.
The profile endpoint uses the approved [User profiles SDD](0021-user-profiles.md).
The ordinary response and mapper use only `Id`, `UserName`, and `ProfilePictureId`. Keep `CreatedAt` in the sort map but do not project or return it.
Project `ProfilePictureId` from the account row. Do not read file metadata for these results.
In ordinary results, serialize `profilePictureId` as a JSON integer or explicit `null`.
In staff results, omit it for missing pictures, current bans and deleted accounts. Otherwise, return the same ID.
Do not add the field to search, filters, or ordering.
Apply `DeletedAt == null` and the absence of a current moderation ban to the query for both items and totals.
Those fixed visibility checks are not client filters. No private field can drive ordinary search or ordering.

The staff request accepts `Id`, `Search`, `Role`, `IsBanned`, `IsDeleted`, and the shared page and sort controls.
Staff filters combine with AND. The design does not add unspecified service filters.
A non-deleted staff item contains `Id`, `UserName`, `CreatedAt`, `Email`, `Roles`, `IsBanned`, and `IsDeleted`.
The default staff view includes both banned and non-banned accounts. It selects only non-deleted accounts.
`IsDeleted=false` also selects only non-deleted accounts. `IsDeleted=true` selects only deleted accounts.
No query combines both deletion states.

### Account ID filter

Keep the nullable `long Id` on the ordinary request and add it to the staff request.
Keep an omitted ID as `null`. Use a positive-ID range and standard numeric binding.
Use `UserIdQueryFilter` to reject supplied blank ID text before binding converts it to `null`.
Keep the ordinary protected-input filter first. The blank-ID rule also applies to the staff list.
Do not trim, change case, or parse a valid ID.
Apply an EF Core equality predicate on `User.Id` before counting and selecting a page.
Do not use a separate account lookup. The account must meet the same visibility rules and other filters as any list result.

### Deleted entries and attribution

[SDD 0007](0007-user-deletion.md#deletion-inventory-and-invariants) retains `User.Id` and assigns a unique replacement username.
Use the original ID and the stored replacement username. Do not generate a new name on read.
A deleted staff item contains exactly `Id`, `UserName`, `CreatedAt`, `IsBanned`, and `IsDeleted`.
Omit `Email` and `Roles` from JSON for these items. Do not serialize placeholders or add an email snapshot.
The deleted-only view searches only the replacement username. It never matches stored email values or former roles.
A nonblank role filter cannot match a deleted account. Its ban filter still uses current moderation records.
Former usernames and email addresses cannot affect matches, order, or totals.

### Matching and ban status

Reuse [the literal substring pattern helper](../../src/Unrolld.Business/Helpers/PostgresLikePattern.cs) and PostgreSQL `ILIKE`.
Search uses username only on the ordinary list. Staff search uses username or email for non-deleted accounts.
Search and staff role text permit 256 characters and reject NUL.
Blank search and role text add no filter. Nonblank text retains surrounding spaces.
Role matching uses exact equality without normalization or a new allowlist of role names.
PostgreSQL defines casing, collation, and null ordering. Do not substitute provider-independent rules.

Capture one UTC `evaluationTime` per response before any directory reads.
Reuse [the active-ban query](../../src/Unrolld.Business/Extensions/UserBanQueryExtensions.cs) for ordinary visibility, staff ban filters, and staff item status.
A ban is current when `UnbannedAt` is null and `BannedUntil` is null or later than `evaluationTime`.
A ban at its end time is no longer current. Failed-password lockout does not count as a moderation ban.
Pass the evaluated status to the staff mapper. Do not read the clock again in the mapper.

### Ordering and pagination

| Contract | Sort allowlist | Default | Tie-breaker |
|---|---|---|---|
| Ordinary | `UserName`, `CreatedAt`. | `UserName` ascending. | `Id` ascending. |
| Staff | `UserName`, `Email`, `CreatedAt`. | `UserName` ascending. | `Id` ascending. |

Sort names ignore case. Both directions are available for each allowed field.
If `SortBy` is missing or blank, use the default field and direction.
In a deleted-only email sort, treat all primary keys as equal. Only `Id` ascending determines the order, for either direction.
For username sorting in that view, use the replacement username.

Reuse the [shared paging helper](../../src/Unrolld.Business/Extensions/PagedQueryExtensions.cs) and `PagedResponse<T>` metadata.
Pages start at 1. The default size is 20. Valid sizes are 1 through 100.
A page beyond the last item is empty but retains the applicable total. Reject offsets that exceed `int.MaxValue`.
Count and item reads do not share a snapshot. Concurrent writes can change totals, membership, status, and later pages.
Unchanged data has stable order. One ban-evaluation time fixes the expiry boundary, not the database state.

## Contracts and access control

### Directory contract

| Route | Policy | Result |
|---|---|---|
| `GET /api/users` | `RequireUser`: User, Moderator, or Admin. | Ordinary typed page. |
| `GET /api/users/staff` | `RequireModerator`: Moderator or Admin. | Staff typed page. |

The route selects the contract. No request flag can switch from the ordinary contract to the staff contract.
Keep separate typed methods on [IUsersService](../../src/Unrolld.Business/Interfaces/IUsersService.cs).
Each method checks its named policy through `IAuthContext` before it validates the request or reads directory data.
No route grants anonymous access or adds a single-account detail API.

### ID query parameter

Both list actions accept a numeric filter, such as `id=42`. This parameter does not change their response types or paging controls.

| Condition | HTTP result |
|---|---|
| A visible account matches the ID and all other filters. | 200 with the requested page. For unchanged data, the total is one even if the selected page is empty. |
| No visible account matches all filters. | 200 with no items and a total of zero. |
| The caller omits `id`. | The list does not filter by ID. |
| The caller supplies an empty ID, a whitespace-only ID, or an ID with NUL. | 400 with shared Problem Details. |

### Protected-input gate

Use a resource filter on the ordinary list action. Run it after access checks and before model binding.
For all callers who can use the ordinary list, inspect the raw query keys and all supplied `SortBy` values.
Recognize protected names without case sensitivity, including `Email`, `Role`, `Roles`, `IsBanned`, and `IsDeleted`.
Check protected names in query forms that binding can ignore, such as prefixed or indexed keys.
A protected filter key causes denial regardless of its value. This includes missing, blank, false, repeated, and malformed values.
A protected sort value causes denial even if another supplied value would take precedence during binding.
Return 403 with shared Problem Details before any input validation or directory count or item query.
The ordinary service request has no staff filter properties. The service denies protected sort fields before public input validation.

### Validation, errors, and logs

Validate permitted inputs before directory reads. This includes paging, an invalid sort field or direction, NUL text, and text length limits.
A protected ordinary input takes priority over binding and validation failures for other inputs.

| Condition | HTTP result |
|---|---|
| Authorized, valid query. | 200 with the typed page. |
| Invalid permitted input, unsupported sort, or offset overflow. | 400. |
| Missing or invalid authentication. | 401. |
| No recognized role, denial of staff access, or protected ordinary input. | 403. |
| Unexpected failure. | 500 without internal details. |

Use the shared Problem Details response with `traceId`.
[SDD 0010](0010-api-infrastructure.md#request-logging) owns request logging. The current formatter does not mask email search text in raw query strings.
Do not change the logging contract in this work. Apply the [file response cache rule](0018-file-uploads.md#transfer-and-errors) to ordinary discovery.

## Migration and rollout

The [file uploads migration](0018-file-uploads.md#migration-and-rollout) adds the nullable account picture reference. Discovery adds no separate migration.
Do not change account IDs or the directory visibility rules.
Ordinary clients must stop reading private fields and sending protected controls. Staff clients that need them must use the staff route.
Update the in-repository HTTP consumers and check external callers before rollout. Do not retain the broad ordinary contract as a fallback.
The repository contains tests for the current list. It has no application client for that route.

## Requirements coverage and verification

Use the [integration test policy](0014-integration-test-policy.md#account-discovery). Exercise HTTP routing and binding against PostgreSQL.
Use direct service tests for authorization and typed input validation. The current tests are evidence of the shared contract, not the target split.
[DirectoryTests](../../tests/Unrolld.IntegrationTests/Users/DirectoryTests.cs) already covers exact ID, paging, staff-style filters, ban timing, and an interleaved deletion on the existing route.
Update those cases to use the correct route and assert the new visibility rules.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0005-AC-01 | [Directory contract](#directory-contract). | Test both routes for every recognized role, an unrecognized role, and missing or invalid authentication. Test direct service denial. |
| US-0005-AC-02 | [Query separation](#query-separation). | Assert exact JSON fields and role names. Check the current picture ID and explicit null on the ordinary route. Check that staff results return only visible picture IDs. |
| US-0005-AC-03–04 | [Matching and ban status](#matching-and-ban-status). | Verify email-only terms cannot change ordinary items or totals. Cover literal wildcards, Unicode, blanks, spaces, and exact role and filter combinations. |
| US-0005-AC-05 | [Matching and ban status](#matching-and-ban-status). | Check ordinary items and totals for current, expired, lifted, and permanent bans, exact expiry, and failed-password lockout. Check staff default, both ban filters, and one evaluation time across reads. |
| US-0005-AC-06 | [Query separation](#query-separation). | Check that ordinary and default staff lists exclude deleted accounts. Check the deleted-only view and explicit `IsDeleted=false`. |
| US-0005-AC-07–08 | [Ordering and pagination](#ordering-and-pagination). | Test all allowed sorts and directions, default order, null staff email, ID ties, and empty later pages. Interleave count and item reads. Do not require snapshot results. |
| US-0005-AC-09 | [Validation, errors, and logs](#validation-errors-and-logs). | Check length limits, NUL, enum values, sort fields, page limits, and overflow. Verify 400 Problem Details and no directory reads. |
| US-0005-AC-10 | [Protected-input gate](#protected-input-gate). | Test all recognized roles. Check varied casing, blank, false, malformed, prefixed, indexed, and repeated protected inputs. Combine them with invalid ordinary inputs. Verify 403 Problem Details and no directory reads. |
| US-0005-AC-11 | [Deleted entries and attribution](#deleted-entries-and-attribution). | Assert exact deleted item fields and the stored ID and replacement username. Check former identity terms and both email sort directions with multiple deleted rows. |
| US-0005-AC-12–13 | [ID query parameter](#id-query-parameter). | Test both routes with an exact, missing, unknown, partial, or invalid ID. Check a banned target on the ordinary route and a deleted target in both staff views. Combine ID with other filters and a later page. |

## Open questions and risks

- No design question remains open.
- The ordinary route has a breaking response and visibility change. External consumers need to adopt the new contract.
- Standard nullable numeric binding converts blank text to `null`. The shared directory ID filter rejects that input before binding.
- Deleted-only discovery uses the username that the deletion flow stored. This read path does not repair incomplete deletion data.
- The current paging helper reads the count before it rejects an unsupported sort or an overflow. Validate those inputs before directory reads in the target design.

## Implementation sequence

1. Add ordinary and staff request types, response types, mappers, and typed service methods.
2. Add the staff action and its policy. Add the raw-query resource filter to the ordinary action.
3. Apply exact ID, audience visibility, matching, and permitted filters before counting and paging.
4. Share the evaluation time across ban checks. Apply separate sort maps and omit email and roles from deleted items.
5. Project the current picture ID in ordinary discovery after the file schema is available.
6. Update in-repository consumers and run authorization, HTTP, and PostgreSQL checks.
7. Confirm external client migration before release.
