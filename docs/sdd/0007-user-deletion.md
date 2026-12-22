# User deletion — SDD 0007

- Feature: `user-deletion`
- Status: Approved baseline and account ID revisions; logging revision in draft.
- Approved visible account ID revision: Draft Git blob `32919035b114d8181e5b5b82825871001fff663a`, approved by the user.
- Approved internal account ID revision: Draft Git blob `33b080f6590d464e89ab9ecfb85497f8c321444e`, approved by the user.
- Approved baseline: Draft Git blob `388711045fd81aaf78493443634b3a0220df1b93`, approved by the user under REVIEW-01.
- PRD: [User deletion](../prd/0006-user-deletion.md)
- PRD source revision: Current PRD Git blob `023a85dab307ca0467944747fa098f73016631b6`.
- Codebase inspected at: PR20 working candidate composed from `225c846` and `51070ea`.
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [Account access](0002-account-access.md); [Roles](0003-role-administration.md); [User discovery](0006-user-discovery.md); [Moderation](0008-user-moderation.md); [Reviews](0016-game-system-ratings-and-reviews.md); [Integration tests](0014-integration-test-policy.md).

## Context and constraints

Keep the original `AppUser` row and ID. Remove all other account PII and credentials.
Retained resource and history participant references stay unchanged. Authorized readers can still see the original IDs.
Where output includes a username, use the stored replacement. Deletion does not guarantee anonymity.
Do not inspect retained content for PII or define log and backup retention.
The current user-approved revision selects ordinary single-attempt account transactions for at most 100 users.

## Decisions and alternatives

| Decision | Reason and authority |
|---|---|
| Keep the account row and original ID. | Approved ID revisions; required review AuthorId and Restrict relationship stay valid. |
| Assign a persisted random replacement username. | Approved visible ID revision; no shared replacement account or ID-derived suffix. |
| Check at most three generated candidates before cleanup. | Current approved simplification; ordinary taken names use a fresh suffix. Concurrent collision retry is deferred. |
| Clear email after the last Identity operation. | Identity requires email during validation. `RequireUniqueEmail` stays true for active users. |
| Retain User/Moderator self-deletion; reject every Admin membership. | Current approved Admin self-deletion deferral, including mixed roles. |
| Use explicit single-attempt ordinary transactions. | Current approved account simplification; no coordinator, custom revision, lock, CAS, Serializable isolation, or automatic replay. |
| Preserve native Identity and database protections. | Checked direct Identity results and existing unique constraints fail safely. |

## Components and data

### Deletion inventory and invariants

Set `DeletedAt` to UTC. Do not hard-delete the account, clear foreign keys, reassign resources, or create a shared replacement account.
A missing row means an unknown account; non-null `DeletedAt` means already deleted.

| Current field or relationship | Cleanup |
|---|---|
| `Id` | Keep unchanged. |
| `UserName`, `NormalizedUserName` | Set and normalize the approved replacement through Identity. |
| `Email`, `NormalizedEmail`, `EmailConfirmed` | Set null, null, false after all Identity operations. |
| `PhoneNumber`, `PhoneNumberConfirmed` | Set null and false. |
| `PasswordHash` | Remove. |
| `SecurityStamp`, `ConcurrencyStamp` | Replace security state; never retain former credential proof. Keep native concurrency behavior. |
| `TwoFactorEnabled` | Set false. |
| `LockoutEnabled`, `LockoutEnd`, `AccessFailedCount` | Set false, null, and zero. `DeletedAt` independently blocks access. |
| `CreatedAt` | Reset to the non-personal `DateTime.UnixEpoch` value. |
| `UserRoles`, `UserClaims`, `UserLogins` | Remove every row for the account. Check Identity cleanup results. |
| `UserTokens` | Remove all rows, including authenticator key and recovery-code material. |
| `RefreshTokens` | Remove active, expired, rotated, and previously revoked rows. |
| `GameSystemReview.AuthorId` and all other retained resource references | Keep unchanged, including reviews on hidden systems. |
| `UserBan.UserId`, `BannedByUserId`, `UnbannedByUserId` | Keep unchanged for every participant. Keep legacy nulls; do not invent lost IDs. |
| Ban state, reasons, review text, resource content | Keep unchanged, even when embedded personal text remains. |
| Logs and backups | Outside this cleanup operation. No retention promise. |

This inventory covers current inherited Identity fields and custom account fields.
Future account fields and associated resources must join the inventory before release.
No administrative audit entity currently exists. This change adds none; future audit must retain participant IDs without copied personal details.

### Replacement username and email

Generate `deleted-user-` plus eight characters from `abcdefghijklmnopqrstuvwxyz0123456789`.
Do not derive the suffix from the ID or former profile details. Keep the replacement stable on later reads.
Generate at most three candidates. Reject the former normalized name and any name found by normal Identity lookup.
Choose another fresh candidate when taken. Finish these checks before destructive writes.
If all candidates fail, return 409 without changes.
The existing `UserNameIndex` remains the final integrity constraint across active and deleted users.
An Identity duplicate result or native unique collision after lookup can fail with 409 and full rollback.
Do not retry the whole operation or maintain a hidden shared counter. Concurrent collision retry is deferred.

Keep `RequireUniqueEmail` true. Complete every Identity operation while the original email is still available.
Then set tracked email fields to null and confirmation to false in the same transaction.
Do not call any Identity update after that final cleanup.

### Deletion flow

