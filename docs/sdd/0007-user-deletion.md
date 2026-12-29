# User deletion — SDD 0007

- Feature: `user-deletion`
- Status: Approved baseline and account ID revisions; logging revision in draft.
- Approved visible account ID revision: Draft Git blob `32919035b114d8181e5b5b82825871001fff663a`, approved by the user.
- Approved internal account ID revision: Draft Git blob `33b080f6590d464e89ab9ecfb85497f8c321444e`, approved by the user.
- Approved baseline: Draft Git blob `388711045fd81aaf78493443634b3a0220df1b93`, approved by the user under REVIEW-01.
- PRD: [User deletion PRD](../prd/0006-user-deletion.md)
- PRD source revision: Approved PRD Git blob `ed15b7a2eae385f0a36f060da75990dce1f2fcbf`.
- Codebase inspected at: `4e76979` (baseline), `a5ae1785907a15242db491b56bcaf7efb0b5de0e` (internal account IDs).
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [Account access](0002-account-access.md); [Role administration](0003-role-administration.md); [API infrastructure](0010-api-infrastructure.md); [User discovery](0006-user-discovery.md); [User moderation](0008-user-moderation.md).

## Context and constraints

Administrative deletion and self-service deletion keep the original account ID and all internal references in retained records.
Deletion removes all other account PII and prevents further access.
Authorized readers still see the original account ID. Username fields show the stored replacement, not the former username.
Deletion does not inspect retained content for PII or define log and backup retention.

### Current-code evidence

