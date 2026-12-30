# User profiles — SDD 0021

- Feature: `user-profiles`
- Status: Approved
- Approval source: The user approved Draft Git blob `3f3b94daf0a25767692ec894db59448ba6b5ea7b`. The user later directed catalog-style replacement without public link IDs, submitted order, and standard `[Url]` validation, and authorized implementation.
- PRD: [User profiles](../prd/0014-user-profiles.md).
- PRD source revision: Git blob `84b332d803c52464ebfdb7660a8da321c2e2e1fb`.
- Codebase inspected at: `ec1ac02d90f082afabe9d25ea9c7a1ddce63dac2`.
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [account access](0002-account-access.md#account-concurrency-and-atomic-writes); [user discovery](0006-user-discovery.md); [user deletion](0007-user-deletion.md); [API infrastructure](0010-api-infrastructure.md); [file uploads](0018-file-uploads.md); [game system links](0019-game-system-links.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

Profiles show the current account details and saved links to signed-in callers. The ordinary profile applies the same visibility rules to every caller.
The ordinary directory no longer returns creation time or role names. It still sorts by creation time.
The staff directory adds links for accounts that are not deleted, including accounts with a current ban.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Read profiles by account ID on `UsersController`. | The detail route shares the account path with administrative deletion, but not its policy. No separate staff profile is necessary. | User selected `GET /api/users/{id}`; `VisibleDirectoryUsers` and SDD 0006. |
| Replace all links on `PUT /api/users/{id}/links`. | Owners and Admins use one action. The route selects the account. The client sends every link it wants to keep. | User selected catalog replacement, the account-ID route, and owner or Admin access. |
| Read links through the existing staff directory. | The staff list already includes banned accounts. A separate staff profile or link read route is not necessary. | User selected the existing staff list and link read access for Moderator and Admin. |
| Replace link rows and store the submitted position of each new row. | The catalog sends no link IDs and recreates the rows on replacement. Profile links also use internal positions so reads follow the submitted order. | User selected no public link IDs and submitted order; SDD 0019. |
| Use standard `[Url]` and the shared validator. | The profile uses the same URL field validation as game-system links. It does not add URI parsing or a custom validator. | User directed reuse of `GameLinkRequest` validation; SDD 0019. |
| Coordinate writes with the account concurrency stamp. | The profile update must not recreate links after deletion or merge competing replacements. The catalog checks its separate deletion token. | User confirmed an account transaction and up to three attempts; SDD 0002 and SDD 0018. |
| Change the ordinary directory in the same release. | There are no consumers that require a transition response. | User selected one cutover. |

## Components and data

### Persistence and reads

Add `UserProfileLink` as a required dependent of `User`. Reuse the catalog link entity and EF configuration pattern. Store a database-generated `long Id`, the numeric `UserId`, `Label`, `Url`, and an internal `long Position`. Require both text fields in the database and set their maximum lengths to 200 and 2000. Index `(UserId, Position)` and make it unique. Physical row deletion may cascade; account deletion retains `User` and must remove the link rows explicitly.

Keep profile and link operations in `UsersService` and `IUsersService`. Do not add a repository or another service. For replacement, take the target account ID only from the route. Take the actor ID only from the authenticated context.

For profile reads, apply `RequireUser` and validate the numeric ID with `RequestValidationHelper.ValidateId`. Capture one UTC ban-evaluation time. Start with `VisibleDirectoryUsers` and match the exact ID. Use a no-tracking projection for the profile fields, role names, and links ordered by `Position`. Do not load avatar file metadata or download the file. Do not expose the row ID, position, or owner ID.

Remove `CreatedAt` and `Roles` from the ordinary response and projection. Keep `CreatedAt` in the query sort map. Do not change ordinary filters, protected inputs, result membership, or paging.

Reuse the existing staff page query. Include the link collection only for the non-deleted view. Load links for the returned page without a separate query per account. In `UserMapper.ToStaffResponse`, map links in `Position` order with the same link mapping as the profile. Keep staff eligibility, filters, sorting, counts, and all other fields unchanged. Set `links` to an empty array when an account has no links. Omit the property for deleted accounts with the same null-omission convention as `Email` and `Roles`.

### Validation

Use an optional `links` collection in the replacement DTO, with at most ten items. Each item has only a required `label` and a required `url`. Reject null items and invalid field values. Repeated labels and addresses are valid.

Use `[Required]`, `[MaxLength]`, and `[NoNullByte]` on both fields, and standard `[Url]` on `url`. Measure length in UTF-16 code units, as for catalog links. `[Url]` accepts HTTP, HTTPS, and FTP prefixes without checking the host or full URI syntax. Do not add stricter checks. Do not trim, normalize, or make requests to submitted addresses.

Validate the route ID with `RequestValidationHelper.ValidateId` and match the exact numeric ID. Call `RequestValidationHelper.Validate` at the service boundary. Validate the parent and all children before database access or mutation. Do not include submitted link text or URLs in errors or logs.

### Replacement and deletion

1. Check `RequireUser` and get the actor ID from `IAuthContext`. If the actor ID differs from the target ID, require `RequireAdmin`. Deny a caller without that permission before looking up the target.
2. Start an EF Core transaction for each replacement attempt. Load fresh actor state. Check the actor's current roles, deletion state, ban status, and security stamp. Do not reuse account state tracked during authentication. Require current Admin access if the actor and target differ.
3. Load the target account with tracking. Reject a missing or deleted target. For an Admin editing another account, do not apply ordinary discovery visibility to the target. The target's current ban does not prevent the write.
4. Advance the target's Identity `ConcurrencyStamp`. Save it in the transaction before reading the link rows. Do not change either account's security stamp. This uses the account-write pattern from profile picture changes.
5. Load the target's link rows with tracking and remove them. Create new rows without assigned IDs. PostgreSQL assigns their IDs during saving. Set each new row's position from its index in the submitted list.
6. Save the link changes and commit. Return the ordered saved list only after commit. Omitted links, a null collection, and an empty collection all remove the saved rows.

On a target account concurrency failure, roll back the attempt. Reload actor and target state and repeat the authorization and target checks before retrying. Use at most three total attempts. Do not retry a permanent denial or an uncertain commit result. Exhaustion returns the existing safe `409` response. Concurrent writes replace rather than merge lists. A later valid write can overwrite an earlier one.

Remove profile link rows in the existing account-deletion transaction after the account write acquires the lock. Load the rows only after that write, so deletion also removes links committed before deletion acquired the lock. Do not remove links during a ban. Do not change the visibility or deletion rules for other account data.

## Contracts and access control

| Method and route | Request and result |
|---|---|
| `GET /api/users/{id}` | `RequireUser`. Return `200` with `id`, `userName`, `createdAt`, `roles`, `profilePictureId`, and `links`. Apply the shared [`no-store` policy](0023-http-response-caching.md#current-unrolld-route-policies). Return the same `404` for a missing, deleted, or currently banned account. |
| `PUT /api/users/{id}/links` | `RequireUser` for the owner; `RequireAdmin` for a different account. Accept an object with `links`. Return `200` with the ordered saved links and `Cache-Control: no-store`. Return `404` for a permitted write to a missing or deleted account. A target ban does not prevent an Admin write. |
| `GET /api/users` | Keep the existing action, authorization, and query behavior. Each item contains only `id`, `userName`, and `profilePictureId`. |
| `GET /api/users/staff` | Keep `RequireModerator`, which permits Moderator and Admin. Add `links` for accounts that are not deleted, including currently banned accounts. Omit it for deleted accounts. Include `profilePictureId` only when the directory permits access and the account has a picture. |
| `DELETE /api/users/{id}` | Keep the administrative deletion contract. Add removal of profile link rows to that operation. |

Each response link has only `label` and `url`. The profile returns `links: []` when empty and `profilePictureId: null` without an avatar. There is no separate link read route, per-link action, or staff profile route.

Use the existing Problem Details pipeline. Invalid route IDs or invalid replacement input return `400` for permitted callers. This includes excessive link count and invalid link fields. Authentication and permission failures use the existing `401` and `403` responses. An invalid or denied request changes no saved links.

## Migration and rollout

Add an EF Core migration, its designer, and the updated model snapshot for the link table, foreign key, and index. Use the existing startup migration process. Do not change earlier migrations. Existing accounts start with zero links. No backfill or changes to existing account, avatar, role, or ban data are necessary.

Ship the profile actions and both directory response changes in one release. Do not add temporary fields or a compatibility route. The reverse migration drops stored links. Do not run it to roll back only the application.

## Requirements coverage and verification

Use [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Reuse the current HTTP and PostgreSQL fixtures. Verify saved state with a fresh no-tracking context.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0014-AC-01 | Contracts and access control. | Read as each recognized role. Verify rejection without authentication or a recognized role. |
| US-0014-AC-02 | Persistence and reads. | Compare public error status and title for missing, deleted, and currently banned accounts. Include a staff caller. Verify visibility after a ban is lifted or expires. |
| US-0014-AC-03 | Persistence and reads; Contracts and access control. | Check the exact profile and link fields, current avatar reference, empty links, creation time, and role names. |
| US-0014-AC-04 | Persistence and reads; Migration and rollout. | Update directory contract tests. Check creation-time sorting and protected inputs. Verify that staff fields other than links do not change. |
| US-0014-AC-05 | Replacement and deletion; Contracts and access control. | Replace links as owner and as Admin on another account. Include an Admin write to a banned account. Verify `403` for a User or Moderator targeting another account and `404` for an Admin targeting a deleted account. Check unchanged rows after denials. |
| US-0014-AC-06 | Validation; Replacement and deletion. | Save ten links, reject eleven, then edit and remove at the limit and add after removal. Overlap replacements and verify no partial merge or more than ten links. |
| US-0014-AC-07 | Validation. | Check length boundaries, blank fields, NUL, unsupported prefixes, and null items. Verify acceptance of FTP and prefix-based values under `[Url]`. Check exact accepted text, atomic rejection, and clear behavior for omitted, null, and empty collections. |
| US-0014-AC-08 | Replacement and deletion. | Save duplicate addresses. Replace the list with entries in a different order. Verify that write and read results use the latest submitted order and expose only labels and addresses. |
| US-0014-AC-09 | Replacement and deletion; Migration and rollout. | Check that a ban leaves link rows intact. After a ban ends, verify that the profile shows changes made by an Admin during the ban. Overlap Admin replacement with account deletion. Verify that no links survive a completed deletion. |
| US-0014-AC-10 | Persistence and reads; Contracts and access control. | Read staff results as Moderator and Admin. Check link order and fields, an empty list, links on a banned account, and omission on a deleted item. Verify that the existing `id` filter still selects the requested account. |

Review the additive migration for unchanged account and avatar references. Use the shared startup coverage under [SDD 0014](0014-integration-test-policy.md#migration-and-rollout).
Keep profile and account-deletion checks in `Users`. Do not maintain historical account models for this table.
Run the repository checks and independent live HTTP verification against the completed build. These checks are planned, not executed.

## Open questions and risks

- No design choice remains open.
- Clients must send every retained link on each write. A valid stale replacement can overwrite a later edit. The API does not merge requests or require a client version.
- Account concurrency paths are not uniformly implemented at the inspected revision. This feature coordinates link replacement with account deletion and restriction writes. It does not complete unrelated account-access work.

## Implementation sequence

1. Add the link entity, EF configuration, migration, and deletion cleanup in the existing account transaction.
2. Add profile and replacement DTOs, validation, mappings, and account-coordinated service operations.
3. Add the profile read and link replacement actions. Change both directory response field sets without changing their access or query controls.
4. Align the affected user-discovery PRD and SDD with both response field sets. Update the existing deletion inventory to include the link rows.
5. Add the focused tests. Run the repository checks and isolated live HTTP checks on the final build.