1. Validate route input and resolve the actor from authentication, not a request field.
2. Begin one ordinary transaction on the existing `AppDbContext` shared by Identity.
3. Read current actor state. Check bearer stamp, deletion, active ban, lockout, and required roles.
4. Resolve the administrative target or use the actor for self-service. Check deleted state and role restrictions.
5. Reject any Admin self-deletion or administrative Admin target with 403 before cleanup.
6. Select an available replacement with at most three generation checks.
7. Remove roles, claims, logins, password, Identity token material, and all refresh rows. Check direct Identity results.
8. Set the replacement and change the security stamp through Identity.
9. Clear remaining personal and state fields, including email, with tracked writes. Set `DeletedAt`.
10. Save and commit once. Do not run a second operation after commit.

The shared cleanup does not load or modify bans or reviews.
It avoids historical FK delete actions because the account row remains.
Ban and lift subsequently reject the deleted target.

### Shared account-write coordination

This heading retains existing links. The current contract is ordinary atomic transactions, not shared coordination.
[Account access](0002-account-access.md#account-concurrency-and-atomic-writes) defines the single-attempt boundary.
Native Identity concurrency results and EF exceptions fail without automatic operation retry.
No original-proof capture or adoption across retries applies because there are no retries.
No synthetic actor write or shared administrative-availability state is required.
Stronger account interleaving, concurrent failed-password accounting, and parallel same-refresh single-use guarantees are deferred.
Catalog and review concurrency tokens, indexes, behavior, and tests remain unchanged.

### Deferred Admin self-deletion

Any Admin membership receives 403, including Admin+User, Admin+Moderator, and all-three memberships.
Account data, roles, credentials, and history remain unchanged on this denial.
No working-Admin cross-account guarantee applies while all Admin deletion is forbidden.
Independent failed-password and lockout writes remain valid and must not be undone by another account's denial.

### Refresh tokens and access limits

After commit, login, refresh, recovery, and bearer authentication reject deleted accounts.
Keep current deletion, ban, lockout, and stamp checks. Do not restore access through ban lift or expiry.
Read authoritative committed state. Already executing requests are not cancelled.
Stronger overlapping-writer cutoff guarantees remain deferred, not proven by an ordinary transaction.

### Attribution across retained histories

Keep every original participant ID in existing storage, authorized responses, filters, and exports.
Use the persisted replacement wherever the contract includes a username. Never expose former profile details.
Reviews retain required `AuthorId` with Restrict and return `authorId` without a username.
Legacy absent participants remain absent, not invented deleted accounts.
History reasons, content, ratings, counts, and visibility remain unchanged.
Deletion grants no new read permission. External copies, logs, and backups can still link the original ID.

## Contracts and access control

### Deletion endpoint

`DELETE /api/users/{id}` requires current Admin and rejects any Admin target, including self.
`DELETE /api/users/me` derives the target from authentication and permits User or Moderator without Admin membership.
No password confirmation, client-selected target, or restoration endpoint is added.
Both actions return 204 only after commit.

### Failures and transaction limits

| Condition | Result |
|---|---|
| Invalid mapped input | 400 before writes. |
| Missing actor, stale bearer stamp, deleted, banned, or locked actor | 401. |
| Insufficient role, any Admin self-deletion, or administrative Admin target | 403 without changes. |
| Missing target | 404. |
| Already deleted, candidate exhaustion, native Identity concurrency, or unique collision | Safe 409 without partial changes. |
| Unexpected failure | Generic 500 after rollback. |

Keep shared Problem Details and trace IDs. Server logs retain original exceptions, full messages, and stacks.
The logging revision remains pending approval; this change does not replace the existing logging policy.
A post-COMMIT exception retains its original diagnostic identity. Do not replay a committed operation.

## Migration and rollout

Preserve byte and mode of every historical migration source and designer from both pinned revisions.
Add one forward migration to remove unused `WriteRevision`; update the final snapshot.
Keep historical `AccountWriteCoordination` and `RemoveAdminAvailability`, including the original forward-only boundary.
Do not restore runtime Admin availability state or rewrite published metadata.
Verify upgrade, immediate downgrade, and re-upgrade with unchanged accounts, credentials, resources, and participant IDs.
Legacy null history references cannot be reconstructed. Do not backfill them or make ban relationships required.
Existing physical deletions cannot be reversed. This operation retains IDs for future deletions.
Assess old retained deleted accounts separately; no live cleanup or deployment is authorized here.

## Requirements coverage and verification

[SDD 0014](0014-integration-test-policy.md#account-deletion) maps US-0006-AC-01 through AC-12.
Current HTTP integration checks must read committed state with a fresh context.
Cover retained-ID self-deletion with real reviews, complete Identity cleanup, participant filters, repeated deletion, and access denial.
Retain rollback, pre-COMMIT, post-COMMIT original diagnostics, mixed Admin memberships, and independent lockout coverage.
Check candidate collisions before cleanup and native collision rollback without retries.
Do not use removed race guarantees or old physical-delete assertions as acceptance criteria.

## Open questions and risks

No deletion policy question remains open. Retained IDs do not provide anonymity.
Stronger account interleaving guarantees are deferred at the selected scale of at most 100 users.
Logs, backups, content inspection, operational legacy cleanup, and deployment readiness remain separate work.

## Implementation sequence

1. Preserve migration history and unrelated review/catalog behavior.
2. Use one explicit ordinary transaction per account use case.
3. Retain IDs, clean all other account fields and credentials, and select the persisted replacement before cleanup.
4. Verify real HTTP behavior, rollback, native conflicts, and migration frontiers.