[UsersController](../../src/Unrolld.Api/Controllers/UsersController.cs), `Delete`, exposes `DELETE /api/users/{id}` under `RequireAdmin`.
[UsersService](../../src/Unrolld.Business/Services/UsersService.cs), `DeleteAsync`, rejects self-deletion and permits another Admin as target.
It checks missing and already-deleted accounts before starting its transaction.
It removes roles and password, then replaces username and email with values derived from the unchanged account ID.
It clears phone fields, disables two-factor authentication, sets permanent Identity lockout, and sets `DeletedAt`.
It revokes active refresh records through [RefreshTokenHelper](../../src/Unrolld.Business/Helpers/RefreshTokenHelper.cs).
It keeps the account ID, linked bans, claims, external logins, stored Identity tokens, and old refresh rows.
It does not explicitly clear stored authenticator keys or recovery material.
No self-service endpoint, last-working-Admin safeguard, or complete privacy inventory exists in this flow.
The current transaction does not establish coordination with other account transitions or concurrent issuance.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Keep `User.Id` and all internal account references in retained records. | Foreign keys stay valid without a replacement account. The ID can still link records internally. | [PRD 0006, rules 8 and 12–14](../prd/0006-user-deletion.md#business-rules). |
| Keep visible IDs and assign a unique username at deletion. | Readers can still link records by ID. The replacement does not contain former profile details. | PRD 0006, AC-04 and AC-07–08. |
| Use eight random lowercase letters or digits. Allow three attempts. | The unique index prevents duplicate names even when requests overlap. | The user selected the suffix and retry limit. |
| Clear email after the last Identity operation. | Identity requires an email during validation. Active account validation stays unchanged. | The user selected a final tracked write in the deletion transaction. |
| Keep content, logs, and backups outside account-field cleanup. | The selected scope excludes content inspection and specifies no log or backup retention period. | USER-02 full answer. |
| Reject administrative deletion of any Admin target. | Additional User or Moderator memberships do not make an Admin eligible. | USER-03; DEC-29. |
| Add authenticated self-service deletion for every recognized role. | The authenticated actor supplies the only self-service target. Restoration remains excluded. | USER-04; DEC-30. |
| Coordinate the last working Admin across accounts. | Per-target version checks cannot prevent two Admins from deleting different accounts concurrently. | USER-04 and TECH-04. |
| Use EF optimistic state with bounded retries. | Every conflicting writer participates. Handwritten SQL and independent session storage are not approved. | TECH-01 and TECH-04. |
| Commit related changes atomically. | Identity cleanup, access revocation, and the deletion marker must commit together. Replacement names cannot collide. | TECH-15. |

## Components and data

### Deletion inventory and invariants

Keep the `User` row and its original `Id`. Set `DeletedAt` to the UTC deletion time.
Do not delete the row, reassign its resources, or clear participant foreign keys.
A missing row identifies an unknown account. A non-null `DeletedAt` identifies an account that the product already deleted.

| Data class | Required target invariant | Required inventory work |
|---|---|---|
| Account fields | Keep the original ID. Assign a unique replacement username. | Remove personal values, normalized copies, external identity links, and copied personal data. |
| Profile links | No profile links remain after deletion. | Remove `UserProfileLink` rows in the account deletion transaction after the account write acquires its lock. |
| Profile favorites | No favorites remain, including favorites for soft-deleted game systems. | Remove `UserFavoriteGame` rows in the same transaction after the account write acquires its lock. See [SDD 0022](0022-profile-favorite-games.md#validation-and-writes). |
| Profile wishlist | No wishlist entries remain, including entries for soft-deleted game systems. | Remove `UserWishlistGame` rows in the same transaction after the account write acquires its lock. See [SDD 0043](0043-game-wishlists-and-selection-counts.md#wishlist-writes-and-account-deletion). |
| Notifications | No notifications remain for the deleted recipient. | Remove unseen, seen, and expired rows in the same transaction after the account write. See [SDD 0027](0027-notifications.md#storage-and-internal-creation). |
| Yearly recaps | No private recap remains for the deleted owner. Other owners keep their saved results. | Remove the owner's recap rows in the same transaction. See [SDD 0045](0045-personal-yearly-play-recap.md#atomic-save-and-deletion). |
| Pending recovery email | No pending recovery email remains for the deleted account. | Remove pending rows in the same transaction after the account write. See [task #32 and SDD 0002](0002-account-access.md#v01-recovery-delivery). |
| Campaign characters | Close the deleted participant's open activity periods. Keep character records, pictures, and earlier periods. | Use the participation end date and time in the same campaign cleanup transaction. See [SDD 0036](0036-campaign-characters.md#character-writes-and-participation-changes). |
| Campaign invitations | Pending invitations to or from the deleted account become unavailable. Final decisions remain. | Remove pending rows in the same transaction after the account write. See [SDD 0034](0034-campaign-invitations.md#responding-and-account-deletion). |
| Campaigns | Close the deleted account's active period. Keep the campaign, account IDs, and history. | If deletion removes the master, select a successor or close the final assignment. Complete the campaign only if no active participants remain and it was not already Ended. Call `ICampaignService` to save the campaign changes and any succession notifications in the same transaction. See [SDD 0033](0033-campaign-participation-and-master-transfer.md#account-deletion). |
| User follows | No follows remain in either direction for the deleted account. | Remove incoming and outgoing rows in the same transaction after the account write. See [SDD 0030](0030-user-follows.md#follow-and-unfollow-writes). |
| Credentials and recovery material | No usable password, authenticator key, recovery code, external login, or Identity credential remains. | Inventory claims, logins, tokens, key material, credential stores, and indirect identity references. |
| Refresh records and security state | No refresh credential permits access. | Check active, expired, rotated, and revoked records for credentials and copied PII. |
| Reviews and other resources | Internal author, owner, and other account references stay unchanged. Visibility rules still apply. | Check each relationship, including reviews on hidden game systems. |
| Bans, moderation history, and administrative audit | Keep original target, issuer, lift actor, and audit participant IDs. | Remove copied personal details, including old email addresses. Check each participant separately. |
| Retained content | Do not inspect or edit resource content for embedded PII. | Separate account-attribution metadata from review text, reasons, descriptions, and other retained content. |
| Logs and backups | No deletion or retention promise is invented by this operation. | Record separate operational work; apply shared secret-safe logging requirements to new requests. |

[User](../../src/Unrolld.Data/Entities/User.cs) inherits Identity fields.
[AppDbContext](../../src/Unrolld.Data/AppDbContext.cs) includes claims, logins, tokens, roles, refresh tokens, and bans.
These are known inventory inputs, not a complete schema inventory or proof of cleanup.
Reviews are retained target resources even though the current context has no review entity.
Future associated resource types must join the deletion inventory before their release.

### Replacement username and email

Generate `deleted-user-` followed by eight random characters from `abcdefghijklmnopqrstuvwxyz0123456789`.
Use the same stored username on subsequent reads. Do not derive the suffix from the account ID or former details.
Reject a candidate that matches the former normalized username. Use Identity to set and normalize the new username.
The unique `UserNameIndex` covers active and deleted accounts, including concurrent registrations.

Treat Identity's duplicate username result and a PostgreSQL unique violation on `UserNameIndex` as name collisions.
Roll back the attempt. Reload state, repeat authorization checks, and try a fresh suffix.
Allow at most three name attempts across the operation, including the first attempt. Do not reset the shared concurrency retry budget.
After three collisions, return 409 without partial changes. Do not classify unrelated failures as name collisions.

[Identity configuration](../../src/Unrolld.Data/Extensions/ServiceCollectionExtensions.cs) sets `RequireUniqueEmail` to true.
Keep that setting for active accounts. Complete all Identity writes before clearing the deleted account's email.
In the same transaction, set `Email` and `NormalizedEmail` to null and `EmailConfirmed` to false on the tracked account.
Use `SaveChangesAsync` with the account concurrency check. Do not call Identity updates after clearing the email.

### Deletion flow

The administrative and self-service paths share one atomic deletion operation after their distinct authorization checks.

1. Resolve the actor from the authenticated principal.
2. Select the self-service target from that actor, or resolve the administrative route target.
3. Load current actor and target state within the coordinated operation.
4. Validate recognized roles, deletion eligibility, and administrative target restrictions.
5. For Admin self-deletion, validate another working Admin through shared coordination.
6. Revoke credentials and change the account security stamp within the same transaction.
7. Remove roles, credential material, claims, and external logins.
8. Assign the replacement username through Identity.
9. Remove remaining account PII except the ID, including email and copied personal fields.
10. Remove profile links, favorites, notifications, and follows after the account write acquires the lock.
11. Save `DeletedAt` and the tracked changes without changing retained foreign keys or resource content.
12. Commit before returning success.

[UserBanConfiguration](../../src/Unrolld.Data/Configurations/UserBanConfiguration.cs) uses `Cascade` for the target and `SetNull` for the issuer and lift actor.
Updating the account row avoids both effects.
Deletion neither creates a new ban nor lifts an existing ban.
Both later ban and lift actions reject the deleted target.

### Shared account-write coordination

The [account-access protocol](0002-account-access.md#account-concurrency-and-atomic-writes) owns the shared EF concurrency policy.
TECH-04 requires an EF concurrency state checked and advanced by every conflicting account writer.
This state is separate from the security stamp. A concurrency version detects write conflicts; the stamp invalidates credentials.
Role additions must not invalidate current access claims merely because they advance concurrency state.

The shared protocol covers administrative deletion, self-deletion, ban, lift, role additions, login issuance, and refresh rotation.
It also covers logout, replay termination, password change/reset, failed-password counters, lockout, and recovery eligibility changes.
All Identity store writes and token writes must participate through the same context and operation transaction.
Authorization-dependent actor and target state must be revalidated after a concurrency conflict.
A request cannot rely only on roles or eligibility read before the transaction.

Identity concurrency results and EF concurrency exceptions use the same bounded retry policy.
On a concurrency conflict, roll back the complete attempt and reload current state.
Retry only through one shared finite attempt bound. Do not retry only the final `SaveChangesAsync`.
The implementation must specify and test that bound before implementation acceptance.
An exhausted optimistic retry returns HTTP 409 without internal details or partial writes.
A reloaded permanent denial returns its applicable 401, 403, 404, or already-deleted conflict instead of another attempt.
A retry cannot convert revoked proof into fresh authorization or select a different credential.
Failed-password counter writes must commit before authentication failure; rollback must not erase a counted attempt.
No unbounded retry or handwritten-SQL exception is selected.

Related TECH-15 operations must retain their atomic guarantees.
Registration must commit account, default role, and initial credentials together, with concurrency-safe email uniqueness.
Password reset must commit password, failed-lockout clearing, stamp change, and refresh revocation together.
Refresh rotation must not lose a committed successful response because later cleanup fails.
Replay termination must commit stamp change and account-wide refresh revocation before returning authentication failure.
Throwing inside a rollback boundary must not undo that termination.
These shared requirements prevent adjacent auth changes from bypassing deletion; they do not add a logical-session model.

### Last working Admin coordination

Admin self-deletion requires shared EF coordination across affected accounts, not only a version on each deletion target.
The operation must check and advance shared administrative-availability state in the same transaction.
Every operation that can change working-Admin eligibility must participate in that shared coordination.
This includes relevant role, password, failed-lockout, recovery, deletion, and restriction changes.
Time-based expiry must be evaluated from current committed state at the operation's evaluation time.

A working Admin has current Admin membership, no deletion or active ban, and no current lockout preventing sign-in.
It also has a usable configured authentication path; a role row or an existing access token alone is insufficient.
Self-deletion requires another working Admin after the planned transition.
Two Admins deleting different accounts must conflict on the shared coordination state.
After a conflict, the losing attempt reloads the remaining Admin set and repeats the safeguard.
If no other working Admin remains, reject with 409 before any deletion commits.
Independent failed-password lockout and recovery rules remain unchanged; the safeguard cannot disable them to create a nominal working Admin.
The shared state's exact entity and field inventory remain implementation details.
This state must not contain copies of personal account details.

### Refresh tokens and access limits

The target changes the security stamp and revokes all active refresh credentials atomically with deletion.
Subsequent login, renewal, and bearer authentication after commit must fail for the deleted account.
Reject authentication for a missing account or an account with a non-null `DeletedAt`.
Authentication reads authoritative committed account state, without a lagging cache or replica that weakens the boundary.
Login and refresh recheck deletion and active-ban state inside the shared account-write protocol before issuance commits.
Concurrent issuance cannot create usable credentials after a completed deletion.
Requests already authenticated and executing are not cancelled.

The current [bearer event](../../src/Unrolld.Api/Auth/ProblemDetailsJwtBearerEvents.cs) compares stored and token security stamps.
It does not independently check deletion or active-ban state.
Current deletion calls `RemovePasswordAsync`, but has no explicit stamp-change call.
Substituted Identity tests cannot establish real stamp persistence or complete access cutoff.
Current [AuthService](../../src/Unrolld.Business/Services/AuthService.cs) refresh does not independently gate deletion, lockout, or bans.
These are current-code gaps, not accepted target exceptions.
Ban expiry and lifting cannot reverse deletion or restore revoked credentials.
Recovery request and completion are unavailable for deleted or banned accounts.
Successful permitted reset clears failed-password lockout only; it cannot clear deletion or an active ban.

### Attribution across retained histories

Keep original account IDs in all existing participant ID fields, including authorized audit output and exports.
Where a contract includes a username, return the stored replacement for each deleted participant. Never return former profile details.
[Reviews](0016-game-system-ratings-and-reviews.md#contracts-and-access-control) return the original `authorId` without a username.
Match existing participant ID filters against retained references, including deleted accounts. Apply the same predicates to totals and items.
Ordinary account discovery still excludes deleted accounts. Deletion grants no new read permissions.
Retained text can still contain PII because content inspection and rewriting are excluded.
The operation makes no claim that copies already held by clients, logs, or backups disappear.

## Contracts and access control

### Deletion endpoint

Administrative deletion retains `DELETE /api/users/{id}` and returns 204 after commit.
It requires an authenticated current Admin and rejects any target with Admin membership.
The service repeats target eligibility checks; controller policy alone cannot protect future direct service callers.
Self-targets use the separate self-service contract, not administrative deletion of an Admin target.

The new self-service action accepts no client-selected target identifier.
It derives the target from the authenticated principal and permits current User, Moderator, or Admin membership.
Its route name must be recorded before implementation; this design defines the identity and response contract without selecting that spelling.
Success returns 204 only after commit, even though the operation invalidates the credential used by that request.
No extra password-confirmation requirement is invented by this design.
Invalid or restricted authentication follows the shared auth contract; self-service deletion has no restriction-bypass exemption.
No restoration action is added.

### Failures and transaction limits

| Condition | Target HTTP result |
|---|---|
| Successful authorized deletion | 204 after atomic commit. |
| Invalid mapped input, NUL, or overlong identifier | 400 before writes. |
| Missing actor, invalid bearer, or blocked authentication | 401. |
| Administrative caller lacks Admin, or administrative target has Admin membership | 403. |
| Self-service caller lacks a recognized role or tries to substitute a target | 403 without changing another account. |
| Missing target | 404. |
| Already-deleted target, last-working-Admin safeguard, three username collisions, or exhausted write conflict | 409 without partial changes. |
| Ban or lift against deleted target | 409 through the moderation contract. |
| Unexpected failure | 500 without internal details. |

Expected Identity and database conflicts must map to safe public errors, not raw Identity descriptions or constraint details.
TECH-10 requires explicit Problem Details with `traceId` for all failure paths.
[API infrastructure](0010-api-infrastructure.md#request-logging) defines the Production formatter and its limits under TECH-11.
Administrative audit remains separate and must follow deleted-participant privacy.
No new deletion-audit product requirement or retention period is inferred from the old missing-actor finding.

## Migration and rollout

This documentation task performs no purge, migration, schema change, or production operation.
The existing `DeletedAt` column and account key support this design. No key migration or reassignment of records is necessary.
Check existing deleted accounts for ID-derived names, email addresses, credentials, and copies of personal data.
Apply the same cleanup to those accounts without changing their IDs, deletion times, or retained references.
Replace legacy ID-derived usernames once. Keep valid replacement usernames stable on later runs.
Verify that participant IDs and filters continue to work without exposing former profile details.
Use startup migrations under TECH-14; do not rewrite deployed migrations as if deployed data had changed.
Log and backup work remains separate, without a selected retention schedule.

## Requirements coverage and verification

[SDD 0014](0014-integration-test-policy.md#account-deletion) maps `US-0006-AC-01` through `US-0006-AC-12` to planned checks.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0006-AC-04 | Deletion inventory and invariants. | Compare the saved ID before and after deletion. Check personal fields, normalized values, external logins, and replacement names. |
| US-0006-AC-07 | Attribution across retained histories. | Verify unchanged resource IDs, author references, content, and visibility. Check unchanged account IDs and replacement usernames where applicable. |
| US-0006-AC-08 | Attribution across retained histories. | Delete each participant in turn. Check that IDs, matches, totals, and text stay unchanged. Verify replacement usernames in applicable fields and exports. |
| US-0006-AC-11 | Replacement username and email. | Force a normalized collision and a concurrent conflict. Check a new suffix, rollback after three collisions, and atomic email cleanup. |

### Existing verification evidence

[UsersServiceTests](../../tests/Unrolld.Business.Tests/Services/UsersServiceTests.cs) covers invalid IDs, self-deletion refusal, missing accounts, and repeated deletion.
[DeletionTests](../../tests/Unrolld.IntegrationTests/Users/DeletionTests.cs) reads the retained account by its original ID after administrative deletion.
It checks selected credential changes, retained text, access denial, repeated deletion, and rollback.
These tests do not establish complete PII removal or private attribution for every participant.

## Open questions and risks

- The retained ID can link records to each other and to external copies of the ID. Deletion does not guarantee anonymity.
- The inventory of personal fields and copied values is incomplete.
- Current deletion still rejects self-service and permits peer-Admin deletion.
- Per-account and cross-account administrative coordination are missing from the current operation.
- The shared finite retry bound and complete writer participation require specification before implementation acceptance.
- Current deterministic replacement values preserve linkage and can collide with existing normalized names.
- Claims, login rows, Identity tokens, recovery material, and historic refresh rows need inventory-driven cleanup.
- [UserMapper](../../src/Unrolld.Business/Mappers/UserMapper.cs) and [UserBanMapper](../../src/Unrolld.Business/Mappers/UserBanMapper.cs) can expose legacy ID-derived email addresses.
- Concurrent access cutoff and the last working Admin safeguard still need verification.
- Logs, backups, and embedded content remain separate scope limits, not promises of complete historical erasure.

## Implementation sequence

This sequence describes future dependencies, not authorization to implement them now.

1. Inventory every account field, credential store, copied identity value, and resource relationship.
2. Preserve visible participant IDs and map stored replacement usernames where contracts include usernames.
3. Specify the shared finite retry policy and cross-account working-Admin coordination.
4. Add participating account, role, auth, lockout, and recovery transitions to that protocol.
5. Define administrative and actor-derived self-service contracts without restoration.
6. Implement atomic cleanup and credential revocation without changing retained account references.
7. Review migration safety, exact PRD binding, and final approval before release work.
