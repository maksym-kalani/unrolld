# User moderation — SDD 0008

- Feature: `user-moderation`
- Status: Approved baseline and account ID revisions; logging revision in draft.
- Approved visible account ID revision: Draft Git blob `4163ffa13b86a768cccb6aeb446c72f4d08d74b8`, approved by the user.
- Approved internal account ID revision: Draft Git blob `46e79d67f8cf802ffcbc0406f03b1780e5a81087`, approved by the user.
- Approved baseline: Draft Git blob `78dd014a49ef116906cedd06975bfba2d27a5e6a`, approved by the user under REVIEW-01.
- PRD: [User moderation PRD](../prd/0007-user-moderation.md)
- PRD source revision: Current PRD Git blob `4197c323d8b1b003e6eaa3af642d6598a392b4b2`.
- Codebase inspected at: `4e76979` (baseline), `a5ae178` (internal account IDs).
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [Account access](0002-account-access.md); [Role administration](0003-role-administration.md); [Shared list queries](0009-shared-list-queries.md); [API infrastructure](0010-api-infrastructure.md); [User discovery](0006-user-discovery.md); [User deletion](0007-user-deletion.md).

## Context and constraints

This document defines the confirmed target for ban, lift, expiry, access effects, and history.
[MOD-01 through MOD-06](../specification-review.md#moderation) replace the earlier open moderation questions.
The current approved account revision selects ordinary single-attempt transactions. TECH-07 and TECH-08 retain list and time behavior.
[PRD 0006, rules 12–14](../prd/0006-user-deletion.md#business-rules) govern internal participant references and visible attribution.
The user approved this question-free document under REVIEW-01. No implementation, migration, test changes, or real email delivery is authorized here.

### Current-code evidence

[BansController](../../src/Unrolld.Api/Controllers/BansController.cs) protects all actions with `RequireModerator`.
[BansService](../../src/Unrolld.Business/Services/BansService.cs) checks current actor eligibility, role rank, and deleted targets.
Ban replacement closes the active entry, adds history, changes the security stamp, and revokes active refresh credentials atomically.
Moderation bans use ban rows, not Identity failed-password lockout. Lifting resets the counter without clearing independent lockout.
Both writes use one explicit ordinary transaction without automatic retries.
[UserBanConfiguration](../../src/Unrolld.Data/Configurations/UserBanConfiguration.cs) has a non-unique filtered lookup index, not a single-active-ban constraint.
[UserBanMapper](../../src/Unrolld.Business/Mappers/UserBanMapper.cs) returns participant IDs and usernames, including persisted replacements after deletion.
Deleted participants have empty email fields. Legacy absent participants remain absent in optional ID and username fields.
History filtering and [UserBan.IsActive](../../src/Unrolld.Data/Entities/UserBan.cs) can use different clock readings.
Those source facts do not establish the selected target's concurrency, privacy, or complete access cutoff.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Keep strict lower-rank write actions. | Current hierarchy remains unchanged; it is separate from cross-rank history access. | Existing `EnsureCanActOnAsync`; MOD-04. |
| Reject both actions for deleted accounts. | A lift must not clear deletion restrictions; a new temporary ban must not replace them. | MOD-01. |
| Replace the current active ban atomically. | Native conflicts fail without replay. Stronger account interleaving guarantees are deferred. | Current user-approved transactions-only revision. |
| Reject subsequent access after restriction commit. | Security-stamp revocation preserves the next-authentication boundary without cancelling running requests. | MOD-02; TECH-01. |
| Keep current participant details and stable IDs for non-deleted accounts. | Staff can attribute actions without retaining old-email snapshots. | MOD-04. |
| Keep participant IDs visible after deletion. | Staff can still filter by target and issuer without seeing former profile details. | PRD 0007, AC-13. |
| Keep correct-password-only ban feedback with throttling. | The password-correctness distinction is an accepted trade-off, not an authorization bypass. | MOD-05 and TECH-13. |
| Use non-snapshot lists and one evaluation time. | Stable ordering applies to unchanged data. PostgreSQL remains authoritative for provider-specific behavior. | TECH-07 and TECH-08. |

## Components and data

### Ban records and relationships

[UserBan](../../src/Unrolld.Data/Entities/UserBan.cs) currently stores these moderation fields.

| Field group | Current fields | Target use |
|---|---|---|
| Ban identity | `Id`. | Stable identifier of the ban, distinct from participant IDs. |
| Target | `UserId`, `User`. | Keep the target ID in storage and history after deletion. |
| Issuer | `BannedByUserId`, `BannedByUser`. | Keep the issuer ID in storage and history after deletion. |
| Restriction | `BannedAt`, `BannedUntil`, `Reason`. | Retained creation time, optional end, and reason. |
| Lift or replacement | `UnbannedAt`, `UnbannedByUserId`, `UnbanReason`. | Keep the action details and any lift actor ID in history after deletion. |

Reasons remain required for bans and optional for lifts, with a maximum of 500 characters.
No maximum ban duration is added.
Target, issuer, and lift-actor foreign keys are nullable and use `SetNull` on physical deletion.
[Account deletion](0007-user-deletion.md#deletion-inventory-and-invariants) updates `AppUser` in place. It triggers no foreign-key delete action.
This design does not select a new retention period or an immutable old-email snapshot.

### Coordinated ban creation and replacement

1. Resolve the authenticated actor, never a client-supplied actor field.
2. Reject self-banning and invalid ban details.
3. Begin one ordinary transaction.
4. Reload current actor roles, target roles, deletion state, and restriction state.
5. Require Moderator or Admin and a strictly lower-ranked non-deleted target.
6. Capture the operation's UTC evaluation time.
7. Require any temporary end time to be later than that time.
8. Close the active ban, when present, as replaced.
9. Record replacement time, actor, and `Superseded by new ban` reason.
10. Insert the new ban with a service-generated GUID.
11. Apply the ban restriction without overwriting independent restriction state.
12. Change the target security stamp and revoke all active refresh credentials.
13. Check every direct Identity write result.
14. Commit ban history, account state, and credential changes together.

Ordinary sequential replacement leaves one active ban. Multiple existing active rows cause safe conflict, not silent repair.
Native Identity conflicts roll back the complete operation. Stronger overlapping replacement and lift guarantees are deferred.
Selecting only the latest row is not a remedy for pre-existing duplicate active rows.
Existing duplicates require reviewed data repair before the invariant can be claimed.
No automatic history deletion or reason-text rewrite is approved by that repair requirement.

### Coordinated lifting and independent restrictions

Lifting uses the same actor/target rank and deleted-target checks within the shared account operation.
It requires an active ban at the operation's evaluation time.
A successful lift sets `UnbannedAt`, `UnbannedByUserId`, and optional `UnbanReason`.
It clears the ban-related lockout and resets the failed-access count.
It must not blindly clear an independently active failed-password lockout or deletion restriction.
Identity `LockoutEnd` stores failed-password lockout. Active ban rows store moderation restrictions. `DeletedAt` stores deletion.
Do not overwrite one restriction with another.
A lift recalculates effective access from all current restrictions.
It neither restores old sessions nor removes roles, passwords, or deletion status.
An expired-only history has no active ban to lift.
Lift metadata and related account writes commit together.

### Shared concurrency and atomicity

Use the [single-attempt account transaction contract](0002-account-access.md#account-concurrency-and-atomic-writes).
Transactions cover Identity operations, ban rows, refresh records, and related account state.
Check current actor and target authorization, deletion, ban, lockout, and bearer stamp in the operation.
Check direct Identity results. Native Identity concurrency results and EF exceptions fail safely without automatic replay.
Do not add custom account revisions, a coordinator, synthetic actor writes, locks, CAS, or Serializable isolation.
No original-proof capture or adoption across retries applies because there are no retries.
Stronger account interleaving and concurrent failed-password accounting remain deferred.
Ordinary legitimate failed-password counters and lockout writes commit before intentional authentication failure.
Catalog and review concurrency protections remain unchanged. Handwritten SQL is not approved.

Admin self-deletion is deferred and currently returns HTTP 403 for every Admin membership without persisted changes.
No cross-account working-Admin runtime guarantee applies while all Admin deletion is forbidden; remove shared `AdminAvailability` runtime state.
Moderation cannot target any Admin under the unchanged rank rules.
All writing use cases retain their ordinary atomic transaction boundaries.

TECH-15 requires atomic account, role, and credential changes in adjacent auth operations.
Replay handling must commit account-wide refresh revocation and a stamp change before returning authentication failure.
The failure response must not roll back that termination.
Post-commit cleanup failure must not withhold a successfully committed rotation response.
Registration role assignment and concurrent email uniqueness also require atomic, provider-verified handling.
These dependencies prevent partial auth state from bypassing moderation restrictions.

### Active status and natural expiry

The active-ban predicate remains:

```csharp
b.UnbannedAt == null && (b.BannedUntil == null || b.BannedUntil > evaluationTime)
```

Each list response captures one evaluation time for filtering and mapped status.
The response mapper receives that time or the evaluated status instead of calling `DateTime.UtcNow` again.
The end comparison is strict. Equality makes a temporary ban inactive.
Natural expiry does not create a lift actor, lift time, or scheduled history rewrite.
Expired history remains available.
Expiry recalculates access without clearing failed-password lockout or deletion.
Old credentials invalidated by the ban remain invalid after lift or expiry.
The current service relabels `BannedUntil` with `DateTimeKind.Utc`; it does not explicitly convert an offset.
Provider tests must verify accepted timestamp inputs and exact boundaries without claiming untested timezone normalization.

### Access invalidation and login feedback

After ban commit, subsequent login, refresh, and bearer authentication must fail while the ban applies.
The target changes the security stamp and revokes active refresh credentials atomically.
Authentication reads authoritative committed state; no lagging cache or replica may weaken the cutoff.
Bearer validation must reject missing/deleted accounts, active bans, and invalidated credentials under the shared auth design.
Login and refresh check current eligibility within their ordinary transactions.
Stronger overlapping issuance and restriction guarantees are deferred, including parallel same-refresh double use.
Requests already authenticated and executing are not cancelled.

The current [bearer event](../../src/Unrolld.Api/Auth/ProblemDetailsJwtBearerEvents.cs) requires `sub` and `stamp`, an existing account, and a matching security stamp.
It does not check deletion, active bans, or lockout directly.
Ban and deletion operations rotate the stamp, which rejects older bearer tokens.
[AuthContextExtensions](../../src/Unrolld.Business/Helpers/AuthContextExtensions.cs) checks deletion, active bans, and lockout for its business-operation callers.
These checks do not apply to every bearer-authenticated read.
A native lockout without a stamp change does not itself reject a catalog GET.
Current [AuthService](../../src/Unrolld.Business/Services/AuthService.cs) checks account eligibility before refresh mutation.
Direct bearer restriction checks remain target work. Stronger overlapping-writer guarantees remain deferred.

Login reveals ban reason and permanent or temporary end information only after correct password verification.
A wrong password receives generic invalid-credential feedback, with no ban details.
Correct-password feedback does not grant access. The accepted trade-off exposes password correctness during restriction.
[AuthService.LoginAsync](../../src/Unrolld.Business/Services/AuthService.cs) already follows this feedback pattern for locked accounts.
[RateLimitingExtensions](../../src/Unrolld.Api/Extensions/RateLimitingExtensions.cs) configures a fixed window of ten auth requests per minute per remote IP.
Its queue limit is zero. [AuthController](../../src/Unrolld.Api/Controllers/AuthController.cs) selects that policy.
[Program](../../src/Unrolld.Api/Program.cs) registers the limiter and adds its middleware.
This is verified configuration evidence, not proven complete HTTP enforcement or correct production proxy handling.
TECH-13 targets one API instance, trusted proxies, HTTPS, protected JWT keys, and durable DataProtection keys.

Password recovery request and completion remain unavailable for banned and deleted accounts.
A permitted successful reset clears failed-password lockout and its counter, not a moderation ban or deletion.
Recovery checks current eligibility once. Stronger ban/lift/recovery interleaving guarantees are deferred.
Role additions apply through new login or renewal; current access claims remain unchanged.
Do not introduce a role-assignment stamp rotation that changes that confirmed behavior.

### History mapping and deletion privacy

Staff history returns stable target, issuer, and lift-actor IDs with current details for non-deleted participants.
The current response includes issuer and lift-actor IDs.
No old-email snapshots are stored for attribution.
Check `DeletedAt` separately for the target, issuer, and lift actor when present.
Return the original ID for a deleted participant. Use the stored replacement in username fields. Do not return former profile details.
Do not treat an absent optional actor as a deleted account.
A deleted actor does not make the ban row disappear.
Ban identifiers, reasons, action times, and state remain available under existing history access rules.
Retained content is not inspected or changed for PII; reason text can therefore retain embedded personal information.

Match supplied IDs against the stored foreign keys before counting and selecting items. Do not exclude deleted participants.
[UserBanMapper](../../src/Unrolld.Business/Mappers/UserBanMapper.cs) uses each participant's current row and persisted replacement after deletion.

## Contracts and access control

### Endpoints and target hierarchy

| Endpoint | Target contract | Success |
|---|---|---|
| `POST /api/bans` | `BanUserRequest`; actor from authentication. | 204 after commit. |
| `POST /api/bans/unban` | `UnbanUserRequest`; actor from authentication. | 204 after commit. |
| `GET /api/bans` | `BanQueryRequest`; privacy-safe typed history response. | 200, `PagedResponse<UserBanResponse>` or its revised typed equivalent. |

`RequireModerator` permits Moderator and Admin on all three actions.
[AppRoles.RankOf](../../src/Unrolld.Business/Models/Auth/AppRoles.cs) uses the highest assigned role: Admin 3, Moderator 2, and User 1.
Current unknown-role or roleless targets fall back to rank 1; this does not grant those accounts endpoint access.
Ban and lift require actor rank greater than target rank.
Admin can target User or Moderator. Moderator can target User. Neither can target an Admin, equal rank, or themselves.
History reads have no target-rank restriction.
Deleted-target denial is independent of rank and applies to both write actions.
Future direct service callers must not bypass current actor authorization or coordinated target checks.

### Request validation

Ban requires `UserId` and a nonblank reason; lift requires `UserId`.
Ban and lift reasons retain their 500-character maximum and current no-trimming behavior.
A temporary end must be strictly later than the operation's evaluation time.
Mapped identifiers and text require storage-aligned lengths and NUL rejection before persistence.
History filter text and list controls require equivalent safe validation.
Invalid enum values are rejected explicitly; unknown directions cannot silently become ascending.
Direct service tests do not establish automatic DataAnnotations execution.
TECH-09 requires consistent validation at the appropriate boundary without changing accepted valid-input semantics.

### History query and order

| Input | Target behavior |
|---|---|
| `TargetUserId` | Exact target ID match, including deleted targets. Whitespace-only input does not filter. |
| `IssuerUserId` | Exact issuer ID match, including deleted issuers, not lift actors. Whitespace-only input does not filter. |
| `ActiveOnly` | Defaults to false. True applies the captured evaluation time; false includes every ban state. |

Filters combine with AND. No reason search, date range, lift-actor filter, or new deleted-account filter is added.
Sort fields remain `BannedAt` and `BannedUntil`, in either direction.
Default order uses `BannedAt` descending and stable `Id` ascending as tie-breaker.
Without `SortBy`, direction alone does not replace the default.
Sort names remain case-insensitive. PostgreSQL defines null-end and UUID ordering.
Search, spacing, and casing rules are not replaced with an assumed universal Unicode contract.
Page defaults remain 1 and 20, with page sizes 1–100 and overflow validation.
Beyond-range pages remain empty and retain applicable totals and page metadata.
Count and item reads need no shared snapshot; concurrent writes can alter totals, membership, and later pages.
Stable ordering is guaranteed for unchanged data, not frozen traversal.
One evaluation time prevents clock disagreement but does not freeze concurrent history writes.

### Failures

| Condition | Target HTTP result |
|---|---|
| Invalid mapped input, NUL, overlong field, invalid enum, or unsupported list controls | 400. |
| Self-ban, non-future end, or lift without an active ban | 400. |
| Missing actor, invalid bearer, or absent authentication | 401. |
| Endpoint role denial or equal/higher target rank, including self-unban | 403. |
| Missing target account | 404. |
| Deleted target or native concurrency conflict | 409 without partial changes or automatic retry. |
| Unexpected failure | 500 without internal details. |

An existing active ban is replaced, not rejected merely because it exists.
TECH-10 requires one explicit Problem Details contract with `traceId` across these errors, validation, authentication, and HTTP 429.
Expected write and Identity conflicts must not disclose constraint names or raw internal errors.
[API infrastructure](0010-api-infrastructure.md#request-logging) defines the Production formatter and its limits under TECH-11.
Administrative audit stays separate from HTTP logs.

## Migration and rollout

This documentation task performs no data repair, migration, or application rollout.
The existing active lookup index is filtered by `UnbannedAt IS NULL` and is not unique.
Naturally expired rows can also satisfy that filter; it is not an active-at-current-time uniqueness rule.
Ordinary transactions and native Identity checks do not establish every stronger account interleaving invariant. Those guarantees remain deferred.
Any additional constraint needs a compatible state representation; a clock-dependent index is not selected here.
Review pre-existing duplicate active rows before rollout without silently discarding history.
Verify that account deletion keeps existing ban references and that history queries protect deleted participants.
Use startup migrations under TECH-14, without rewriting deployed migration history.

## Requirements coverage and verification

The deferred checks for `US-0007-AC-01` through `US-0007-AC-15` are in [SDD 0014](0014-integration-test-policy.md#moderation).
The register's earlier test results do not establish the revised moderation guarantees.

### Existing verification evidence

[BansServiceTests](../../tests/Unrolld.Business.Tests/Services/BansServiceTests.cs) checks invalid input, missing targets, self-bans, past deadlines, and rank denial.
Examples include `BanUserAsync_OnSelfBan_RejectsBeforeLookup` and `UnbanUserAsync_OnInvalidText_RejectsBeforeIdentity`.
These unit tests do not execute successful replacement, lift, active filtering, or pagination.
[ModerationTests](../../tests/Unrolld.IntegrationTests/Moderation/ModerationTests.cs) defines these HTTP and PostgreSQL checks:

- `Ban_OnExistingBan_ClosesPredecessorAndRetainsReplacementAttribution` checks sequential replacement.
- `Ban_OnPermanentOrTemporaryRestriction_PersistsAndCutsOffCredentialsUntilLift` checks access cutoff, password-gated feedback, and lift.
- `Unban_OnCommitFailure_RollsBackLiftAndIdentityCounterWrites` checks rollback.
- `Ban_OnNaturalExpiry_AllowsNewLoginWithoutRevivingOldCredentialsOrWritingLift` checks expiry.

[AccountRestrictionTests](../../tests/Unrolld.IntegrationTests/Moderation/AccountRestrictionTests.cs) defines `BanAndLift_OnIndependentFailedPasswordLockout_PreservesItsEnd`.
[HistoryTests](../../tests/Unrolld.IntegrationTests/Moderation/HistoryTests.cs) defines `Query_OnHistoryFilters_CombinesExactTargetIssuerAndActiveState` for target, issuer, and active filters.
Stronger concurrent single-active-ban guarantees remain deferred.
[AuthServiceTests](../../tests/Unrolld.Business.Tests/Services/AuthServiceTests.cs) defines `LoginAsync_OnLockoutWithoutPasswordProof_HidesLockout` with substituted Identity dependencies.
[BansControllerTests](../../tests/Unrolld.Api.Tests/Controllers/BansControllerTests.cs) calls actions directly and checks forwarding and results.
Current service unit tests mock their dependencies without running infrastructure.
They do not prove PostgreSQL rollback, constraints, real stamp persistence, HTTP authentication, or limiter enforcement.
Verify unchanged participant IDs in storage and responses. Check matching history and totals after deletion.

## Open questions and risks

- No moderation question remains open. The user approved this question-free document under REVIEW-01.
- Actor IDs, deleted-participant mapping, and one-time response evaluation need separate coverage.
- Stronger account-write interleaving guarantees and automatic retries are deferred.
- Independent lockout, ban, and deletion state cannot safely depend on blind replacement of one Identity lockout field.
- Existing duplicate active bans require reviewed repair before the target invariant can be claimed.
- Existing legacy deleted rows can still require operational cleanup. This operation does not inspect live data.
- Current refresh checks independent restrictions. Stronger issuance/revocation interleaving guarantees remain deferred.
- Limiter configuration exists; complete HTTP enforcement and trusted proxy behavior remain unproven.
- PostgreSQL timestamp, null, Unicode, UUID, rollback, and concurrent-request behavior remain planned verification.
- Appeals, broader conduct policy, and log/backup retention remain separate work without invented requirements.

## Implementation sequence

This sequence describes future dependencies, not implementation authorization.

1. Use ordinary single-attempt account transactions and preserve independent restriction checks.
2. Review duplicate active records and deletion-safe participant relationships.
3. Add coordinated actor/rank/deletion checks to ban and lift actions.
4. Implement atomic ban replacement, stamp revocation, and refresh revocation after separate authorization.
5. Implement lifting and expiry without clearing independent restrictions or restoring old sessions.
6. Return retained participant IDs and verify target and issuer filters after deletion.
7. Apply one evaluation time, retained list semantics, safe validation, and shared errors.
8. Recheck the exact approved PRD binding before release work.
