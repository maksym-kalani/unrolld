# User deletion — SDD 0007

- Feature: `user-deletion`
- Status: Approved baseline; logging revision draft.
- Approved baseline: Draft Git blob `388711045fd81aaf78493443634b3a0220df1b93`, approved by the user under REVIEW-01.
- PRD: [User deletion PRD](../prd/0006-user-deletion.md)
- PRD source revision: Current PRD Git blob `e023d58232810495e185e93ae25bc53acbcd1e87`.
- Original approved PRD binding: Git blob `903927369d20bbf5aaa11ea6fc1c624b93e9f7a5`.
- Current narrow revision: User-approved on 2026-12-21: two total operation attempts and deferral of Admin self-deletion.
- Codebase inspected at: `4e76979d3fb6b8e6a7effe6363ae4258407d0809`
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [Account access](0002-account-access.md); [Role administration](0003-role-administration.md); [API infrastructure](0010-api-infrastructure.md); [User discovery](0006-user-discovery.md); [User moderation](0008-user-moderation.md).

## Context and constraints

This document defines administrative deletion and new self-service deletion from confirmed answers in the historical register.
[Historical USER-01 through USER-04](https://github.com/maksym-kalani/unrolld/blob/99c01e2a62ade9531a572299a12469205bc7f36b/docs/specification-review.md#user-discovery-and-deletion) replace the earlier selected-field scrub and self-deletion refusal.
The register at Git revision `99c01e2a62ade9531a572299a12469205bc7f36b` is historical evidence, not an active document.
The target removes all account PII and former-identity links while retaining reviews and all created or associated resources.
It does not inspect retained content for PII or define log and backup retention.
The user approved the question-free baseline under [historical REVIEW-01](https://github.com/maksym-kalani/unrolld/blob/99c01e2a62ade9531a572299a12469205bc7f36b/docs/specification-review.md#review-01--approve-the-identified-final-specification-revision) for documentation only.
The current narrow revision separately records the user-approved two-attempt bound and deferral of Admin self-deletion.
Historical [USER-04](https://github.com/maksym-kalani/unrolld/blob/99c01e2a62ade9531a572299a12469205bc7f36b/docs/specification-review.md#user-04--are-self-service-deletion-or-restoration-included) and [TECH-04](https://github.com/maksym-kalani/unrolld/blob/99c01e2a62ade9531a572299a12469205bc7f36b/docs/specification-review.md#tech-04--how-are-concurrent-account-transitions-coordinated) record that approval on 2026-12-21.

### Historical baseline code evidence

[UsersController](../../src/Unrolld.Api/Controllers/UsersController.cs), `Delete`, exposes `DELETE /api/users/{id}` under `RequireAdmin`.
[UsersService](../../src/Unrolld.Business/Services/UsersService.cs), `DeleteAsync`, rejects self-deletion and permits another Admin as target.
It checks missing and already-deleted accounts before starting its transaction.
It removes roles and password, then replaces username and email with values derived from the unchanged account ID.
It clears phone fields, disables two-factor authentication, sets permanent Identity lockout, and sets `DeletedAt`.
It revokes active refresh records through [RefreshTokenOps](../../src/Unrolld.Business/Services/RefreshTokenOps.cs).
It keeps the account ID, linked bans, claims, external logins, stored Identity tokens, and old refresh rows.
It does not explicitly clear stored authenticator keys or recovery material.
No self-service endpoint, last-working-Admin safeguard, or complete privacy inventory exists in this flow.
The current transaction does not establish coordination with other account transitions or concurrent issuance.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Remove all account PII and former-identity links. | Masking a few fields cannot satisfy deletion privacy. Resources must survive without identifying account attribution. | USER-01, USER-02; DEC-27 and DEC-28. |
| Keep content, logs, and backups outside account-field cleanup. | The selected scope excludes content inspection and specifies no log or backup retention period. | USER-02 full answer. |
| Reject administrative deletion of any Admin target. | Additional User or Moderator memberships do not make an Admin eligible. | USER-03; DEC-29. |
| Retain User/Moderator self-deletion; defer Admin self-deletion. | Any Admin membership returns 403 without persisted changes. The actor supplies the target. Restoration remains excluded. | Current USER-04; DEC-30. |
| Remove shared Admin-availability coordination from runtime. | All Admin deletion is forbidden; no cross-account working-Admin guarantee is currently required. | Current USER-04 and TECH-04. |
| Use EF optimistic state with two total attempts. | Initial attempt plus one retry repeats the whole operation. Every conflicting writer participates. Handwritten SQL and independent session storage remain excluded. | TECH-01 and current TECH-04. |
| Commit related changes atomically. | Partial Identity cleanup, revocation, or attribution rewriting would violate the target. Replacement names cannot collide. | TECH-15. |

## Components and data

### Deletion inventory and invariants

The exact storage representation remains an implementation design task.
This design does not select hard deletion, an account tombstone schema, or a fixed replacement-username format.
The design must prove the following invariants before implementation acceptance.

| Data class | Required target invariant | Required inventory work |
|---|---|---|
| Account PII and normalized values | No former username, email, phone, or other identifying account value remains in live account data. | Inspect every inherited Identity field, normalized field, custom field, index, and copied account value. |
| Credentials and recovery material | No usable password, authenticator key, recovery code, external login, or Identity credential remains. | Inventory claims, logins, tokens, key material, credential stores, and indirect identity references. |
| Refresh records and security state | No usable refresh credential or retained former-identity bridge survives deletion. | Include active, expired, rotated, and previously revoked records; assess replay history without preserving a former-identity resolver. |
| Reviews and all created or associated resources | Resources remain under their existing visibility rules; account attribution becomes exactly `deleted user`. | Inventory creator, owner, author, participant, membership, assignment, and other account relationships. |
| Ban and administrative histories | Retain history without deleted participant IDs, old-email snapshots, or resolvable former-identity links. | Inspect target, issuer, lift actor, audit actor, audit target, and copied identity metadata. |
| Anonymous operational records | Any retained key is non-identifying and cannot resolve to the former account ID or person. | Remove direct links, deterministic replacement identifiers, and retained mapping bridges. |
| Retained content | Do not inspect or edit resource content for embedded PII. | Separate account-attribution metadata from review text, reasons, descriptions, and other retained content. |
| Logs and backups | No deletion or retention promise is invented by this operation. | Record separate operational work; apply shared secret-safe logging requirements to new requests. |

[AppUser](../../src/Unrolld.Data/Entities/AppUser.cs) inherits Identity fields.
[AppDbContext](../../src/Unrolld.Data/AppDbContext.cs) includes claims, logins, tokens, roles, refresh tokens, and bans.
These are known inventory inputs, not a complete schema inventory or proof of cleanup.
Reviews are retained target resources even though the current context has no review entity.
Future associated resource types must join the deletion inventory before their release.

Response masking alone is insufficient. The live storage must not retain a bridge from anonymous attribution to the former account ID.
Current `deleted-user-{user.Id}` and `deleted-{user.Id}@deleted.invalid` replacements violate that invariant.
If storage requires replacement names, allocation must avoid former identifiers and normalized-name collisions.
A detected collision requires a bounded safe retry or safe failure, never a partial deletion.
The inventory must also reconcile already-deleted detection with removal of resolvable identity links.
It must not preserve an identity-to-resource mapping merely to report repeated deletion.
This is a storage design obligation, not approval of a particular tombstone or lookup scheme.

### Deletion flow

The administrative and self-service paths share one atomic deletion operation after their distinct authorization checks.

1. Resolve the actor from the authenticated principal.
2. Select the self-service target from that actor, or resolve the administrative route target.
3. Load current actor and target state within the coordinated operation.
4. Validate recognized roles, deletion eligibility, and administrative target restrictions.
5. For self-deletion, reject any Admin membership with HTTP 403 before cleanup or persisted changes.
6. Revoke credentials and change the account security stamp within the same transaction.
7. Remove account PII and former-identity links using the completed inventory.
8. Rewrite retained account-attribution metadata without changing retained resource content.
9. Remove roles, credential material, and unusable identity references.
10. Save the account transition and any anonymous operational state atomically.
11. Commit before returning success.

The final storage design determines whether a deleted marker or an anonymous replacement record remains.
No design may cascade-delete reviews, ban history, or other created or associated resources.
[UserBanConfiguration](../../src/Unrolld.Data/Configurations/UserBanConfiguration.cs) currently cascades hard deletion to target bans.
A future account-row deletion must therefore change those relationships before relying on hard deletion.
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
Allow two total attempts: the initial attempt and one retry of the whole operation.
Do not retry only the final `SaveChangesAsync`.
A post-COMMIT exception preserves the original exception identity and receives exactly one attempt, without retry.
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

### Deferred Admin self-deletion

Admin self-deletion is deferred, not permanently removed or fully implemented.
Every current Admin membership receives HTTP 403, including mixed-role accounts and concurrent requests.
The denial leaves account data, roles, credentials, and retained histories unchanged.
No cross-account working-Admin runtime guarantee applies while all Admin deletion is forbidden.
Remove runtime `AdminAvailability` state; retain per-account `WriteRevision` and all participating writers.
Independent failed-password lockout, recovery, authorization, and restriction checks remain unchanged.

### Refresh tokens and access limits

The target changes the security stamp and revokes all active refresh credentials atomically with deletion.
Subsequent login, renewal, and bearer authentication after commit must fail for the deleted account.
If storage removes the account row, a missing-account result must also reject old bearer credentials.
Any retained anonymous operational record must not become an authenticatable replacement account.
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

Retained resources identify the former account exactly as `deleted user`.
They must expose no original account ID, original account details, or resolvable former-identity link.
This rule covers deleted targets and deleted actors in moderation and administrative histories.
Non-deleted actors keep stable IDs and current display details, without old-email snapshots for attribution.
History filters cannot use a former participant ID to reattach anonymous history to that person.
Resource identifiers may remain stable if they do not retain a resolvable former-account link.
Retained text can still contain PII because content inspection and rewriting are excluded.
The operation makes no claim that copies already held by clients, logs, or backups disappear.

## Contracts and access control

### Deletion endpoint

Administrative deletion retains `DELETE /api/users/{id}` and returns 204 after commit.
It requires an authenticated current Admin and rejects any target with Admin membership.
The service repeats target eligibility checks; controller policy alone cannot protect future direct service callers.
Self-targets use the separate self-service contract, not administrative deletion of an Admin target.

The new self-service action accepts no client-selected target identifier.
It derives the target from the authenticated principal and permits User or Moderator membership without any Admin membership.
`DELETE /api/users/me` is the self-service route. Any Admin membership returns HTTP 403.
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
| Self-service caller has Admin membership, lacks User/Moderator membership, or tries to substitute a target | 403 without persisted changes. |
| Missing target | 404. |
| Already-deleted target or write conflict after two total attempts | 409 without partial changes. |
| Ban or lift against deleted target | 409 through the moderation contract. |
| Unexpected failure | 500 without internal details. |

Expected Identity and database conflicts must map to safe public errors, not raw Identity descriptions or constraint details.
TECH-10 requires explicit Problem Details with `traceId` for all failure paths.
[API infrastructure](0010-api-infrastructure.md#request-logging) defines the Production formatter and its limits under TECH-11.
Administrative audit remains separate and must follow deleted-participant privacy.
No new deletion-audit product requirement or retention period is inferred from the old missing-actor finding.

## Migration and rollout

This documentation task performs no purge, migration, schema change, or production operation.
The existing nullable `DeletedAt` migration supports only the current retained-row implementation.
It does not establish full account-PII removal or anonymous relationships.
Before implementation, complete the field/reference inventory and select a compliant storage transformation.
Assess existing deterministically renamed accounts, historical Identity records, and foreign-key delete behavior.
Any existing deleted records need the same privacy invariants as new deletions.
Avoid deleting retained resources or introducing collision-prone replacement names during migration.
Use startup migrations under TECH-14; do not rewrite deployed migrations as if deployed data had changed.
Log and backup work remains separate, without a selected retention schedule.

The current narrow implementation adds a forward migration that drops `AdminAvailability` without changing existing migration sources or designers.
It retains `WriteRevision` and the original forward-only `AccountWriteCoordination` migration.
Downgrade of the new migration restores the previous table and singleton only at the immediate previous frontier.
It cannot restore deleted identities or cross the original forward-only boundary.
Verify upgrade, immediate downgrade, and re-upgrade with unchanged accounts, credentials, and anonymous retained history in isolated fixtures.
These checks do not establish live compatibility.

## Requirements coverage and verification

The deferred checks for `US-0006-AC-01` through `US-0006-AC-12` are in [SDD 0014](0014-integration-test-policy.md#account-deletion).
The historical register's earlier test results do not establish the revised deletion guarantees.

### Existing verification evidence

[UsersServiceTests](../../tests/Unrolld.Business.Tests/Services/UsersServiceTests.cs) tests the old selected-field scrub and self-deletion refusal.
`DeleteAsync_ValidTarget_ScrubsPiiAndSetsDeletedAt` checks the deletion marker, null phone, and selected substituted Identity calls.
It does not verify complete PII removal, exact replacement values, real password removal, or security-stamp persistence.
Existing role-removal and refresh-revocation tests use EF InMemory and substituted `UserManager`.
Transaction warnings are ignored, so those tests cannot prove rollback or relational constraints.
[UsersControllerTests](../../tests/Unrolld.Api.Tests/Controllers/UsersControllerTests.cs) checks the Admin attribute and direct action forwarding.
Those tests do not prove the full HTTP authorization or authentication pipeline.
These historical baseline tests did not prove self-service deletion, complete unlinking, or concurrent access cutoff.
Current integration checks cover User/Moderator deletion and unchanged stored state after Admin denial.
Cross-account Admin coordination is outside the current runtime policy.

## Open questions and risks

- No deletion question remains open. The user approved this question-free document under REVIEW-01.
- The field/reference inventory and exact anonymous storage representation remain unfinished implementation design.
- Repeated-deletion detection must not preserve a former identity-to-resource bridge.
- Historical baseline deletion rejected self-service and permitted peer-Admin deletion; current policy rejects every Admin deletion.
- Admin self-deletion remains deferred. No shared Admin-availability runtime guarantee applies.
- The shared bound is two total whole-operation attempts; every conflicting account writer must still participate.
- Current deterministic replacement values preserve linkage and can collide with existing normalized names.
- Claims, login rows, Identity tokens, recovery material, and historic refresh rows need inventory-driven cleanup.
- Existing hard-delete cascades can erase ban history if used without relationship changes.
- Real Identity, PostgreSQL rollback, HTTP cutoff, and race guarantees remain unverified target behavior.
- Logs, backups, and embedded content remain separate scope limits, not promises of complete historical erasure.

## Implementation sequence

This sequence describes future dependencies, not authorization to implement them now.

1. Inventory every account field, credential store, copied identity value, and resource relationship.
2. Define compliant anonymous attribution and privacy-safe repeated-deletion detection.
3. Use two total whole-operation attempts and remove shared Admin-availability runtime coordination while Admin self-deletion is deferred.
4. Add participating account, role, auth, lockout, and recovery transitions to that protocol.
5. Define administrative and actor-derived self-service contracts without restoration.
6. Implement atomic cleanup, stamp revocation, resource preservation, and attribution rewriting after separate authorization.
7. Review migration safety, exact PRD binding, and final approval before release work.
