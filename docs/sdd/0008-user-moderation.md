# User moderation — SDD 0008

- Feature: `user-moderation`
- Status: Approved baseline and account ID revisions; independent restriction revision follows the approved task #42 decisions. Logging revision remains in draft.
- Approved visible account ID revision: Draft Git blob `4163ffa13b86a768cccb6aeb446c72f4d08d74b8`, approved by the user.
- Approved internal account ID revision: Draft Git blob `46e79d67f8cf802ffcbc0406f03b1780e5a81087`, approved by the user.
- Approved baseline: Draft Git blob `78dd014a49ef116906cedd06975bfba2d27a5e6a`, approved by the user under REVIEW-01.
- PRD: [User moderation PRD](../prd/0007-user-moderation.md)
- PRD source revision: Approved PRD Git blob `54e4c25994a80b741b40a4562b489cf6f714dc8c`.
- Codebase inspected at: `4e76979` (baseline), `a5ae178` (internal account IDs).
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [Account access](0002-account-access.md); [Role administration](0003-role-administration.md); [Shared list queries](0009-shared-list-queries.md); [API infrastructure](0010-api-infrastructure.md); [User discovery](0006-user-discovery.md); [User deletion](0007-user-deletion.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

This document defines the confirmed target for ban, lift, expiry, access effects, and history.
[MOD-01 through MOD-06](../specification-review.md#moderation) replace the earlier open moderation questions.
The approved task #42 decisions select ordinary single-attempt moderation transactions and defer stronger cross-request ordering and retries. They replace the earlier TECH-04 coordination requirement for this change.
TECH-07 and TECH-08 define list and time behavior; task #43 owns history output and response-time changes.
[PRD 0006, rules 12–14](../prd/0006-user-deletion.md#business-rules) govern internal participant references and visible attribution.
The user approved the baseline under REVIEW-01. Task #42 authorizes the independent restriction change and synthetic HTTP-store tests. No real-data repair is authorized.

### Current-code evidence

[BansController](../../src/Unrolld.Api/Controllers/BansController.cs) protects all actions with `RequireModerator`.
[BansService](../../src/Unrolld.Business/Services/BansService.cs) checks staff authority, strict target rank, and deletion for ban and lift.
Ban creation closes one active entry, inserts another entry, changes the stamp, and revokes active refresh credentials.
Lifting closes one active entry and resets the failed-access count. Neither action writes Identity lockout state.
Both actions refuse multiple active entries without changes. Existing transactions remain single-attempt operations.
[UserBanConfiguration](../../src/Unrolld.Data/Configurations/UserBanConfiguration.cs) has a non-unique filtered lookup index, not a single-active-ban constraint.
[UserBanMapper](../../src/Unrolld.Business/Mappers/UserBanMapper.cs) returns stored participant IDs and current usernames.
It omits each deleted participant's email. History filtering and mapping use one UTC time from `TimeProvider`.
These source facts do not establish stronger cross-request ordering.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Keep strict lower-rank write actions. | Current hierarchy remains unchanged; it is separate from cross-rank history access. | Existing `EnsureCanActOnAsync`; MOD-04. |
| Reject both actions for deleted accounts. | A lift must not clear deletion restrictions; a new temporary ban must not replace them. | MOD-01. |
| Keep at most one active ban for sequential actions; refuse legacy multiple active rows. | Single-attempt transactions do not order concurrent requests. No automatic repair is approved. | Approved task #42 decisions replace the earlier MOD-03 and TECH-04 coordination scope. |
| Use ban history for moderation and native Identity state for failed-password lockout. | A moderation write must not replace another restriction's deadline. No extra column is required. | Approved task #42 independent restriction decisions. |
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

### Ban creation and replacement

1. Resolve the authenticated actor, never a client-supplied actor field.
2. Reject self-banning and invalid ban details.
3. Capture the operation's UTC evaluation time and validate any temporary end against it.
4. Resolve actor and target accounts and their stored roles.
5. Require Moderator or Admin and a strictly lower-ranked non-deleted target.
6. Begin one ordinary transaction on the scoped `AppDbContext` shared with Identity.
7. Use `UserBanQueryExtensions.ActiveForUser` and read at most two active rows.
8. If two rows exist, return a safe 409 before any mutation.
9. Close the single active ban, when present, as replaced.
10. Record replacement time, actor, and `Superseded by new ban.` reason.
11. Insert the new ban with a database-generated `bigint` identity key.
12. Leave `LockoutEnabled`, `LockoutEnd`, and `AccessFailedCount` unchanged.
13. Check the Identity security-stamp result and revoke active refresh credentials with `RefreshTokenHelper`.
14. Commit ban history, stamp, and credential writes together.

New sequential flows leave at most one active moderation ban for a target.
This change does not guarantee single-active behavior for concurrent requests.
Selecting only the latest row is not a remedy for pre-existing multiple active rows.
Both writes refuse that state with `ConflictException` and a safe moderation message, without changes.
Existing multiple active rows require a separate reviewed data assessment and repair decision.
No automatic history deletion, backfill, or reason-text rewrite is approved.

### Lifting and independent restrictions

Lifting uses the same actor/staff, strict rank, and deleted-target checks.
Within one ordinary transaction, it reads at most two active rows at the operation's evaluation time.
Multiple active rows cause 409 without changes. No active row retains the existing 400 feedback.
A successful lift sets `UnbannedAt`, `UnbannedByUserId`, and optional `UnbanReason`.
It checks `ResetAccessFailedCountAsync` and commits the counter and history together.
It leaves `LockoutEnabled` and `LockoutEnd` unchanged, even if a failed-password lockout is still active.
Ban history is the moderation authority. Native Identity lockout state is independent failed-password state.
`DeletedAt` remains the deletion authority. Both moderation writes reject deleted targets with the existing `UserAlreadyDeleted` conflict.
A lift neither restores old sessions nor removes roles, passwords, or deletion status.
An expired-only history has no active ban to lift.

### Transactions and atomicity

Keep the existing ordinary single-attempt transactions on the Identity EF context.
Ban history, replacement metadata, stamp changes, and refresh revocation commit together.
Lift metadata and the failed-access counter reset commit together.
Check every direct Identity write result. A failed write or commit leaves no partial operation.
Do not add shared coordinators, account write versions, automatic retries, custom stores, or handwritten SQL.
Stronger cross-request ordering, including ban/ban and ban/lift races, remains deferred.
The adjacent auth, recovery, and [deletion](0007-user-deletion.md#shared-account-write-coordination) operations keep their own documented boundaries.
Moderation cannot target any Admin under the unchanged rank rules.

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
Use the UTC instant for the future-time check and ban record. Do not copy it to Identity lockout state. The instance time zone does not define this deadline.

### Access invalidation and login feedback

After ban commit, subsequent login, refresh, and bearer authentication must fail while the ban applies.
The target changes the security stamp and revokes active refresh credentials atomically.
Authentication reads authoritative committed state; no lagging cache or replica may weaken the cutoff.
Bearer validation must reject missing/deleted accounts, active bans, and invalidated credentials under the shared auth design.
Login, refresh, and bearer use their existing independent active-ban and deleted-account gates.
Stronger ordering between issuance and a concurrent moderation write remains deferred.
Requests already authenticated and executing are not cancelled.

The current [bearer event](../../src/Unrolld.Api/Auth/ProblemDetailsJwtBearerEvents.cs) compares the stored security stamp and checks deletion and active bans.
Current [AuthService](../../src/Unrolld.Business/Services/AuthService.cs) checks deletion and active bans in login and refresh, independently of Identity lockout.
Reuse these gates without changing their feedback or limiter. Do not add a second moderation deadline.

Login reveals ban reason and permanent or temporary end information only after correct password verification.
A wrong password receives generic invalid-credential feedback, with no ban details.
Correct-password feedback does not grant access. The accepted trade-off exposes password correctness during restriction.
[AuthService.LoginAsync](../../src/Unrolld.Business/Services/AuthService.cs) already follows this feedback pattern for active bans, independently of Identity lockout.
[RateLimitingExtensions](../../src/Unrolld.Api/Extensions/RateLimitingExtensions.cs) configures a fixed window of ten auth requests per minute per remote IP.
Its queue limit is zero. [AuthController](../../src/Unrolld.Api/Controllers/AuthController.cs) selects that policy.
[Program](../../src/Unrolld.Api/Program.cs) registers the limiter and adds its middleware.
This is verified configuration evidence, not proven complete HTTP enforcement or correct production proxy handling.
TECH-13 targets one API instance, trusted proxies, HTTPS, protected JWT keys, and durable DataProtection keys.

Password recovery request and completion remain unavailable for banned and deleted accounts.
A permitted successful reset clears failed-password lockout and its counter, not a moderation ban or deletion.
Recovery and its interaction with restrictions remain separate work under task #38.
Role additions apply through new login or renewal; current access claims remain unchanged.
This change does not alter role-assignment stamp behavior.

### History mapping and deletion privacy

Staff history returns stable target, issuer, and lift-actor IDs with current details for non-deleted participants.
`UserId`, `BannedByUserId`, and `UnbannedByUserId` come from the stored foreign keys.
`UserName`, `BannedByUserName`, and `UnbannedByUserName` come from the current accounts.
`UserEmail` is empty for a deleted target. `BannedByEmail` and `UnbannedByEmail` are null for deleted actors.
Optional actor IDs and details remain null when no actor is stored.
No old-email snapshots are stored for attribution.
Check `DeletedAt` separately for the target, issuer, and lift actor when present.
Return the original ID for a deleted participant. Use the stored replacement in username fields. Do not return former profile details.
Do not treat an absent optional actor as a deleted account.
A deleted actor does not make the ban row disappear.
Ban identifiers, reasons, action times, and state remain available under existing history access rules.
Retained content is not inspected or changed for PII; reason text can therefore retain embedded personal information.

Match supplied IDs against the stored foreign keys before counting and selecting items. Do not exclude deleted participants.
[UserBanMapper](../../src/Unrolld.Business/Mappers/UserBanMapper.cs) applies this contract to each participant.
`BansService.QueryAsync` captures one UTC time before history reads and passes it to the filter and mapper.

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
Direct service callers must pass the same current actor/staff, strict rank, and deleted-target checks.

### Request validation

Ban requires `UserId` and a nonblank reason; lift requires `UserId`.
Ban and lift reasons retain their 500-character maximum and current no-trimming behavior.
A temporary end must be strictly later than the operation's evaluation time.
Identifiers require positive numeric values before persistence. Mapped text requires storage-aligned lengths and NUL rejection.
History identifiers and list controls require equivalent safe validation.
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
Sort names remain case-insensitive. PostgreSQL defines null-end and numeric ID ordering.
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
| Deleted target or multiple active ban rows | 409 without changes. |
| Unexpected failure | 500 without internal details. |

An existing active ban is replaced, not rejected merely because it exists.
TECH-10 requires one explicit Problem Details contract with `traceId` across these errors, validation, authentication, and HTTP 429.
Expected write and Identity conflicts must not disclose constraint names or raw internal errors.
[API infrastructure](0010-api-infrastructure.md#request-logging) defines the Production formatter and its limits under TECH-11.
Administrative audit stays separate from HTTP logs.

## Migration and rollout

No schema migration or automatic data repair is required or authorized.
New moderation writes do not change existing Identity lockout deadlines.
The existing active lookup index is filtered by `UnbannedAt IS NULL` and is not unique.
Naturally expired rows can also satisfy that filter. Do not make it unique or add a wall-clock uniqueness index.
Sequential application behavior, not this index, supplies the new-flow single-active invariant.

Before release, complete a separate authorized data assessment of existing moderation and lockout state.
Earlier moderation writes stored ban deadlines in `LockoutEnd` and could overwrite independent failed-password deadlines.
A retained deadline does not identify its cause. Ban history cannot recover an overwritten independent deadline.
Do not infer a deadline, clear a suspected legacy ban deadline, or backfill guessed historical values.
Leave all real data unchanged until an explicit legacy-data decision is approved.
Assess pre-existing multiple active rows separately. Both moderation writes fail safe until reviewed remediation.
This prerequisite is not a repair script or permission to inspect or mutate a deployed database.

## Requirements coverage and verification

The deferred checks for `US-0007-AC-01` through `US-0007-AC-15` are in [SDD 0014](0014-integration-test-policy.md#moderation).
The register's earlier test results do not establish the revised moderation guarantees.
[Moderation tests](../../tests/Unrolld.IntegrationTests/Moderation/ModerationTests.cs) check UTC ban deadlines and unchanged independent lockout for inputs with and without an offset.
They also check ban/replacement/lift storage, sequential single-active behavior, legacy multiple-active refusal, deleted-target refusal, rollback, and natural expiry.
Run the offset check with a non-UTC process time zone to detect incorrect relabeling.

### Existing verification evidence

[BansServiceTests](../../tests/Unrolld.Business.Tests/Services/BansServiceTests.cs) checks validation order, missing targets, self-ban, past deadlines, and equal-rank denial.
It uses substituted Identity services and a substituted context.
[AuthServiceTests](../../tests/Unrolld.Business.Tests/Services/AuthServiceTests.cs) checks generic lockout feedback without password proof.
[BansControllerTests](../../tests/Unrolld.Api.Tests/Controllers/BansControllerTests.cs) calls actions directly and checks forwarding and results.
[Moderation integration tests](../../tests/Unrolld.IntegrationTests/Moderation/) check restrictions, replacement, history, rollback, persisted credentials, and expiry.
These cases do not prove stronger cross-request ordering or the separate history response requirements.
Verify unchanged participant IDs in storage and responses. Check matching history and totals after deletion.

## Open questions and risks

- No moderation question remains open. The user approved this question-free document under REVIEW-01.
- Stronger cross-request ordering remains deferred; sequential tests do not prove concurrent single-active behavior.
- Legacy conflated lockout deadlines require a release/data assessment. Their original causes cannot be guessed.
- Existing multiple active bans require separate reviewed remediation. Ban and lift requests leave these records unchanged.
- History uses stored replacement usernames. Account cleanup and replacement-name generation remain separate work.
- Login, refresh, and bearer have independent active-ban gates. Issuance/revocation races remain unverified.
- Limiter configuration exists; complete HTTP enforcement and trusted proxy behavior remain unproven.
- PostgreSQL timestamp, null, Unicode, numeric ID, rollback, and concurrent-request behavior remain planned verification.
- Appeals, broader conduct policy, and log/backup retention remain separate work without invented requirements.

## Implementation sequence

1. Capture a failing real HTTP-store regression for independent failed-password lockout.
2. Keep ban history authoritative and remove moderation writes to Identity lockout state.
3. Enforce staff, strict rank, deleted-target, and single-active lookup checks in both service writes.
4. Verify sequential replacement, lift, expiry, revocation, and rollback with synthetic fixtures.
5. Complete the separate legacy-data assessment before release. Do not repair real data in this change.
6. Keep history output and response-time changes in task #43 and recovery changes in task #38.
