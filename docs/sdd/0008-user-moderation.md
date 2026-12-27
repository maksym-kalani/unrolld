# User moderation — SDD 0008

- Feature: `user-moderation`
- Status: Approved baseline and account ID revisions; logging revision in draft.
- Approved visible account ID revision: Draft Git blob `4163ffa13b86a768cccb6aeb446c72f4d08d74b8`, approved by the user.
- Approved internal account ID revision: Draft Git blob `46e79d67f8cf802ffcbc0406f03b1780e5a81087`, approved by the user.
- Approved baseline: Draft Git blob `78dd014a49ef116906cedd06975bfba2d27a5e6a`, approved by the user under REVIEW-01.
- PRD: [User moderation PRD](../prd/0007-user-moderation.md)
- PRD source revision: Approved PRD Git blob `54e4c25994a80b741b40a4562b489cf6f714dc8c`.
- Codebase inspected at: `4e76979` (baseline), `a5ae178` (internal account IDs).
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [Account access](0002-account-access.md); [Role administration](0003-role-administration.md); [Shared list queries](0009-shared-list-queries.md); [API infrastructure](0010-api-infrastructure.md); [User discovery](0006-user-discovery.md); [User deletion](0007-user-deletion.md).

## Context and constraints

This document defines the confirmed target for ban, lift, expiry, access effects, and history.
[MOD-01 through MOD-06](../specification-review.md#moderation) replace the earlier open moderation questions.
TECH-04 selects EF optimistic concurrency; TECH-07 and TECH-08 define list and time behavior.
[PRD 0006, rules 12–14](../prd/0006-user-deletion.md#business-rules) govern internal participant references and visible attribution.
The user approved this question-free document under REVIEW-01. No implementation, migration, test changes, or real email delivery is authorized here.

### Current-code evidence

[BansController](../../src/Unrolld.Api/Controllers/BansController.cs) protects all actions with `RequireModerator`.
[BansService](../../src/Unrolld.Business/Services/BansService.cs) checks lower-rank targets for ban and lift, but does not reject deleted targets.
Ban creation closes the latest active entry, inserts another entry, sets Identity lockout, changes the stamp, and revokes active refresh credentials.
Lifting closes the latest active entry, clears Identity lockout, and resets the failed-access count.
Transactions exist, but no shared account-write protocol orders all conflicting operations.
[UserBanConfiguration](../../src/Unrolld.Data/Configurations/UserBanConfiguration.cs) has a non-unique filtered lookup index, not a single-active-ban constraint.
[UserBanMapper](../../src/Unrolld.Business/Mappers/UserBanMapper.cs) displays current emails and omits issuer and lift-actor IDs.
History filtering and [UserBan.IsActive](../../src/Unrolld.Data/Entities/UserBan.cs) can use different clock readings.
Those source facts do not establish the selected target's concurrency, privacy, or complete access cutoff.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Keep strict lower-rank write actions. | Current hierarchy remains unchanged; it is separate from cross-rank history access. | Existing `EnsureCanActOnAsync`; MOD-04. |
| Reject both actions for deleted accounts. | A lift must not clear deletion restrictions; a new temporary ban must not replace them. | MOD-01. |
| Order account transitions and keep at most one active ban. | Transactions alone cannot prevent concurrent insertions or stale target checks. | MOD-03 and TECH-04. |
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
The current hard-delete target relationship cascades to bans; actor relationships use `SetNull`.
[Account deletion](0007-user-deletion.md#deletion-inventory-and-invariants) updates `User` in place. It does not trigger either action.
This design does not select a new retention period or an immutable old-email snapshot.

### Coordinated ban creation and replacement

1. Resolve the authenticated actor, never a client-supplied actor field.
2. Reject self-banning and invalid ban details.
3. Begin the shared coordinated account operation.
4. Reload current actor roles, target roles, deletion state, and restriction state.
5. Require Moderator or Admin and a strictly lower-ranked non-deleted target.
6. Capture the operation's UTC evaluation time.
7. Require any temporary end time to be later than that time.
8. Close the active ban, when present, as replaced.
9. Record replacement time, actor, and `Superseded by new ban` reason.
10. Insert the new ban with a service-generated GUID.
11. Apply the ban restriction without overwriting independent restriction state.
12. Change the target security stamp and revoke all active refresh credentials.
13. Advance the shared account concurrency state.
14. Commit ban history, account state, and credential changes together.

At most one moderation ban is active for a target after any committed operation.
Concurrent replacements must each observe a valid predecessor or receive the shared defined conflict result.
Selecting only the latest row is not a remedy for pre-existing duplicate active rows.
Existing duplicates require reviewed data repair before the invariant can be claimed.
No automatic history deletion or reason-text rewrite is approved by that repair requirement.

### Coordinated lifting and independent restrictions

Lifting uses the same actor/target rank and deleted-target checks within the shared account operation.
It requires an active ban at the operation's evaluation time.
A successful lift sets `UnbannedAt`, `UnbannedByUserId`, and optional `UnbanReason`.
It clears the ban-related lockout and resets the failed-access count.
It must not blindly clear an independently active failed-password lockout or deletion restriction.
Lockout, moderation ban, and deletion require distinct authoritative state, even if Identity stores effective lockout in one field.
The exact additional state inventory must be defined before implementation; one overwritten `LockoutEnd` cannot represent every independent restriction safely.
A lift recalculates effective access from all current restrictions.
It neither restores old sessions nor removes roles, passwords, or deletion status.
An expired-only history has no active ban to lift.
Lift metadata and related account writes commit together.

### Shared concurrency and atomicity

All conflicting writers use the [account-access concurrency protocol](0002-account-access.md#account-concurrency-and-atomic-writes).
[SDD 0007](0007-user-deletion.md#shared-account-write-coordination) adds deletion and cross-account working-Admin obligations.
Each writer must check and advance that state, including a ban operation that only adds history.
The concurrency version is not the security stamp; changing one does not automatically change the other.
Authorization checks must include current actor and target state and repeat after a conflict.
Transactions cover Identity operations, ban rows, refresh records, and all related account state.
Handwritten SQL is not approved.

Identity concurrency results and EF concurrency exceptions enter the same retry discipline.
On an optimistic conflict, roll back the whole attempt and reload current state.
Retry only through the shared finite attempt bound, which must be fixed and tested before implementation acceptance.
An exhausted retry returns 409 without internal details or partial writes.
A reloaded permanent denial returns the applicable error rather than retrying indefinitely.
The protocol covers ban, lift, deletion, role additions, login issuance, refresh rotation, logout, replay, and password operations.
Failed-password counters, lockout transitions, and recovery eligibility also participate.
Independent restriction checks remain mandatory after each retry.
A retry cannot convert revoked proof into fresh authorization.
Failed-password counters commit before authentication failure; rollback must not erase counted attempts.

Relevant Admin-availability changes also participate in shared cross-account coordination under SDD 0007.
Separate per-target versions cannot protect concurrent Admin self-deletions on different accounts.
Moderation cannot target any Admin under the unchanged rank rules.
The shared protocol still must account for role and authentication changes affecting working-Admin eligibility.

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
Convert `BannedUntil` with an explicit offset to the same instant in UTC. Continue to interpret a value without an offset as UTC.
Use the UTC instant for the future-time check, the ban record, and the Identity lockout deadline. The instance time zone does not define this deadline.

### Access invalidation and login feedback

After ban commit, subsequent login, refresh, and bearer authentication must fail while the ban applies.
The target changes the security stamp and revokes active refresh credentials atomically.
Authentication reads authoritative committed state; no lagging cache or replica may weaken the cutoff.
Bearer validation must reject missing/deleted accounts, active bans, and invalidated credentials under the shared auth design.
Login and refresh must recheck current eligibility inside the shared protocol before issuance commits.
Concurrent refresh cannot restore usable access after restriction completion.
Requests already authenticated and executing are not cancelled.

The current [bearer event](../../src/Unrolld.Api/Auth/ProblemDetailsJwtBearerEvents.cs) compares the stored security stamp with the token stamp.
It does not independently read deletion or active-ban state.
Current [AuthService](../../src/Unrolld.Business/Services/AuthService.cs), `RefreshTokenAsync`, checks token state without an independent current account-restriction gate.
The target requires the additional coordinated checks; existing stamp-call assertions do not prove complete cutoff.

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
Ban/lift races with recovery must recheck eligibility before commit.
Role additions apply through new login or renewal; current access claims remain unchanged.
Concurrency participation must not introduce a new role-assignment stamp rotation that changes that confirmed behavior.

### History mapping and deletion privacy

Staff history returns stable target, issuer, and lift-actor IDs with current details for non-deleted participants.
The target must add actor IDs that the current response omits.
No old-email snapshots are stored for attribution.
Check `DeletedAt` separately for the target, issuer, and lift actor when present.
Return the original ID for a deleted participant. Use the stored replacement in username fields. Do not return former profile details.
Do not treat an absent optional actor as a deleted account.
A deleted actor does not make the ban row disappear.
Ban identifiers, reasons, action times, and state remain available under existing history access rules.
Retained content is not inspected or changed for PII; reason text can therefore retain embedded personal information.

Match supplied IDs against the stored foreign keys before counting and selecting items. Do not exclude deleted participants.
[UserBanMapper](../../src/Unrolld.Business/Mappers/UserBanMapper.cs) currently exposes target ID and current emails without this privacy contract.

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
| `UserId` | Exact target ID match, including deleted targets. Whitespace-only input does not filter. |
| `BannedByUserId` | Exact issuer ID match, including deleted issuers, not lift actors. Whitespace-only input does not filter. |
| `ActiveOnly` | Defaults to false. True applies the captured evaluation time; false includes every ban state. |

Filters combine with AND. The former `TargetUserId` and `IssuerUserId` query keys have no aliases. Normal binding ignores them as unknown keys.
No reason search, date range, lift-actor filter, or new deleted-account filter is added.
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
| Deleted target or exhausted optimistic conflict | 409 without partial changes. |
| Unexpected failure | 500 without internal details. |

An existing active ban is replaced, not rejected merely because it exists.
TECH-10 requires one explicit Problem Details contract with `traceId` across these errors, validation, authentication, and HTTP 429.
Expected write and Identity conflicts must not disclose constraint names or raw internal errors.
[API infrastructure](0010-api-infrastructure.md#request-logging) defines the Production formatter and its limits under TECH-11.
Administrative audit stays separate from HTTP logs.

## Migration and rollout

This documentation task performs no data repair, migration, or application rollout.
The ban expiry correction does not change existing ban records or lockout deadlines.
The existing active lookup index is filtered by `UnbannedAt IS NULL` and is not unique.
Naturally expired rows can also satisfy that filter; it is not an active-at-current-time uniqueness rule.
The selected invariant relies on complete shared write participation and verified provider behavior, not the existing index.
Any additional constraint needs a compatible state representation; a clock-dependent index is not selected here.
Review pre-existing duplicate active rows before rollout without silently discarding history.
Verify that account deletion keeps existing ban references and that history queries protect deleted participants.
Use startup migrations under TECH-14, without rewriting deployed migration history.

## Requirements coverage and verification

The deferred checks for `US-0007-AC-01` through `US-0007-AC-15` are in [SDD 0014](0014-integration-test-policy.md#moderation).
The register's earlier test results do not establish the revised moderation guarantees.
[Moderation tests](../../tests/Unrolld.IntegrationTests/Moderation/ModerationTests.cs) check that the ban and lockout deadlines match for inputs with and without an offset.
Run the offset check with a non-UTC process time zone to detect incorrect relabeling.

### Existing verification evidence

[BansServiceTests](../../tests/Unrolld.Business.Tests/Services/BansServiceTests.cs) contains current sequential ban, replacement, lift, active-filter, and pagination definitions.
Examples include `BanUserAsync_WhenActiveBanExists_ClosesPriorBanAsSuperseded_InsertsNewRow` and `UnbanUserAsync_OnSuccess_SetsUnbannedAt_ClearsLockout_ResetsFailedCount`.
Those definitions do not prove concurrent single-active-ban enforcement or independent-restriction preservation.
[AuthServiceTests](../../tests/Unrolld.Business.Tests/Services/AuthServiceTests.cs) contains correct-password permanent/temporary feedback and wrong-password generic-failure definitions.
Its expired-ban login definition substitutes successful Identity sign-in rather than exercising real lockout expiry.
[BansControllerTests](../../tests/Unrolld.Api.Tests/Controllers/BansControllerTests.cs) calls actions directly and checks forwarding and results.
Service tests use EF InMemory, substituted Identity services, and ignored transaction warnings.
They do not prove PostgreSQL rollback, constraints, real stamp persistence, HTTP authentication, or limiter enforcement.
Verify unchanged participant IDs in storage and responses. Check matching history and totals after deletion.

## Open questions and risks

- No moderation question remains open. The user approved this question-free document under REVIEW-01.
- Deleted-target checks, actor IDs, deleted-participant mapping, and one-time response evaluation remain implementation gaps.
- Shared writer participation and its finite retry bound need implementation detail and provider verification.
- Independent lockout, ban, and deletion state cannot safely depend on blind replacement of one Identity lockout field.
- Existing duplicate active bans require reviewed repair before the target invariant can be claimed.
- The current response can expose ID-derived replacement email addresses. It lacks issuer and lift actor IDs.
- Current refresh has no independent restriction gate, and issuance/revocation races remain unverified.
- Limiter configuration exists; complete HTTP enforcement and trusted proxy behavior remain unproven.
- PostgreSQL timestamp, null, Unicode, UUID, rollback, and concurrent-request behavior remain planned verification.
- Appeals, broader conduct policy, and log/backup retention remain separate work without invented requirements.

## Implementation sequence

This sequence describes future dependencies, not implementation authorization.

1. Complete shared account-write coordination and independent restriction-state design with the auth and deletion stories.
2. Review duplicate active records and deletion-safe participant relationships.
3. Add coordinated actor/rank/deletion checks to ban and lift actions.
4. Implement atomic ban replacement, stamp revocation, and refresh revocation after separate authorization.
5. Implement lifting and expiry without clearing independent restrictions or restoring old sessions.
6. Return retained participant IDs and verify target and issuer filters after deletion.
7. Apply one evaluation time, retained list semantics, safe validation, and shared errors.
8. Recheck the exact approved PRD binding before release work.
