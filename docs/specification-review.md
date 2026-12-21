# Specification review

- Review state: Question-free specifications approved by the user; three SMTP-dependent documents remain Draft.
- Branch: `docs/record-confirmed-spec-behavior`.
- Source baseline: `dbf91dc5362c773dc949973d34cbd5185e90e68a`.
- Scope: The eight PRDs and ten SDDs present at the source baseline.
- Upstream addition: Approved SDD 0011, StyleCop enforcement, is preserved outside this review scope.

This register records confirmed answers, remaining choices, source evidence, and verification limits.
The specifications will define target behavior. Current code is evidence, not automatic approval of that behavior.
The interview proceeds in user-requested batches. Unanswered choices remain open.
The register contains 49 questions: 47 answered and 2 pending, including the final approval gate.
Both pending questions are partially answered. TECH-12 defers SMTP refinements; REVIEW-01 records approval only for question-free documents.
No active policy interview question remains. SMTP refinement stays deferred until the user resumes it.
Each question has a stable ID. Answers can arrive separately and in any order, subject to the stated dependencies.
Every question also accepts a different answer in the user's own words.
Recommendations are proposals, not selected answers. Recorded recommendations do not override confirmed answers.

The target PRD and SDD bodies now incorporate the confirmed answers and separate implementation gaps from requirements.
Fourteen reviewed question-free specifications are now Approved under the user's explicit conditional approval.
PRD 0001, SDD 0002, and SDD 0010 remain Draft because TECH-12 leaves their recovery details unresolved.
PRD 0008 and inherited StyleCop SDD 0011 remain Approved and unchanged. The inventory contains sixteen Approved and three Draft specifications.
A confirmed individual decision is not approval of an unwritten document revision.
The [Vikunja board](https://todo.laufin.xyz/projects/7/28) records implementation work and dependencies. Target requirements do not establish completion.
This review does not authorize implementation, deployment, database changes, or changes to other branches.

## Index

- [Confirmed answers](#confirmed-answers)
- [Target revision traceability](#target-revision-traceability)
- [Account access](#account-access)
- [Role administration](#role-administration)
- [Catalog management and discovery](#catalog-management-and-discovery)
- [User discovery and deletion](#user-discovery-and-deletion)
- [Moderation](#moderation)
- [Technical design](#technical-design)
- [Final approval](#final-approval)
- [Code-established facts and engineering work](#code-established-facts-and-engineering-work)
- [Verification evidence](#verification-evidence)
- [Source-question coverage](#source-question-coverage)
- [SDD risk coverage](#sdd-risk-coverage)

## Confirmed answers

| ID | Confirmed target | Current implementation difference |
|---|---|---|
| DEC-01 | Specifications describe target behavior and identify current implementation gaps. | Existing documents mainly describe inspected behavior. Their status alone must not change the meaning of requirements. |
| DEC-02 | Ordinary User directory results contain only account ID, username, and creation time. User search matches usernames only. | The current response also contains email, roles, ban status, and deletion status. Search also matches email. |
| DEC-02a | Email, roles, account statuses, service filters, and deleted-account discovery are restricted to Moderator and Admin. | One shared endpoint currently allows these fields and capabilities for every recognized role. Ordinary page controls are not service filters. |
| DEC-03 | Logout ends access on all devices. Rotated-token reuse also ends account-wide access within the detection window in DEC-14. | The current logout revokes one refresh token. Logout and reuse must also change the account security stamp and revoke all active refresh credentials. |
| DEC-03a | Requests authenticated after termination completes must fail. Requests already executing are not cancelled. | Current logout and reuse do not change the account security stamp. Concurrent refresh must not restore usable access after termination. |
| DEC-04 | Password recovery delivers a link by email. Passwords and reset tokens must never enter logs. | Recovery currently logs the raw token instead of delivering email. Request logging can expose current and new passwords. |
| DEC-05 | Keep a 15-minute access-token lifetime and a seven-day refresh-token lifetime. No active-token or concurrent-login count limit applies. | Current settings and issuance still cap active refresh records at five. Rotation creates a fresh seven-day expiry. |
| DEC-05a | Keep a 15-minute lockout after five failed password attempts and a one-hour recovery-token lifetime. | Real Identity and HTTP enforcement still need integration verification. |
| DEC-06 | Use one password policy: 8–128 characters, uppercase, lowercase, digit, and special character. Never truncate passwords. | Registration and login lack the same upper bound. Password change and reset already limit their password fields to 128 characters. |
| DEC-07 | No separate email confirmation is required. An emailed recovery link establishes mailbox control for that reset. | No separate confirmation flow exists. Email recovery delivery remains an implementation gap. |
| DEC-08 | Recovery is unavailable for banned and deleted accounts. | Recovery currently does not check ban or deletion status. Both request and completion paths need the target eligibility checks. |
| DEC-09 | Successful reset clears failed-password lockout and its counter. Bans and deletion restrictions remain unchanged. | Reset currently has no explicit lockout-clearing step. Restriction types need independent enforcement. |
| DEC-10 | Password change and reset end all sessions, including the current session. The user signs in again. | Both currently revoke active refresh records. The complete session-termination contract still needs implementation and integration verification. |
| DEC-11 | Registration reports separate duplicate-username and duplicate-email errors. | Current registration already selects distinct conflict messages. Account-existence disclosure is intentional in this contract. |
| DEC-12 | Recovery email delivery is synchronous. A delivery failure produces a safe error without disclosing account existence. | The notifier only logs. The email adapter and error normalization still need a design that preserves this privacy requirement. |
| DEC-13 | Sessions use sliding renewal without a separate absolute maximum age. Expiry and termination still apply. | Current issuance renews each refresh credential for seven days. No original-session deadline exists. |
| DEC-14 | Rotated-token reuse triggers account-wide termination until that token's original expiry. Its detection history can then be cleaned up. | Detection currently runs before expiry validation and depends on retained rows. The explicit target boundary is not enforced. |
| DEC-15 | The earlier sixth-session and oldest-session eviction policy is superseded by DEC-40. No count-based eviction remains in the target. | Current issuance still counts active refresh records and revokes the oldest records above its configured cap. |
| DEC-16 | Role administration remains additive. Role removal and demotion require a separate story. | The current endpoint already only adds memberships. Account deletion separately removes all roles. |
| DEC-17 | Added permissions apply after new login or session renewal. Existing access claims remain unchanged. | Assignment already leaves issued credentials unchanged. Real Identity and HTTP behavior still need verification. |
| DEC-18 | Admins cannot assign any role to their own accounts. | Assignment currently has no self-assignment check. The target requires an authenticated actor check. |
| DEC-19 | Role assignment to deleted accounts is forbidden. | Assignment currently has no DeletedAt check. |
| DEC-20 | Role names must exactly match Admin, Moderator, or User. Other casing and surrounding spaces are rejected. | The current allowlist already requires these exact names. |
| DEC-21 | Role additions require a durable administrative audit with actor ID, target account ID, added role, and change time. User notifications remain outside this story. | No dedicated durable role-change audit exists. Audit access protection and retention need definition in the revised design. |
| DEC-22 | Only Admin and Moderator can create or edit catalog entries. This replaces the earlier permission for ordinary User accounts. | The controller currently permits all recognized roles. Read access and Admin-only permanent deletion remain unchanged. |
| DEC-23 | The catalog accepts published systems and their editions only. Variants and homebrew are excluded. | The current model has no publication classification. This is a content rule, not approval of an automatic classification mechanism. |
| DEC-24 | Admins and Moderators maintain entries and avoid accidental duplicates. No separate reporting, resolution, or automatic merge mechanism is required. | Duplicate names remain technically accepted. No new uniqueness constraint is required. |
| DEC-25 | Catalog success uses observable creation, correction, lookup, and discovery acceptance criteria. Product-usage analytics is outside this release. | No product analytics exists in these contracts. |
| DEC-26 | Catalog management and discovery remain API-only. User-interface development, terminology, and empty-result presentation are outside these stories. | API responses remain in scope. No catalog interface exists; CAT-05 therefore resolves CAT-06 without another interface decision. |
| DEC-27 | Deletion removes account PII and links to the former identity while preserving reviews and all created or associated resources. Retained resources identify the former account only as `deleted user`, without a resolvable link to its former identity. | Current deletion replaces selected fields but retains the account ID and linked records. Complete account-PII removal and non-identifying resource attribution are not established. |
| DEC-28 | Clean account data and identity references, but do not inspect or change resource content for PII. Logs and backups require separate treatment. | Identity-linked data needs a complete inventory. No retention period was selected. The target does not promise removal of PII written inside preserved content. |
| DEC-29 | Administrative deletion can target User or Moderator accounts, but not another account with the Admin role. | Current deletion allows another Admin as a target. Self-service deletion is governed separately by DEC-30. |
| DEC-30 | Self-service deletion is included for all recognized roles; restoration is excluded. Admin self-deletion must preserve working administrative access, including under concurrent deletion attempts. | The current service rejects all self-deletion. The revised design must define the self-service contract and its identity checks. |
| DEC-31 | Separate profile features remain in their backlog story. The current directory keeps the field and access restrictions in DEC-02 and DEC-02a. | Profile editing, avatars, links, and a separate profile detail API are not implemented. |
| DEC-32 | Reject both ban and lift actions for deleted accounts. | Neither action currently checks DeletedAt. A lift can clear deletion lockout, and a temporary ban can replace its permanent end. |
| DEC-33 | After ban or deletion completes, reject subsequent login, renewal, and authentication while the restriction applies. Do not cancel requests already executing. | Refresh issuance is not independently gated by current ban or deletion state. Complete cutoff under concurrent operations still needs implementation and verification. |
| DEC-34 | Order conflicting changes to one account and permit at most one active moderation ban. Return a defined conflict or use a defined retry. | Transactions do not explicitly serialize these transitions. The active-ban index is not unique. |
| DEC-35 | Admin and Moderator can read moderation history across target ranks. Non-deleted actors have stable IDs and current display details, without stored old-email snapshots. | Responses currently expose actor emails but omit actor IDs. Deleted participants must use `deleted user` without former-identity links, as required by DEC-27 and DEC-28. |
| DEC-36 | Login reveals ban reason and end information only after a correct password. Wrong passwords receive generic failure. Throttle attempts. | Correct-password-only feedback and an auth rate-limit policy already exist. The limiter permits ten requests per minute per remote IP, without a queue. Deployment assumptions and HTTP enforcement still need verification. |
| DEC-37 | Keep moderation limited to ban, lift, expiry, access effects, and authorized history. Appeals and broader conduct policy require separate work. | No appeal workflow exists. Deletion privacy still applies to retained history. |
| DEC-38 | Keep PostgreSQL, EF Core, Identity, JWT, and account-wide security stamps. Do not add persisted logical sessions, sid, or an external session cache. | The current bearer validator already compares the token stamp with the stored account stamp. Logout and reuse still need complete stamp-based revocation. |
| DEC-39 | Logout uses the authenticated account and ends access on all devices. Change its security stamp and revoke all active refresh tokens; require no refresh-token body. | This explicitly replaces the earlier current-session-only logout target in DEC-03. The route remains POST api/auth/revoke. |
| DEC-40 | Remove the active-session and active-refresh-token count limit completely. Do not reject or evict credentials because of a sixth login. Credential expiry and request rate limits remain unchanged. | This supersedes the earlier cap in DEC-05 and eviction rule in DEC-15. Current settings and issuance still implement that cap. |
| DEC-41 | No migration to sid or logical-session bindings is required because those bindings are excluded. | This does not waive assessment of other credential or schema incompatibilities. It does not approve a password-policy exception. |
| DEC-42 | Use EF Core optimistic concurrency state with bounded retries; do not approve a handwritten-SQL exception. Every conflicting transition must participate. | Cross-account protection for the last working Admin needs shared coordination. Real PostgreSQL tests must prove all required invariants. |
| DEC-43 | Use separate typed API contracts for ordinary account discovery and Moderator/Admin discovery. Reject protected filters and sorts from ordinary Users with HTTP 403. | The current route and shared request and response models expose all capabilities together. Privileged search can retain email search; ordinary search remains username-only. |
| DEC-44 | Do not add catalog version checks or stale-write rejection. Later writes can overwrite earlier edits; retain full replacement of editable details. | GameSystem has no version contract. This catalog choice does not weaken TECH-04 coordination for account security operations. |
| DEC-45 | Lists need no shared data snapshot for totals and items. Concurrent writes can change totals, result membership, and later pages. | Count and item reads are separate. Stable ordering for unchanged data remains required; account-access security guarantees remain unchanged. |
| DEC-46 | Retain current substring, casing, and spacing rules. PostgreSQL defines provider-specific ordering and matching behavior. Use one ban-evaluation time per response. | Current ban filtering and mapping can use different clock readings. Unicode, null, and UUID behavior need PostgreSQL verification, not an assumed universal contract. |
| DEC-47 | Reject invalid enum values, NUL text, and overlong mapped fields before persistence. Validate positive credential lifetimes at startup. | Existing NUL and field-length checks are incomplete. The removed session-count setting stays removed; cover-address format validation remains outside scope. |
| DEC-48 | Use one explicit Problem Details response for errors, validation failures, authentication failures, and HTTP 429. Include traceId and preserve meaningful HTTP statuses without internal details. | Existing response paths differ. HTTP serialization and content types require end-to-end verification. |
| DEC-49 | The [revised TECH-11](#tech-11--how-much-request-and-response-data-may-logs-contain) supersedes the metadata-only HTTP logging decision. | Production console masking covers named structured fields. Administrative audit stays separate. DEC-04 remains in force. |
| DEC-50 | Keep INotificationService and use a configurable SMTP adapter with a configured sender and trusted external HTTPS reset page. Delivery remains synchronous under AUTH-06. | SMTP refinements are deferred. Token handoff, including the proposed fragment mechanism, is not approved; TECH-12 remains partially answered. |
| DEC-51 | Target one API instance with ten auth requests per minute per IP and no queue. Preserve DataProtection keys across restarts; require protected JWT keys, HTTPS, and trusted proxy handling. | The local limiter already has these numerical settings. Deployment-wide persistence and correct proxy behavior have not been verified. |
| DEC-52 | Keep startup migrations and the existing Admin seed. Require a manual Admin password change once at the first production launch. | This rejects the proposed separate migration and replacement-bootstrap design. The known seed remains a risk until the password changes; no production account was inspected or changed. |
| DEC-53 | Commit related account, role, and credential writes atomically within each business operation. Enforce email uniqueness under concurrent registration. Cleanup must not withhold a committed successful token-rotation response. | Registration ignores the default-role result. Reset has no encompassing transaction, and cleanup runs after rotation commits. Failure and race guarantees need implementation and provider tests. |
| DEC-54 | Approve planned automated PostgreSQL, real Identity, and complete HTTP tests for the selected target. Include email-adapter and secret-safe logging verification. | This approves future verification scope, not implementation during the documentation task. SMTP cases require the deferred refinement; no real email delivery is authorized. |

AUTH-01 is now answered: separate email confirmation is not required.
The emailed recovery link establishes mailbox control for that reset.
DEC-02 does not authorize anonymous directory access or define public profiles.
DEC-03 does not independently decide ban, deletion, password-change, or password-reset session effects.

### Confirmed-answer sources

- [UsersService](../src/Unrolld.Business/Services/UsersService.cs), lines 22–80; [UserMapper](../src/Unrolld.Business/Mappers/UserMapper.cs), lines 8–16.
- [UsersController](../src/Unrolld.Api/Controllers/UsersController.cs), lines 10–26.
- [AuthService](../src/Unrolld.Business/Services/AuthService.cs), lines 96–151, 174–229, and 249–319.
- [Bearer validation](../src/Unrolld.Api/Auth/ProblemDetailsJwtBearerEvents.cs), lines 13–30.
- [Recovery notifier](../src/Unrolld.Business/Services/ConsoleNotificationService.cs), lines 6–11.
- [Request logging](../src/Unrolld.Api/Middleware/RequestLoggingMiddleware.cs), lines 14–94.
- [JWT defaults](../src/Unrolld.Business/Configuration/JwtSettings.cs), lines 10–12.
- [Identity settings](../src/Unrolld.Data/ServiceCollectionExtensions.cs), lines 20–37.
- [Registration model](../src/Unrolld.Business/Models/Auth/RegisterRequest.cs), lines 7–17; [Password-change model](../src/Unrolld.Business/Models/Auth/ChangePasswordRequest.cs), lines 7–13.

## Target revision traceability

These links connect each confirmed decision to revised target documents and pending alignment work.
Live tasks link to Vikunja. Removed historical tasks link to their disposition PRs. PR #18 covers implemented behavior; SDD 0014 retains missing-contract and deferred checks. Task references do not claim implementation. Approval follows each document's recorded human-approval blob.
Historical source tables below remain evidence, not current target overrides.

| Decision | Revised target | Alignment tasks or disposition |
|---|---|---|
| DEC-01 | Reviewed PRDs and SDDs; REVIEW-01. | Global scope and conditional REVIEW-01 approval; no application task. |
| DEC-02 | [PRD 0005](prd/0005-user-discovery.md); [SDD 0006](sdd/0006-user-discovery.md) | [IMP-08](https://todo.laufin.xyz/tasks/266), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-02a | [PRD 0005](prd/0005-user-discovery.md); [SDD 0006](sdd/0006-user-discovery.md) | [IMP-08](https://todo.laufin.xyz/tasks/266), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-03 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-03](https://todo.laufin.xyz/tasks/263) |
| DEC-03a | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-01](https://todo.laufin.xyz/tasks/261), [IMP-03](https://todo.laufin.xyz/tasks/263), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-04 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-05](https://todo.laufin.xyz/tasks/264), [IMP-06](https://todo.laufin.xyz/tasks/193), [IMP-16](https://todo.laufin.xyz/tasks/270), [IMP-26](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-05 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-03](https://todo.laufin.xyz/tasks/263), [IMP-04](https://github.com/maksym-kalani/unrolld/pull/19), [IMP-18](https://todo.laufin.xyz/tasks/272), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-05a | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-05](https://todo.laufin.xyz/tasks/264), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-26](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-06 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-05](https://todo.laufin.xyz/tasks/264), [IMP-14](https://github.com/maksym-kalani/unrolld/pull/13), [IMP-19](https://github.com/maksym-kalani/unrolld/pull/16), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-07 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-02](https://todo.laufin.xyz/tasks/262), [IMP-05](https://todo.laufin.xyz/tasks/264), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-08 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-05](https://todo.laufin.xyz/tasks/264), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-09 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-05](https://todo.laufin.xyz/tasks/264), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-10 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-03](https://todo.laufin.xyz/tasks/263), [IMP-05](https://todo.laufin.xyz/tasks/264), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-11 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-02](https://todo.laufin.xyz/tasks/262), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-12 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-05](https://todo.laufin.xyz/tasks/264), [IMP-06](https://todo.laufin.xyz/tasks/193) |
| DEC-13 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-03](https://todo.laufin.xyz/tasks/263), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-14 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-03](https://todo.laufin.xyz/tasks/263), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-15 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-04](https://github.com/maksym-kalani/unrolld/pull/19) |
| DEC-16 | [PRD 0002](prd/0002-role-administration.md); [SDD 0003](sdd/0003-role-administration.md) | [IMP-07](https://todo.laufin.xyz/tasks/265), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-17 | [PRD 0002](prd/0002-role-administration.md); [SDD 0003](sdd/0003-role-administration.md) | [IMP-07](https://todo.laufin.xyz/tasks/265), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-18 | [PRD 0002](prd/0002-role-administration.md); [SDD 0003](sdd/0003-role-administration.md) | [IMP-07](https://todo.laufin.xyz/tasks/265), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-19 | [PRD 0002](prd/0002-role-administration.md); [SDD 0003](sdd/0003-role-administration.md) | [IMP-07](https://todo.laufin.xyz/tasks/265), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-20 | [PRD 0002](prd/0002-role-administration.md); [SDD 0003](sdd/0003-role-administration.md) | [IMP-07](https://todo.laufin.xyz/tasks/265), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-21 | [PRD 0002](prd/0002-role-administration.md); [SDD 0003](sdd/0003-role-administration.md) | [IMP-07](https://todo.laufin.xyz/tasks/265), [IMP-09](https://github.com/maksym-kalani/unrolld/pull/9), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-22 | [PRD 0003](prd/0003-game-system-management.md); [PRD 0004](prd/0004-game-system-discovery.md); [SDD 0004](sdd/0004-game-system-management.md); [SDD 0005](sdd/0005-game-system-discovery.md) | [IMP-13](https://github.com/maksym-kalani/unrolld/pull/10), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-23 | [PRD 0003](prd/0003-game-system-management.md); [PRD 0004](prd/0004-game-system-discovery.md); [SDD 0004](sdd/0004-game-system-management.md); [SDD 0005](sdd/0005-game-system-discovery.md) | [IMP-13](https://github.com/maksym-kalani/unrolld/pull/10) |
| DEC-24 | [PRD 0003](prd/0003-game-system-management.md); [PRD 0004](prd/0004-game-system-discovery.md); [SDD 0004](sdd/0004-game-system-management.md); [SDD 0005](sdd/0005-game-system-discovery.md) | [IMP-13](https://github.com/maksym-kalani/unrolld/pull/10) |
| DEC-25 | [PRD 0003](prd/0003-game-system-management.md); [PRD 0004](prd/0004-game-system-discovery.md); [SDD 0004](sdd/0004-game-system-management.md); [SDD 0005](sdd/0005-game-system-discovery.md) | [IMP-13](https://github.com/maksym-kalani/unrolld/pull/10) |
| DEC-26 | [PRD 0003](prd/0003-game-system-management.md); [PRD 0004](prd/0004-game-system-discovery.md); [SDD 0004](sdd/0004-game-system-management.md); [SDD 0005](sdd/0005-game-system-discovery.md) | [IMP-13](https://github.com/maksym-kalani/unrolld/pull/10) |
| DEC-27 | [PRD 0006](prd/0006-user-deletion.md); [SDD 0007](sdd/0007-user-deletion.md) | [IMP-09](https://github.com/maksym-kalani/unrolld/pull/9), [IMP-10](https://todo.laufin.xyz/tasks/267), [IMP-12](https://todo.laufin.xyz/tasks/269), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-28 | [PRD 0006](prd/0006-user-deletion.md); [SDD 0007](sdd/0007-user-deletion.md) | [IMP-09](https://github.com/maksym-kalani/unrolld/pull/9), [IMP-10](https://todo.laufin.xyz/tasks/267), [IMP-12](https://todo.laufin.xyz/tasks/269), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-29 | [PRD 0006](prd/0006-user-deletion.md); [SDD 0007](sdd/0007-user-deletion.md) | [IMP-10](https://todo.laufin.xyz/tasks/267), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-30 | [PRD 0006](prd/0006-user-deletion.md); [SDD 0007](sdd/0007-user-deletion.md) | [IMP-01](https://todo.laufin.xyz/tasks/261), [IMP-10](https://todo.laufin.xyz/tasks/267), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-31 | [PRD 0005](prd/0005-user-discovery.md); [SDD 0006](sdd/0006-user-discovery.md) | [IMP-08](https://todo.laufin.xyz/tasks/266), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-32 | [PRD 0007](prd/0007-user-moderation.md); [SDD 0008](sdd/0008-user-moderation.md) | [IMP-11](https://todo.laufin.xyz/tasks/268), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-33 | [PRD 0007](prd/0007-user-moderation.md); [SDD 0008](sdd/0008-user-moderation.md) | [IMP-01](https://todo.laufin.xyz/tasks/261), [IMP-03](https://todo.laufin.xyz/tasks/263), [IMP-10](https://todo.laufin.xyz/tasks/267), [IMP-11](https://todo.laufin.xyz/tasks/268), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-34 | [PRD 0007](prd/0007-user-moderation.md); [SDD 0008](sdd/0008-user-moderation.md) | [IMP-01](https://todo.laufin.xyz/tasks/261), [IMP-11](https://todo.laufin.xyz/tasks/268), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-35 | [PRD 0007](prd/0007-user-moderation.md); [SDD 0008](sdd/0008-user-moderation.md) | [IMP-12](https://todo.laufin.xyz/tasks/269), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-36 | [PRD 0007](prd/0007-user-moderation.md); [SDD 0008](sdd/0008-user-moderation.md) | [IMP-11](https://todo.laufin.xyz/tasks/268), [IMP-20](https://todo.laufin.xyz/tasks/170), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-37 | [PRD 0007](prd/0007-user-moderation.md); [SDD 0008](sdd/0008-user-moderation.md) | [IMP-11](https://todo.laufin.xyz/tasks/268), [IMP-12](https://todo.laufin.xyz/tasks/269) |
| DEC-38 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-01](https://todo.laufin.xyz/tasks/261), [IMP-03](https://todo.laufin.xyz/tasks/263), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-39 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-03](https://todo.laufin.xyz/tasks/263), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-40 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-04](https://github.com/maksym-kalani/unrolld/pull/19), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-41 | [PRD 0001](prd/0001-account-access.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-03](https://todo.laufin.xyz/tasks/263), [IMP-19](https://github.com/maksym-kalani/unrolld/pull/16) |
| DEC-42 | [SDD 0001](sdd/0001-project-standards.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0007](sdd/0007-user-deletion.md) | [IMP-01](https://todo.laufin.xyz/tasks/261), [IMP-19](https://github.com/maksym-kalani/unrolld/pull/16), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-43 | [PRD 0005](prd/0005-user-discovery.md); [SDD 0006](sdd/0006-user-discovery.md) | [IMP-08](https://todo.laufin.xyz/tasks/266), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-44 | [PRD 0003](prd/0003-game-system-management.md); [SDD 0004](sdd/0004-game-system-management.md) | [IMP-13](https://github.com/maksym-kalani/unrolld/pull/10), [IMP-24](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-45 | [SDD 0005](sdd/0005-game-system-discovery.md); [SDD 0006](sdd/0006-user-discovery.md); [SDD 0008](sdd/0008-user-moderation.md); [SDD 0009](sdd/0009-shared-list-queries.md) | [IMP-08](https://todo.laufin.xyz/tasks/266), [IMP-24](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-46 | [SDD 0005](sdd/0005-game-system-discovery.md); [SDD 0006](sdd/0006-user-discovery.md); [SDD 0008](sdd/0008-user-moderation.md); [SDD 0009](sdd/0009-shared-list-queries.md) | [IMP-08](https://todo.laufin.xyz/tasks/266), [IMP-12](https://todo.laufin.xyz/tasks/269), [IMP-24](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-47 | [SDD 0001](sdd/0001-project-standards.md); [SDD 0009](sdd/0009-shared-list-queries.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-14](https://github.com/maksym-kalani/unrolld/pull/13), [IMP-18](https://todo.laufin.xyz/tasks/272), [IMP-24](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-26](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-48 | [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-15](https://github.com/maksym-kalani/unrolld/pull/12), [IMP-26](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-49 | [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-16](https://todo.laufin.xyz/tasks/270), [IMP-17](https://todo.laufin.xyz/tasks/271), [IMP-26](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-50 | [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-06](https://todo.laufin.xyz/tasks/193), [IMP-26](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-51 | [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-18](https://todo.laufin.xyz/tasks/272), [IMP-20](https://todo.laufin.xyz/tasks/170), [IMP-26](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-52 | [SDD 0002](sdd/0002-account-access.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-19](https://github.com/maksym-kalani/unrolld/pull/16), [IMP-21](https://todo.laufin.xyz/tasks/273), [IMP-26](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-53 | [SDD 0001](sdd/0001-project-standards.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0003](sdd/0003-role-administration.md); [SDD 0007](sdd/0007-user-deletion.md); [SDD 0008](sdd/0008-user-moderation.md) | [IMP-01](https://todo.laufin.xyz/tasks/261), [IMP-02](https://todo.laufin.xyz/tasks/262), [IMP-03](https://todo.laufin.xyz/tasks/263), [IMP-07](https://todo.laufin.xyz/tasks/265), [IMP-10](https://todo.laufin.xyz/tasks/267), [IMP-19](https://github.com/maksym-kalani/unrolld/pull/16), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18) |
| DEC-54 | [SDD 0001](sdd/0001-project-standards.md); [SDD 0002](sdd/0002-account-access.md); [SDD 0003](sdd/0003-role-administration.md); [SDD 0004](sdd/0004-game-system-management.md); [SDD 0005](sdd/0005-game-system-discovery.md); [SDD 0006](sdd/0006-user-discovery.md); [SDD 0007](sdd/0007-user-deletion.md); [SDD 0008](sdd/0008-user-moderation.md); [SDD 0010](sdd/0010-api-infrastructure.md) | [IMP-06](https://todo.laufin.xyz/tasks/193), [IMP-22](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-26](https://github.com/maksym-kalani/unrolld/pull/18) |

| Baseline finding | Alignment tasks or disposition |
|---|---|
| FACT-01 | [IMP-13](https://github.com/maksym-kalani/unrolld/pull/10) |
| FACT-02 | [IMP-13](https://github.com/maksym-kalani/unrolld/pull/10), [IMP-24](https://github.com/maksym-kalani/unrolld/pull/18) |
| FACT-03 | [IMP-14](https://github.com/maksym-kalani/unrolld/pull/13), [IMP-24](https://github.com/maksym-kalani/unrolld/pull/18) |
| FACT-04 | [IMP-24](https://github.com/maksym-kalani/unrolld/pull/18) |
| FACT-05 | [IMP-09](https://github.com/maksym-kalani/unrolld/pull/9), [IMP-10](https://todo.laufin.xyz/tasks/267), [IMP-19](https://github.com/maksym-kalani/unrolld/pull/16) |
| FACT-06 | [IMP-09](https://github.com/maksym-kalani/unrolld/pull/9), [IMP-11](https://todo.laufin.xyz/tasks/268), [IMP-12](https://todo.laufin.xyz/tasks/269), [IMP-24](https://github.com/maksym-kalani/unrolld/pull/18) |
| FACT-07 | [IMP-07](https://todo.laufin.xyz/tasks/265), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18) |
| FACT-08 | [IMP-14](https://github.com/maksym-kalani/unrolld/pull/13), [IMP-16](https://todo.laufin.xyz/tasks/270), [IMP-17](https://todo.laufin.xyz/tasks/271) |
| FACT-09 | [IMP-14](https://github.com/maksym-kalani/unrolld/pull/13), [IMP-18](https://todo.laufin.xyz/tasks/272), [IMP-20](https://todo.laufin.xyz/tasks/170), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-26](https://github.com/maksym-kalani/unrolld/pull/18) |
| FACT-10 | [IMP-05](https://todo.laufin.xyz/tasks/264), [IMP-22](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-26](https://github.com/maksym-kalani/unrolld/pull/18) |
| FACT-11 | [IMP-15](https://github.com/maksym-kalani/unrolld/pull/12), [IMP-16](https://todo.laufin.xyz/tasks/270), [IMP-19](https://github.com/maksym-kalani/unrolld/pull/16), [IMP-20](https://todo.laufin.xyz/tasks/170), [IMP-21](https://todo.laufin.xyz/tasks/273), [IMP-22](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-23](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-24](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-25](https://github.com/maksym-kalani/unrolld/pull/18), [IMP-26](https://github.com/maksym-kalani/unrolld/pull/18) |
| FACT-12 | Preserve Approved PRD 0008 and its historical missing link. Future ratings SDD numbering requires separate work. |

## Account access

AUTH-01 through AUTH-09 have confirmed answers.
These questions affect PRD 0001 and SDD 0002.
The confirmed lifetimes, recovery channel, and password policy must not be asked again.
AUTH-09 now removes the count limit. The earlier five-session limit and oldest-session eviction are no longer target requirements.

### AUTH-01 — When must users confirm their email?

**Current evidence:** Registration, login, and recovery have no separate confirmation flow. See AuthService, lines 30–94 and 174–203.

**Choices:**

- A: Require confirmation before first login and product access. Recovery requires a confirmed address.
- B: Permit product access before confirmation. Require confirmation before recovery.
- C: Do not require separate confirmation. An emailed recovery link establishes control for that reset.

**Recommendation:** A if verified addresses are a product prerequisite; otherwise C avoids an incomplete separate confirmation journey.
A or B also requires confirmation delivery, resend behavior, expiry, and existing-account treatment in the target design.

**Answer:** Confirmed option C. No separate email confirmation is required. The emailed recovery link establishes mailbox control for that reset.

### AUTH-02 — Which restricted accounts can recover a password?

**Current evidence:** Recovery does not check deletion, bans, or lockout. Deletion replaces the email address. See AuthService, lines 174–203.

**Choices:**

- A: Reject deleted accounts. Permit banned accounts to change passwords without lifting their bans.
- B: Reject recovery for both deleted and banned accounts.

**Recommendation:** A. A password reset must not reactivate a deleted account or remove a moderation ban.
The ordinary response must not expose eligibility. Delivery details also depend on AUTH-01 and AUTH-06.

**Answer:** Confirmed option B. Recovery is unavailable for banned and deleted accounts. Neither recovery requests nor reset completion may bypass these restrictions.

### AUTH-03 — Does successful recovery clear failed-password lockout?

**Current evidence:** Reset has no explicit lockout-clearing step. Moderation and deletion also use Identity lockout. See AuthService, lines 184–203.

**Choices:**

- A: Clear failed-password lockout and its counter, but never clear a ban or deletion restriction.
- B: Preserve failed-password lockout until its normal end.

**Recommendation:** A, with independent account restriction checks. A shared lockout field must not permit recovery to lift unrelated restrictions.

**Answer:** Confirmed option A. Successful reset clears failed-password lockout and its counter. Moderation bans and deletion restrictions remain unchanged.

### AUTH-04 — Which sessions end after password change or reset?

**Current evidence:** Both operations revoke active refresh records. Real Identity access-token effects need separate verification. See AuthService, lines 184–229.

**Choices:**

- A: Both operations end all sessions, including the current session. The user signs in again.
- B: Reset ends all sessions. Authenticated password change preserves the current session and ends the others.

**Recommendation:** A for the simplest explicit security contract.
Next-request rejection can use the boundary in DEC-03a; already executing requests remain unaffected.

**Answer:** Confirmed option A. Password change and reset terminate all account sessions, including the current session. The user must sign in again.

### AUTH-05 — What registration failures may disclose account existence?

**Current evidence:** Registration returns distinct duplicate-username and duplicate-email conflicts. See AuthService, lines 39–52.

**Choices:**

- A: Keep explicit username availability, but do not disclose whether an email already belongs to an account.
- B: Keep separate duplicate-username and duplicate-email errors.
- C: Use a generic registration result for both duplicates.

**Recommendation:** A, consistent with the confirmed removal of ordinary-User email discovery.
The exact observable success and failure contract must follow this choice; changing only the error text is insufficient.

**Answer:** Confirmed option B. Registration retains separate, explicit errors for duplicate usernames and duplicate email addresses.

### AUTH-06 — What happens when recovery email cannot be sent?

**Current evidence:** The current notifier only logs. Exceptions can produce HTTP 500. See AuthService, lines 174–182, and the recovery notifier.

**Choices:**

- A: Return generic acceptance for all eligible-looking requests. Persist delivery work and retry transient failures without disclosing account existence.
- B: Use synchronous delivery with a safe failure response. Define how failures avoid disclosing whether an account exists.

**Recommendation:** A if reliable asynchronous delivery belongs in this release. This requires durable delivery state, not a fire-and-forget task.
Neither choice may expose a token, promise actual mailbox delivery, or log secret material.

**Answer:** Confirmed option B. Recovery email delivery is synchronous. Delivery failure returns a safe error that does not disclose whether the account exists.

### AUTH-07 — Is there an absolute session lifetime?

**Current evidence:** Each refresh issuance sets a new expiry seven days ahead. No original-session deadline exists. See AuthService, lines 281–308.

**Choices:**

- A: Keep sliding renewal without a separate maximum session age. Expiry, logout, and security operations still end sessions.
- B: Add an absolute session age; specify its duration and the required sign-in behavior.

**Recommendation:** A unless a separate maximum age is required. The confirmed seven-day credential lifetime does not answer this question.

**Answer:** Confirmed option A. Sessions have no separate absolute maximum age. Sliding renewal continues until expiry or explicit session termination.

### AUTH-08 — How long does old-token reuse trigger account-wide termination?

**Current evidence:** A retained rotated token triggers detection before expiry checks. Cleanup removes expired rotated records. See AuthService, lines 103–131.

**Choices:**

- A: Detect reuse until the original token expires. Then remove its detection record through bounded cleanup.
- B: Use a longer explicit detection period; specify the period and retained data.
- C: Detect every historical rotated token without a time limit.

**Recommendation:** A as a bounded starting point. The chosen boundary must explicitly qualify DEC-03.
Without a boundary, old stolen credentials could repeatedly terminate much later sessions.

**Answer:** Confirmed option A. Rotated-token reuse triggers account-wide termination only until that token's original expiry. Its detection history can then be cleaned up.

### AUTH-09 — What exactly happens when a sixth session starts?

**Current evidence:** Issuance revokes the oldest active refresh records. It does not guarantee access-token termination. See AuthService, lines 281–311.

**Choices:**

- A: Permit the new session and fully end the oldest logical session, using deterministic ordering when creation times match.
- B: Reject the new session until the user ends another session.
- C: Preserve the current renewal-only eviction behavior.
- D: Remove the active-session and active-refresh-token count limit completely.

**Recommendation:** The earlier capped-session proposal is superseded. The user explicitly removed the cap while rejecting separate session records.
The follow-up offered renewal-only eviction, rejection, account-wide replacement, or no limit; the user selected no limit.
The user then explicitly repeated that the session limit must be removed.

**Answer:** Confirmed custom answer. Remove the limit on active refresh tokens and concurrent logins completely. Do not reject a sixth login or evict an older credential because of its count. This explicitly supersedes the earlier confirmed option A and five-session limit. Credential expiry and request rate limits remain unchanged.

## Role administration

These choices affect PRD 0002 and SDD 0003.
Admin-only additive assignment and the recognized roles are existing confirmed story boundaries.
ROLE-01 through ROLE-06 have confirmed answers.
The questions below concern remaining target details, not discovery of the current code.

### ROLE-01 — Is removal or demotion included now?

**Current evidence:** The administrative endpoint only adds roles. Account deletion separately removes all memberships. See AuthService, lines 154–172.

**Choices:**

- A: Keep this story additive. Role removal and demotion require a separate story.
- B: Include removal and demotion in this target, with additional last-Admin, self-demotion, audit, and access-revocation rules.

**Recommendation:** A to preserve the confirmed additive boundary.

**Answer:** Confirmed option A. This story only adds roles. Role removal and demotion require a separate story.

### ROLE-02 — When do newly assigned permissions take effect?

**Current evidence:** Assignment does not issue credentials. New login or renewal reads current memberships. See AuthService, lines 154–172 and 249–265.

**Choices:**

- A: New permissions appear after login or session renewal. Existing access claims remain unchanged.
- B: New permissions apply to the next authenticated request without login or renewal.

**Recommendation:** A for additive assignment. DEC-03 session revocation does not require live role changes in existing tokens.

**Answer:** Confirmed option A. Added permissions apply after new login or session renewal. Existing access-token claims remain unchanged.

### ROLE-03 — May an Admin add lower roles to their own account?

**Current evidence:** There is no self-assignment check. Assigning an existing role produces a conflict. See AuthService, lines 154–172.

**Choices:**

- A: Permit self-assignment of a missing lower role. Existing membership remains a conflict.
- B: Reject all self-assignment.

**Recommendation:** A. An Admin adding User or Moderator does not increase that Admin's existing effective permissions.

**Answer:** Confirmed option B. Admins cannot assign any role to their own accounts.

### ROLE-04 — May staff assign roles to deleted accounts?

**Current evidence:** Assignment does not check DeletedAt. Deleted rows remain searchable by their replacement usernames. See AuthService, lines 154–172.

**Choices:**

- A: Reject assignment to deleted accounts.
- B: Permit it, but require independent restrictions that prevent account reactivation.

**Recommendation:** A. This closes a cross-feature state gap without adding restoration.

**Answer:** Confirmed option A. Role assignment to deleted accounts is forbidden.

### ROLE-05 — Are role names case-sensitive?

**Current evidence:** The allowlist accepts exactly Admin, Moderator, and User. It does not trim or normalize names. See AuthService, lines 159–161.

**Choices:**

- A: Keep exact role names and reject other casing or added spaces.
- B: Accept case-insensitive names and normalize them to canonical names. Specify whether surrounding spaces are accepted.

**Recommendation:** A for compatibility with the existing contract.

**Answer:** Confirmed option A. Only the exact role names Admin, Moderator, and User are accepted. Other casing and surrounding spaces are rejected.

### ROLE-06 — Are role notices and administrative audit required?

**Current evidence:** Assignment sends no user notification and records no dedicated durable role-change audit. See AuthService, lines 154–172.

**Choices:**

- A: Require an administrative audit. Keep user notifications outside this story.
- B: Require both an administrative audit and a user notification.
- C: Keep both outside this story and retain only operational logs.

**Recommendation:** A. Audit and notification are different requirements; Debug request logs do not replace an administrative audit.

**Answer:** Confirmed option A. Role additions require a durable administrative audit. Record actor ID, target account ID, added role, and change time. User notifications remain outside this story.

## Catalog management and discovery

These choices affect PRDs 0003–0004 and SDDs 0004–0005.
CAT-01 now restricts creation and editing to Admin and Moderator, replacing the earlier all-role permission.
Recognized-role read access and Admin-only permanent deletion remain unchanged.
CAT-01 through CAT-05 have confirmed answers. CAT-05 also resolves CAT-06 because these stories exclude user-interface development.
The separate soft-deletion story must precede reviews. This register does not merge that story or change its approval state.

### CAT-01 — What outcome and editorial model should the catalog support?

**Current evidence:** Recognized roles can immediately create or change any entry. There is no owner or publication queue. See GameSystemService, lines 40–72.

**Choices:**

- A: A shared TTRPG-system reference that helps users identify and choose systems. Contributors correct entries; staff resolve disputes.
- B: A reference with staff approval before publication. This changes previously confirmed immediate-edit behavior and needs explicit approval of that change.

**Recommendation:** A, retaining the confirmed create and edit permissions.
This recommendation was not selected. The confirmed custom answer explicitly restricts creation and editing to staff.

**Answer:** Confirmed custom answer. Only Admin and Moderator can create or edit catalog entries. Ordinary User accounts cannot perform these operations. This replaces the earlier all-role permission. Read access and Admin-only permanent deletion remain unchanged.

### CAT-02 — Which systems and variants belong in the catalog?

**Current evidence:** The model contains name, description, cover reference, ID, and creation time. It has no edition or approval structure.

**Choices:**

- A: Include published systems, separate editions, variants, and homebrew when the description distinguishes the entry.
- B: Include published systems and editions only. Exclude variants and homebrew.
- C: Keep eligibility rules outside this release and enforce only the confirmed field requirements.

**Recommendation:** A for a community reference, subject to CAT-01. More detailed content restrictions require the user's exact rule.

**Answer:** Confirmed option B. Include published systems and their editions only. Exclude variants and homebrew.

### CAT-03 — Who handles incorrect or duplicate entries?

**Current evidence:** Duplicate names are accepted. Any recognized role can edit; only Admin can permanently delete. No resolution workflow exists.

**Choices:**

- A: Contributors correct details; staff resolve disputes and accidental duplicates. Distinct editions may share names. No automatic merge is required.
- B: Add a formal report and resolution workflow. Specify the responsible role and observable outcomes.

**Recommendation:** A. Preserve the already confirmed duplicate-name acceptance unless the user explicitly replaces that rule.

**Answer:** Confirmed custom answer. Admins and Moderators maintain entries and avoid accidental duplicates. No separate reporting, resolution, or automatic merge mechanism is required. Duplicate-name acceptance remains unchanged; no new uniqueness constraint is required.

### CAT-04 — How is catalog success measured?

**Current evidence:** Tests cover selected catalog behaviors. No product analytics or business KPI exists in these contracts.

**Choices:**

- A: Use observable creation, correction, lookup, and discovery acceptance criteria. Product analytics is outside this release.
- B: Include product analytics. Specify events, reporting responsibility, measurement period, and any numerical targets.

**Recommendation:** A without invented numerical KPIs. This answers the repeated management and discovery measure questions together.

**Answer:** Confirmed option A. Use observable creation, correction, lookup, and discovery acceptance criteria. Product-usage analytics is outside this release.

### CAT-05 — What terminology is required for users?

**Current evidence:** The technical term is GameSystem and the route is api/game-systems. No catalog presentation layer chooses user-facing terms.

**Choices:**

- A: Use “Ігрові системи” in the Ukrainian interface. Campaigns and sessions are not catalog systems.
- B: Keep these stories API-only. User-interface terminology is outside their scope.

**Recommendation:** A if interface behavior belongs in the target; otherwise B.
Technical identifiers remain unchanged under either choice.

**Answer:** Confirmed option B. These stories are API-only. User-interface development and terminology are outside their scope.

### CAT-06 — What should the empty-result interface show?

**Current evidence:** A no-match query succeeds with an empty list and zero totals. The catalog UI is not implemented.

**Choices:**

- A: Distinguish an empty catalog from no search matches. Offer clear-search and an add-system action when the user can create entries.
- B: Specify only the existing API result. Interface presentation is outside this story.

**Recommendation:** A if CAT-05 selects interface scope. No empty-state text or screen is implied to exist already.

**Answer:** Resolved by CAT-05. Option B applies. The existing API result remains specified; empty-result interface presentation is outside these API-only stories.

## User discovery and deletion

Directory fields, ordinary search, privileged filters, and deleted-account visibility are already answered by DEC-02 and DEC-02a.
These questions affect PRDs 0005–0006 and SDDs 0006–0007.
USER-01 through USER-05 now have confirmed answers.
The target includes self-service deletion and excludes restoration. The earlier administrative-only scope no longer applies.

### USER-01 — Is deletion an access-disabling scrub or a broader erasure process?

**Current evidence:** Deletion retains the account ID and linked records while replacing selected account details. See UsersService, lines 83–118.

**Choices:**

- A: Define administrative access shutdown and an exact account scrub. Treat full erasure, logs, backups, and legal review as separate work.
- B: Include broader data removal and retention in this story. Define the affected data classes and systems before approval.

**Recommendation:** A as a bounded operation, without a claim of anonymity or legal compliance.
Staff-only discovery does not independently establish retention rights or periods.

**Answer:** Confirmed custom answer. Remove all account PII and links to the former identity. Preserve reviews and all resources created by or associated with the account. Their account attribution must use `deleted user`, without a resolvable link to the former identity. USER-02 defines the content, log, and backup exclusions.

### USER-02 — Which retention periods or additional removals are required?

**Current evidence:** This deletion service specifies no retention period. Linked history and inherited Identity records are not fully purged by it.

**Choices:**

- A: Clean account data and identity references without inspecting resource content. Treat logs and backups separately.
- B: Also remove PII inside live resource content while preserving the resources. Treat logs and backups separately.
- C: Include logs, historical copies, and backups. Define their cleanup or retention before approval.

**Recommendation:** B in the clarified live-data choices. The user selected A, excluding resource-content inspection.
No log or backup retention period can be inferred from code.

**Answer:** Confirmed custom answer. Remove account data and references that identify the former person. Do not inspect or change review or resource content for PII. Logs and backups require separate treatment. No retention period was selected. This is not a promise to remove PII written inside preserved content.

### USER-03 — May an Admin delete another Admin?

**Current evidence:** The service rejects self-deletion, missing targets, and repeated deletion. It has no last-Admin safeguard or stored deletion actor.

**Choices:**

- A: Permit peer-Admin deletion, but preserve working administrative access under concurrent operations and record the actor.
- B: Permit deletion only of lower-ranked accounts.
- C: Preserve peer-Admin deletion without an additional administrative safeguard.

**Recommendation:** A if peer administration is needed; otherwise B.
The moderation hierarchy must not silently become the deletion policy.

**Answer:** Confirmed option B. Admins can administratively delete User or Moderator accounts, but not another account with the Admin role. Self-service deletion follows USER-04.

### USER-04 — Are self-service deletion or restoration included?

**Current evidence:** Self-deletion is rejected. No account restoration endpoint exists. See UsersController, lines 21–27, and UsersService, lines 86–95.

**Choices:**

- A: Keep self-service deletion and restoration outside this story.
- B: Add self-service deletion, but not restoration.
- C: Add restoration and define what can be restored after PII removal.
- D: Add both self-service deletion and restoration, with separate rules.

**Recommendation:** A was not selected. Self-service deletion is now in scope.
The follow-up offered all-role self-deletion with an Admin safeguard, or self-deletion restricted to User and Moderator.
The user selected all-role self-deletion with the safeguard.

**Answer:** Confirmed option B. Include self-service deletion, but not restoration. All recognized roles can delete their own accounts. Admin self-deletion must preserve working administrative access, including under concurrent deletion attempts. The separate clarification explicitly selected this Admin safeguard.

### USER-05 — Are separate public profiles included?

**Current evidence:** The existing endpoint is an account directory. It has no profile editing, nickname, avatar, links, or separate detail action.

**Choices:**

- A: Keep public profiles in their separate backlog story. Apply DEC-02 to this directory without adding profile features.
- B: Include profiles now, then define their fields, editing rights, visibility, and relationship to account deletion.

**Recommendation:** A. No anonymous access follows from the word “public”.

**Answer:** Confirmed option A. Keep profile fields, editing, avatars, links, and separate profile details in their backlog story. This directory uses DEC-02 and DEC-02a without adding profile features.

## Moderation

These choices affect PRD 0007 and SDD 0008, with deletion and account-access dependencies.
The code already establishes the current role hierarchy and ordinary sequential ban and lift behavior.
MOD-01 through MOD-06 have confirmed answers.

### MOD-01 — May ban or lift actions target deleted accounts?

**Current evidence:** Neither action checks DeletedAt. A lift clears deletion's shared lockout; a temporary ban can replace its permanent end.
See BansService, lines 44–80 and 90–110.

**Choices:**

- A: Reject both actions for deleted accounts.
- B: Permit history changes without changing the independent restriction on deleted-account use.

**Recommendation:** A. This is a sequential state problem, not only a possible concurrency problem.

**Answer:** Confirmed option A. Reject both ban and lift actions for deleted accounts.

### MOD-02 — What access cutoff must bans and deletion provide?

**Current evidence:** Ban updates the security stamp and revokes active refresh records. Deletion uses Identity password removal and refresh revocation.
Concurrent issuance is not independently gated by ban or deletion in the refresh method.

**Choices:**

- A: After completion, reject subsequent login, renewal, and authentication for the restricted account. Do not cancel requests already executing.
- B: Require a different explicit cutoff or delay; specify its boundary.

**Recommendation:** A, using the boundary already selected for logout and reuse.
The confirmed answer extends the DEC-03a authentication boundary to bans and deletion.

**Answer:** Confirmed option A. After ban or deletion completes, reject subsequent login, renewal, and authentication while the restriction applies. Do not cancel requests already executing. A temporary ban can expire or be lifted; neither action reverses account deletion.

### MOD-03 — What result must overlapping restriction changes guarantee?

**Current evidence:** Ban and lift use transactions, but do not explicitly serialize account transitions. The active-ban index is not unique.

**Choices:**

- A: Serialize conflicting transitions for one account. Keep one authoritative active restriction and a defined conflict or retry result.
- B: Retain the current absence of a single-active-ban guarantee and expose operation conflicts as documented limitations.

**Recommendation:** A. The design must include ban, lift, deletion, role changes, issuance, and failed-password lockout interactions.
Actual provider race outcomes remain a verification task, not something the user must guess.

**Answer:** Confirmed option A. Order conflicting transitions for one account and permit at most one active moderation ban. Conflicts require a defined error or a defined retry. Cover interactions with deletion, role changes, issuance, and failed-password lockout without bypassing independent restrictions.

### MOD-04 — What attribution and access should moderation history provide?

**Current evidence:** Stored history has actor IDs, but responses resolve current actor emails. Staff history reads are not restricted by target rank.
See UserBan, lines 14–19, and UserBanMapper, lines 8–20.

**Choices:**

- A: Staff can read history across target ranks. Return stable IDs and current details for non-deleted actors, without old-email snapshots.
- B: Keep current-email-only presentation and the current staff-wide history access.
- C: Restrict history reads by target rank. Specify the permitted ranks before approval.

**Recommendation:** A. Stable internal attribution does not require indefinite copies of old personal data.
USER-01 and USER-02 govern deleted-participant attribution under every choice.
Deleted participants must appear as `deleted user` without a link to their former identity.

**Answer:** Confirmed option A. Admin and Moderator can read history across target ranks. Return stable IDs and current display details for non-deleted actors, without old-email snapshots. Deleted participants use `deleted user` without links to their former identities, under USER-01 and USER-02.

### MOD-05 — What feedback should a banned user receive during login?

**Current evidence:** A correct password permits ban or lockout details. A wrong password gets generic failure. See AuthService, lines 62–88.
The auth controller already has a per-IP limiter: ten requests per minute, without a queue.
See [rate-limit policy](../src/Unrolld.Api/Extensions/RateLimitingExtensions.cs), lines 10–24; [controller policy](../src/Unrolld.Api/Controllers/AuthController.cs), line 12.
[Program](../src/Unrolld.Api/Program.cs), lines 13 and 24, registers the policy and adds its middleware.
These source facts do not establish correct client-IP handling behind a proxy or successful HTTP enforcement.

**Choices:**

- A: Keep the current correct-password-only explanation, with explicit throttling and the documented password-correctness distinction.
- B: Use generic login failure and provide ban details through a separate safe channel. Specify that channel before treating it as complete.

**Recommendation:** A for the existing owner-feedback journey unless hiding password correctness is the higher product priority.
B changes that journey and requires a real replacement channel, not only generic text.

**Answer:** Confirmed option A. Reveal ban reason and end information only after correct password verification. Wrong passwords receive generic login failure. Apply explicit attempt throttling. The password-correctness distinction is an accepted trade-off. No new numerical limit was selected. TECH-13 and TECH-16 cover deployment assumptions and HTTP verification.

### MOD-06 — Are appeals or broader moderation policy included?

**Current evidence:** The implementation supports restrictions and history, not appeals, a conduct policy, or history erasure.

**Choices:**

- A: Keep this target limited to ban, lift, expiry, access effects, and authorized history. Appeals and broader policy require separate work.
- B: Include additional policy or appeals now; specify actors, reasons, review outcomes, disclosure, and retention.

**Recommendation:** A. This closes broad future-policy questions at scope level without inventing conduct rules or retention periods.

**Answer:** Confirmed option A. Keep this target limited to ban, lift, expiry, access effects, and authorized history. Appeals and broader conduct policy require separate work. USER-01 and USER-02 still govern deleted-participant privacy.

## Technical design

The following are material SDD choices, not requests to reproduce code facts or approve missing tests as successful.
Existing stack and standards remain the starting point. No proposal below authorizes implementation.
TECH-01 keeps account security stamps and rejects separate session records and sid. TECH-02 therefore specifies logout from all devices.
TECH-03 is resolved by that scope decision. TECH-04 selects EF Core concurrency state and bounded retries.
TECH-05 through TECH-09 now have confirmed answers. Catalog overwrite acceptance does not weaken account-security concurrency requirements.
TECH-10, TECH-11, TECH-13, and TECH-14 have confirmed answers. TECH-12 has a confirmed SMTP direction but deferred refinements.
TECH-15 and TECH-16 now have confirmed answers. Revise the specifications before presenting REVIEW-01.
Do not reopen deferred SMTP details until the user requests refinement.

### TECH-01 — What mechanism enforces current-session termination?

**Current evidence:** JWTs contain account identity, stamp, and token ID, but no persisted logical-session binding. The validator only checks account stamp.

**Choices:**

- A: Keep PostgreSQL, EF Core, Identity, and JWT. Add persisted logical sessions and a stable sid claim; validate committed session state per request.
- B: Use a different revocation design that meets current-session logout and account-wide reuse termination without weakening either guarantee.

**Recommendation:** The original session-based proposal was not selected. The user explicitly kept account stamps without separate session records.
The resulting logout and count-limit changes were then explicitly confirmed under TECH-02 and AUTH-09.
Committed account state must still satisfy DEC-03a; no cache or lagging replica may weaken that boundary.

**Answer:** Confirmed custom answer. Keep account-wide security stamps and the current PostgreSQL, EF Core, Identity, and JWT stack. Do not add separate logical-session records, sid, or an external session cache. TECH-02 replaces current-session-only logout, and AUTH-09 removes the count limit.

### TECH-02 — What is the logout request contract?

**Current evidence:** POST api/auth/revoke accepts a refresh token for any owned active session. See AuthService, lines 136–151.

**Choices:**

- A: Keep the route and log out the authenticated account everywhere through stamp change and revocation of all active refresh tokens.
- B: Revoke only the supplied refresh token. Its issued access token can remain valid until expiry.

**Recommendation:** A under the clarified stamp-only design. This explicitly replaces the earlier current-session-only target.
Repeated requests with an already-invalid bearer need not become anonymous successful requests.

**Answer:** Confirmed option A. Keep POST api/auth/revoke and select the account from the authenticated token. Change its security stamp and revoke all active refresh tokens to log out from all devices. No refresh-token body is required. This replaces the earlier current-session-only target.

### TECH-03 — How do existing sessions migrate to the new contract?

**Current evidence:** Existing JWTs have no sid. Their refresh records have no logical-session relationship.

**Choices:**

- A: Require one-time sign-in again when the session-aware contract ships. Reject old credentials without the new binding.
- B: Define a time-limited compatibility window and state precisely which termination guarantees apply during that window.

**Recommendation:** The original sid migration proposal no longer applies after TECH-01. No such compatibility window is selected.
Any existing passwords outside DEC-06 need an explicit operational migration assessment; no truncation or hidden password-policy exception is permitted.

**Answer:** Resolved by TECH-01. No sid or logical-session binding is introduced, so its credential migration is not applicable. No forced sign-in is required solely for a rejected sid migration. Assess other credential incompatibilities separately; DEC-06 remains unchanged.

### TECH-04 — How are concurrent account transitions coordinated?

**Current evidence:** Refresh checks activity before its transaction. Multiple issuance and restriction paths can overlap.

**Choices:**

- A: Use EF concurrency state and bounded retries to serialize account-level changes, then prove the required invariants with PostgreSQL tests.
- B: Approve a narrowly scoped PostgreSQL locking design, including any explicit exception to the handwritten-SQL restriction.

**Recommendation:** A as the standards-compatible starting point, subject to actual provider tests.
The design must commit replay revocation before returning its failure response; throwing inside a rollback boundary must not undo termination.

**Answer:** Confirmed option A. Use EF Core optimistic concurrency state and bounded retries for conflicting account changes. Every conflicting write must participate. No handwritten-SQL exception is approved. Protect the last working Admin through shared coordination across affected accounts. Prove the required invariants with PostgreSQL tests. Commit replay revocation and stamp changes before returning the failure response.

### TECH-05 — How are ordinary and privileged directory contracts separated?

**Current evidence:** One request, response, and route expose all directory capabilities. DEC-02 already fixes the required audience boundaries.

**Choices:**

- A: Keep an ordinary typed contract and add a separate Moderator/Admin contract. Reject attempts to use protected filters or sorts with HTTP 403.
- B: Keep one route with server-selected role-aware responses. Reject protected capabilities with HTTP 403.
- C: Select a different explicit route or failure contract. Protected inputs must never silently filter ordinary results or totals.

**Recommendation:** A. Ordinary sorting must use visible fields, not email.
The privileged search capabilities can retain existing email search; the username-only restriction applies to ordinary User search.

**Answer:** Confirmed option A. Use separate typed contracts for ordinary account discovery and Moderator/Admin discovery. Reject ordinary-User attempts to use protected filters or sorts with HTTP 403. Protected inputs must not silently affect ordinary results or totals. Keep ordinary sorting limited to visible fields. Privileged search can retain email search; ordinary search remains username-only.

### TECH-06 — Do catalog writes detect conflicting edits?

**Current evidence:** GameSystem has no concurrency version. Updates replace all editable details; concurrent results have no defined conflict contract.

**Choices:**

- A: Reject stale edits and deletes with an explicit version-conflict result. Preserve the confirmed full-replacement meaning for successful updates.
- B: Accept overwrites without a version contract and document the provider-dependent conflict limits.

**Recommendation:** A was proposed for collaborative editing. The user selected B, accepting overwrites without a catalog version contract.
Only Admin and Moderator can write catalog entries under CAT-01. TECH-04 still governs account-security concurrency.

**Answer:** Confirmed option B. Do not add a catalog version contract or reject stale catalog edits and deletes on version grounds. Later writes can overwrite earlier changes. Successful updates still replace all editable details. Provider-dependent conflict limits must remain explicit. TECH-04 account-security concurrency requirements are unchanged.

### TECH-07 — Must list totals and page items share a snapshot?

**Current evidence:** Count and item reads are separate. User results can also require a later ban lookup. Offset pages can move during writes.

**Choices:**

- A: Permit non-snapshot lists. Define ordering for unchanged data and document that concurrent writes can change totals and page membership.
- B: Require one consistent result snapshot, then define its lifetime and navigation guarantees.

**Recommendation:** A unless stable traversal is a real requirement. This does not weaken session or account-state security barriers.
A stable ID tie-breaker alone does not provide snapshot pagination.

**Answer:** Confirmed option A. Do not require a shared snapshot for list totals and items. Concurrent writes may change totals and page membership. Define stable ordering for unchanged data without promising frozen traversal. This does not weaken account-access or restriction enforcement.

### TECH-08 — What search, sort, and time semantics are portable guarantees?

**Current evidence:** Searches lowercase strings without trimming. Null, UUID, and Unicode behavior depends on PostgreSQL and collation.
Ban filtering and response mapping can evaluate expiry at different times.

**Choices:**

- A: Retain current search and spacing semantics. Define PostgreSQL as authoritative and use one evaluation time per response for ban status.
- B: Require a specified locale-independent search, explicit null ordering, or another time contract. State the exact behavior required.

**Recommendation:** A, with real PostgreSQL checks. Do not claim universal Unicode equivalence from ASCII InMemory tests.

**Answer:** Confirmed option A. Retain current substring, casing, and spacing semantics. PostgreSQL is authoritative for provider-specific matching and ordering. Use one evaluation time per response for ban filtering and displayed status. Verify Unicode, null, and UUID behavior with PostgreSQL tests without claiming universal equivalence.

### TECH-09 — What uniform input-validation contract is required?

**Current evidence:** NUL protection covers only user Search and Role. SortDirection lacks explicit enum validation. Some request limits differ from storage.

**Choices:**

- A: Reject invalid enum values, NUL text, and overlong mapped fields with validation errors before persistence. Preserve unchanged valid-input semantics.
- B: Retain the specific current gaps as accepted limitations; identify each exception explicitly.

**Recommendation:** A, including storage-aligned email limits and positive startup validation for credential lifetimes.
AUTH-09 removes the session-count setting rather than requiring a positive value for it.
Catalog cover-address format remains the confirmed existing non-goal unless CAT-02 explicitly adds a new content rule.

**Answer:** Confirmed option A. Reject invalid enum values, NUL text, and overlong mapped fields before persistence. Align request limits with storage and validate positive credential lifetimes at startup. Preserve valid-input semantics. Remove the session-count setting rather than validating it. Do not add cover-address format validation.

### TECH-10 — Do all errors use one public envelope?

**Current evidence:** Business exceptions, bearer failures, automatic model validation, controller results, and rate-limit failures use different paths.
The error helper does not establish a universal problem content type.

**Choices:**

- A: Standardize errors, validation, authentication, and HTTP 429 on an explicit problem response with trace ID and no internal details.
- B: Preserve distinct existing response paths. Specify each shape, content type, and status without claiming uniformity.

**Recommendation:** A if clients need one contract. Preserve the existing meaningful status distinctions.
Actual response serialization must be verified through HTTP, not direct controller calls.

**Answer:** Confirmed option A. Standardize errors, validation, authentication, and HTTP 429 on an explicit Problem Details response. Include traceId, preserve meaningful statuses, and expose no internal details. Verify actual HTTP serialization and content type.

### TECH-11 — How much request and response data may logs contain?

**Current evidence:** Information logs contain raw queries. Debug logs can contain bodies; responses are buffered even without Debug logging.
DEC-04 already prohibits password and reset-token logging in every environment.

**Choices:**

- A: Use metadata-only HTTP logging for all routes: method, safe route, status, elapsed time, and trace ID.
- B: Use metadata-only auth logging. Permit a bounded allowlist of non-auth fields, with explicit privacy, access, and retention rules.

**Recommendation:** A as the smallest safe default. This is not a request to permit secret logging.
Both choices must protect application, proxy, notification, exception, and analytics paths.

**Previous answer (superseded):** Option A required metadata-only HTTP logs on all routes and separate administrative audit records.

**Revised answer:** Keep the current request logging and use named structured field masking in the Production console formatter. Development and Staging do not use this formatter.
[SDD 0010](sdd/0010-api-infrastructure.md#request-logging) specifies the formatter and its limits. [IMP-16](https://todo.laufin.xyz/tasks/270) is closed as superseded.
Administrative audit stays separate. DEC-04 and the account-access requirements for password and recovery credential secrecy remain in force.

### TECH-12 — Which email and reset-page contract completes recovery?

**Current evidence:** INotificationService exists, but its registered implementation only logs. No complete recovery page or email transport is configured here.

**Choices:**

- A: Keep INotificationService and add a configurable SMTP adapter, sender, and trusted external HTTPS reset-page address.
- B: Keep the interface but use a selected email provider HTTP API.

**Recommendation:** A was selected for the SMTP architecture. The user then deferred further SMTP refinement.
The configured sender, trusted origin, and safe token handoff need specification before final recovery-design approval.
The URL-fragment proposal was not accepted; a deferral is not selection of that proposal.
Configuration identities are not secrets to place in this register.
The link must not trust an arbitrary request Host or leak tokens into URLs recorded by infrastructure.

**Answer:** Partially answered. Option A is confirmed for INotificationService, a configurable SMTP adapter, a configured sender, and a trusted external HTTPS reset page. Keep synchronous delivery and safe failures under AUTH-06. Do not implement UI. The user deferred SMTP refinement. The proposed URL-fragment token handoff is not approved. Detailed transport and client-handoff requirements remain open; this is not final recovery-design approval.

### TECH-13 — What are the authentication deployment prerequisites?

**Current evidence:** The repository does not establish deployment-wide DataProtection key persistence or trusted reverse-proxy configuration.
Its auth limiter uses ten requests per minute for each remote IP address, without a queue.

**Choices:**

- A: Target one API instance with ten auth requests per minute per IP and no queue, durable keys, HTTPS, and trusted proxies.
- B: Target multiple API instances with a shared global ten-per-minute IP limit and explicit shared state and key design.
- C: Define another deployment model or rate limit explicitly.

**Recommendation:** A. The user confirmed one API instance and the existing ten-per-minute IP limit without a queue.
No real deployment was inspected; this is a prerequisite decision, not a claim about current production.

**Answer:** Confirmed option A. Target one API instance. Keep ten auth requests per minute per IP, without a queue. Preserve DataProtection keys across restarts and require protected JWT signing keys, HTTPS, and trusted proxy configuration. This does not restore a session-count limit or approve an unverified multi-instance deployment.

### TECH-14 — How are initial Admin access and schema changes provisioned safely?

**Current evidence:** Startup applies migrations. An existing migration seeds a privileged account with known fixed credentials and no environment guard.
No credential values are reproduced in this register.

**Choices:**

- A: Use an explicit deployment migration step and a separate secret-backed Admin bootstrap. Assess and replace any previously seeded privileged access.
- B: Retain startup migrations, but replace unsafe privileged seeding with an explicit safe bootstrap and define deployment access controls.

**Recommendation:** A was not selected. The user explicitly retained current startup migrations and privileged seeding.
The manual first-production-launch password change is an operational requirement, not an automatically enforced bootstrap.
Existing migrations must not simply be rewritten as though deployed databases had changed.
Changing a live account or running a migration requires separate authorization.

**Answer:** Confirmed custom answer. Keep startup migrations and the existing privileged seed unchanged. At the first production launch, manually change the seeded Admin password once. Do not add a separate bootstrap or deployment migration step. The known seed remains a risk until its password changes. A fresh production database recreates the seed and needs its own first-launch password change. No production inspection, password change, or migration execution is authorized here.

### TECH-15 — Which atomicity and failure guarantees are required?

**Current evidence:** Registration ignores the default-role result. Reset lacks one transaction across password and revocation writes. Cleanup can fail after committed rotation.

**Choices:**

- A: Require atomic account, role, and credential changes; enforce email uniqueness under concurrency. Cleanup cannot withhold a committed successful rotation response.
- B: Define narrower guarantees and explicit recovery paths for each partial result.

**Recommendation:** A, following existing transaction and validation standards.
The design must also avoid replacement-username collisions during deletion and map expected write conflicts without exposing internal details.
This requirement does not claim those failure cases have been reproduced.

**Answer:** Confirmed option A. Commit related account, role, and credential changes atomically within each business operation. Enforce email uniqueness under concurrent registration. Cleanup must not withhold an already committed successful rotation response. Avoid replacement-username collisions during deletion and map expected write conflicts without internal details. These are target requirements, not reproduced or verified failure outcomes.

### TECH-16 — Which future verification scope is approved?

**Answer:** PostgreSQL, real Identity, and complete HTTP verification are approved under [SDD 0014](sdd/0014-integration-test-policy.md).
The integration suite covers implemented behavior. Missing product contracts remain outside that coverage.
SMTP details depend on TECH-12.
[SDD 0013](sdd/0013-unit-test-policy.md) defines unit tests.

## Final approval

### REVIEW-01 — Approve the identified final specification revision?

**State:** The user explicitly approved documents without open questions on December 2, 2026.
This supplies approval for fourteen newly question-free documents, in addition to the two previously Approved documents.
PRD 0001, SDD 0002, and SDD 0010 retain unresolved TECH-12 refinements and remain Draft.
Known implementation and verification gaps are not unanswered product or design-policy questions. Approval does not mark implementation complete.

**Choices:**

- A: Approve the identified PRD and SDD revisions, including explicit current-code gaps and planned verification.
- B: Request specific changes or keep identified documents Draft.

**Recommendation:** Review actual content, not only a summary or status change.
Each feature SDD must bind to the exact revised PRD content.
Target approval is separate from implementation completion, test evidence, and production-release approval.
PRD 0008's existing approval must remain intact unless its requirements are explicitly revised.
The planned ratings SDD is not an existing document in this review scope.
Its historical proposed number, 0011, now collides with the inherited StyleCop document.
A future ratings design needs its own numbering decision; this revision does not create or renumber that design.

**Answer:** Partially answered. The user approved documents without unresolved questions. Approve PRDs 0002–0007 and SDDs 0001 and 0003–0009 at their recorded exact draft blobs. Keep PRD 0001, SDD 0002, and SDD 0010 Draft for deferred TECH-12 recovery details. Preserve existing approvals for PRD 0008 and StyleCop SDD 0011. Implementation and release remain separate work.

### Conditional document approval

The user instructed: approve documents without open questions.
This instruction is human approval for the question-free revisions, not implementation authorization.
Every newly Approved document records its actual stored draft Git blob.
Feature SDDs bind to their current PRD blobs after the approval annotations.

| Documents | Status | Remaining question |
|---|---|---|
| PRDs 0002–0007; SDD 0001; SDDs 0003–0009 | Approved | None. Implementation details and test gaps remain tracked work. |
| PRD 0001; SDD 0002; SDD 0010 | Draft | Deferred TECH-12 SMTP and recovery handoff refinements. |
| PRD 0008; inherited StyleCop SDD 0011 | Approved, unchanged | Existing approvals preserved. |

## Code-established facts and engineering work

These findings are not questions about what the code currently does.
They remain visible even after all policy choices have answers.

| ID | Established fact or required follow-up | Source or related choice |
|---|---|---|
| FACT-01 | Current catalog deletion physically removes a row. Restore and soft deletion are not implemented on this branch. Reviews require a later soft-deletion release. | [GameSystemService](../src/Unrolld.Business/Services/GameSystemService.cs), lines 75–88; [PRD 0008](prd/0008-game-system-ratings-and-reviews.md#business-rules). |
| FACT-02 | Catalog changes replace all editable fields. Duplicate names and length-valid non-URL cover references are accepted by the current application validation. | [Catalog requests](../src/Unrolld.Business/Models/GameSystem/CreateGameSystemRequest.cs); GameSystemService, lines 40–72. |
| FACT-03 | Current page defaults are 1 and 20, with sizes 1–100. Unsupported sort fields fail. Blank sorting selects the resource's complete default. | [PagedRequest](../src/Unrolld.Business/Models/Common/PagedRequest.cs); [Query helper](../src/Unrolld.Business/Services/PagedQueryExtensions.cs). |
| FACT-04 | Current lowercasing, retained spaces, separate reads, and provider-specific ordering are known algorithms, not proof of relational behavior. | TECH-07–TECH-09; [Shared lists SDD](sdd/0009-shared-list-queries.md). |
| FACT-05 | Deleted account identifiers and linked records remain linkable. Replacement details do not establish irreversible anonymity or full erasure. | UsersService, lines 97–117; USER-01–USER-02. |
| FACT-06 | Moderation stores actor IDs but displays current emails. Expiry retains history and does not restore revoked sessions. | [UserBanMapper](../src/Unrolld.Business/Mappers/UserBanMapper.cs); [UserBan](../src/Unrolld.Data/Entities/UserBan.cs). |
| FACT-07 | Controller policies do not automatically authorize future direct business-service callers. The current role-assignment caller is the Admin controller. | [AdminController](../src/Unrolld.Api/Controllers/AdminController.cs); ROLE-02–ROLE-06. |
| FACT-08 | Auth cancellation parameters, structured operation logs, explicit mappers, transaction coverage, and storage-aligned validation differ from existing standards. | [Standards SDD](sdd/0001-project-standards.md); TECH-09, TECH-11, TECH-15. Keep these as implementation gaps, not silent standards exceptions. |
| FACT-09 | Session secrets are hashed in storage. The current signing-key guard counts characters, not bytes or entropy. Positive option ranges lack explicit validation. | AuthService, lines 267–319; [Authentication setup](../src/Unrolld.Api/Extensions/AuthenticationExtensions.cs), lines 19–27; TECH-09 and TECH-13. |
| FACT-10 | Real Identity normalization, cookies, two-factor behavior, reset expiry, token single use, and security-stamp persistence need appropriate verification. | TECH-16; [Account access SDD](sdd/0002-account-access.md#open-questions-and-risks). No new external-login or two-factor story is implied. |
| FACT-11 | Existing source evidence does not prove live PostgreSQL rollback, race outcomes, HTTP authorization, real email delivery, or production configuration. | TECH-04 and TECH-16. No demonstrated exploit or successful live deployment is claimed. |
| FACT-12 | The planned ratings SDD link has no target file. Its recorded approved-draft hash cannot reconstruct an unstored draft object locally. | [PRD 0008](prd/0008-game-system-ratings-and-reviews.md). Keep approval provenance distinct from file existence. Neither finding disproves the recorded human approval. |

## Verification evidence

Unit tests follow [SDD 0013](sdd/0013-unit-test-policy.md).
The [integration suite](../tests/Unrolld.IntegrationTests/Unrolld.IntegrationTests.csproj) covers implemented HTTP, Identity, and PostgreSQL behavior.
[SDD 0014](sdd/0014-integration-test-policy.md#requirements-coverage-and-verification) lists remaining feature checks.

## Source-question coverage

Every original product question is mapped below. Repeated questions share one answer.
Source line numbers refer to the recorded baseline, not a later edited revision.

### PRD 0001

[Source: 0001-account-access.md](prd/0001-account-access.md#open-questions)

| Baseline line | Source question | Disposition |
|---|---|---|
| 92 | Which current behavior should become approved product policy? | [DEC-01](#confirmed-answers), [REVIEW-01](#review-01--approve-the-identified-final-specification-revision) |
| 93 | Which recovery delivery channel and delivery failure experience should users receive? | [DEC-04](#confirmed-answers), [AUTH-06](#auth-06--what-happens-when-recovery-email-cannot-be-sent), [TECH-12](#tech-12--which-email-and-reset-page-contract-completes-recovery) |
| 94 | Should ending a session immediately end existing access, or only prevent renewal? | [DEC-03](#confirmed-answers), [DEC-03a](#confirmed-answers) |
| 95 | Which session limit, renewal lifetime, lockout duration, and failed-attempt limit should become product policy? | [DEC-05](#confirmed-answers), [DEC-05a](#confirmed-answers), [AUTH-07](#auth-07--is-there-an-absolute-session-lifetime), [AUTH-09](#auth-09--what-exactly-happens-when-a-sixth-session-starts), [TECH-13](#tech-13--what-are-the-authentication-deployment-prerequisites) |
| 96 | Should password reset clear an account lockout? | [AUTH-03](#auth-03--does-successful-recovery-clear-failed-password-lockout) |
| 97 | Should all password operations accept the same password lengths? | [DEC-06](#confirmed-answers) |
| 98 | Should recovery remain available for banned or deleted accounts? | [AUTH-02](#auth-02--which-restricted-accounts-can-recover-a-password) |
| 99 | Should users receive confirmation before the product accepts an email address for recovery? | [AUTH-01](#auth-01--when-must-users-confirm-their-email) |
| 100 | Should the product hide duplicate registration details to reduce account discovery? | [AUTH-05](#auth-05--what-registration-failures-may-disclose-account-existence) |

### PRD 0002

[Source: 0002-role-administration.md](prd/0002-role-administration.md#open-questions)

| Baseline line | Source question | Disposition |
|---|---|---|
| 75 | Which current behavior should become approved product policy? | [DEC-01](#confirmed-answers), [REVIEW-01](#review-01--approve-the-identified-final-specification-revision) |
| 76 | Should role assignment immediately update existing access or require new access? | [ROLE-02](#role-02--when-do-newly-assigned-permissions-take-effect) |
| 77 | Should administrators gain role removal or demotion capabilities? | [ROLE-01](#role-01--is-removal-or-demotion-included-now) |
| 78 | Should administrators assign roles to themselves or to deleted accounts? | [ROLE-03](#role-03--may-an-admin-add-lower-roles-to-their-own-account), [ROLE-04](#role-04--may-staff-assign-roles-to-deleted-accounts) |
| 79 | Should role names accept different letter cases? | [ROLE-05](#role-05--are-role-names-case-sensitive) |
| 80 | Should users receive notice when an administrator adds a role? | [ROLE-06](#role-06--are-role-notices-and-administrative-audit-required) |

### PRD 0003

[Source: 0003-game-system-management.md](prd/0003-game-system-management.md#open-questions)

| Baseline line | Source question | Disposition |
|---|---|---|
| 91 | What broader business outcome should catalog management support? | [CAT-01](#cat-01--what-outcome-and-editorial-model-should-the-catalog-support) |
| 92 | Which success measures should apply? | [CAT-04](#cat-04--how-is-catalog-success-measured) |
| 93 | What content rules should apply beyond the observed field limits? | [CAT-02](#cat-02--which-systems-and-variants-belong-in-the-catalog), [TECH-09](#tech-09--what-uniform-input-validation-contract-is-required) |
| 94 | Who handles incorrect or duplicate catalog entries? | [CAT-03](#cat-03--who-handles-incorrect-or-duplicate-entries) |

### PRD 0004

[Source: 0004-game-system-discovery.md](prd/0004-game-system-discovery.md#open-questions)

| Baseline line | Source question | Disposition |
|---|---|---|
| 95 | Which discovery success measures should apply? | [CAT-04](#cat-04--how-is-catalog-success-measured) |
| 96 | What user-facing terms should distinguish catalog game systems from other game records? | [CAT-05](#cat-05--what-terminology-is-required-for-users) |
| 97 | What presentation should users receive when a search has no matches? | [CAT-06](#cat-06--what-should-the-empty-result-interface-show) |

### PRD 0005

[Source: 0005-user-discovery.md](prd/0005-user-discovery.md#open-questions)

| Baseline line | Source question | Disposition |
|---|---|---|
| 85 | Should ordinary Users continue to see email, roles, and account status? | [DEC-02](#confirmed-answers) |
| 86 | Should ordinary Users continue to search by email? | [DEC-02](#confirmed-answers) |
| 87 | Should deleted-account discovery remain available to every recognized role? | [DEC-02a](#confirmed-answers) |
| 88 | What future disclosure and retention policy should govern these fields? | [DEC-02](#confirmed-answers), [USER-01](#user-01--is-deletion-an-access-disabling-scrub-or-a-broader-erasure-process), [USER-02](#user-02--which-retention-periods-or-additional-removals-are-required) |
| 89 | Should discovery later use separate public profile details? | [USER-05](#user-05--are-separate-public-profiles-included) |

### PRD 0006

[Source: 0006-user-deletion.md](prd/0006-user-deletion.md#open-questions)

| Baseline line | Source question | Disposition |
|---|---|---|
| 83 | Which retained records need removal, replacement, or a retention period? | [USER-01](#user-01--is-deletion-an-access-disabling-scrub-or-a-broader-erasure-process), [USER-02](#user-02--which-retention-periods-or-additional-removals-are-required) |
| 84 | What should a future legal and operational erasure process cover? | [USER-01](#user-01--is-deletion-an-access-disabling-scrub-or-a-broader-erasure-process), [USER-02](#user-02--which-retention-periods-or-additional-removals-are-required) |
| 85 | Should an Admin continue to have permission to delete another Admin? | [USER-03](#user-03--may-an-admin-delete-another-admin) |
| 86 | Should deleted accounts remain discoverable by ordinary Users? | [DEC-02a](#confirmed-answers) |
| 87 | What access-stop guarantee should a future deletion process provide? | [MOD-02](#mod-02--what-access-cutoff-must-bans-and-deletion-provide) |
| 88 | Should the product later support self-service deletion or restoration? | [USER-04](#user-04--are-self-service-deletion-or-restoration-included) |

### PRD 0007

[Source: 0007-user-moderation.md](prd/0007-user-moderation.md#open-questions)

| Baseline line | Source question | Disposition |
|---|---|---|
| 97 | What future moderation, disclosure, and history-retention policy should apply? | [MOD-04](#mod-04--what-attribution-and-access-should-moderation-history-provide), [MOD-06](#mod-06--are-appeals-or-broader-moderation-policy-included), [USER-02](#user-02--which-retention-periods-or-additional-removals-are-required) |
| 98 | Should history keep original actor details or continue to show current account details? | [MOD-04](#mod-04--what-attribution-and-access-should-moderation-history-provide) |
| 99 | Should moderation actions reject deleted accounts? | [MOD-01](#mod-01--may-ban-or-lift-actions-target-deleted-accounts) |
| 100 | What result should overlapping ban and lift requests guarantee? | [MOD-03](#mod-03--what-result-must-overlapping-restriction-changes-guarantee) |
| 101 | Should future ban feedback change the current password-verification trade-off? | [MOD-05](#mod-05--what-feedback-should-a-banned-user-receive-during-login) |

## SDD risk coverage

Every bullet from the existing SDD Open questions and risks sections is mapped below.
Confirmed decisions, remaining choices, known facts, and verification gaps are kept distinct.

### SDD 0001

[Source: 0001-project-standards.md](sdd/0001-project-standards.md#open-questions-and-risks)

| Baseline line | Source risk | Disposition |
|---|---|---|
| 184 | Auth methods lack cancellation parameters and structured operation logs. | [FACT-08](#code-established-facts-and-engineering-work), [TECH-11](#tech-11--how-much-request-and-response-data-may-logs-contain) |
| 185 | `AuthResponse` uses inline construction. Some auth request limits do not match storage limits. | [FACT-08](#code-established-facts-and-engineering-work), [TECH-09](#tech-09--what-uniform-input-validation-contract-is-required) |
| 186 | Password reset does not wrap all writes in one transaction. | [TECH-15](#tech-15--which-atomicity-and-failure-guarantees-are-required) |
| 187 | The production key guard counts characters, not UTF-8 bytes. | [FACT-09](#code-established-facts-and-engineering-work), [TECH-13](#tech-13--what-are-the-authentication-deployment-prerequisites) |
| 188 | Request masking omits `currentPassword` and `newPassword`. The recovery notifier logs the raw reset token. | [DEC-04](#confirmed-answers), [TECH-11](#tech-11--how-much-request-and-response-data-may-logs-contain) |
| 189 | The validator rejects a JWT with an old security stamp. It does not stop a request that is already running. | [DEC-03a](#confirmed-answers), [MOD-02](#mod-02--what-access-cutoff-must-bans-and-deletion-provide) |
| 190 | See account access, role assignment, and user deletion for the source findings and remaining test gaps. | [FACT-10](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 191 | These differences need separate code decisions. This SDD does not silently correct them or approve them. | [REVIEW-01](#review-01--approve-the-identified-final-specification-revision), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |

### SDD 0002

[Source: 0002-account-access.md](sdd/0002-account-access.md#open-questions-and-risks)

| Baseline line | Source risk | Disposition |
|---|---|---|
| 261 | The notification service logs raw reset tokens at Information level. This exposes recovery credentials to log readers. | [DEC-04](#confirmed-answers) |
| 262 | RequestLoggingMiddleware matches exact sensitive property names, not `currentPassword` or `newPassword`. | [DEC-04](#confirmed-answers), [TECH-11](#tech-11--how-much-request-and-response-data-may-logs-contain) |
| 263 | Debug request logging can expose password-change and reset passwords. Development configuration enables Debug logging. | [DEC-04](#confirmed-answers), [TECH-11](#tech-11--how-much-request-and-response-data-may-logs-contain) |
| 264 | The service has no user-facing recovery delivery. A 200 response does not prove delivery. | [DEC-04](#confirmed-answers), [AUTH-06](#auth-06--what-happens-when-recovery-email-cannot-be-sent), [TECH-12](#tech-12--which-email-and-reset-page-contract-completes-recovery) |
| 265 | Ordinary revoke, reuse detection, and session-limit eviction do not immediately invalidate access JWTs. | [DEC-03](#confirmed-answers), [AUTH-09](#auth-09--what-exactly-happens-when-a-sixth-session-starts), [TECH-01](#tech-01--what-mechanism-enforces-current-session-termination) |
| 266 | The reuse error states that all sessions ended, but the code only revokes active refresh records. | [DEC-03](#confirmed-answers) |
| 267 | The service does not independently reject banned or deleted users during refresh or reset. | [AUTH-02](#auth-02--which-restricted-accounts-can-recover-a-password), [MOD-02](#mod-02--what-access-cutoff-must-bans-and-deletion-provide), [ROLE-04](#role-04--may-staff-assign-roles-to-deleted-accounts) |
| 268 | The product owner must decide delivery, session termination, lockout, and recovery eligibility policy. | [DEC-03](#confirmed-answers), [DEC-04](#confirmed-answers), [AUTH-01](#auth-01--when-must-users-confirm-their-email), [AUTH-02](#auth-02--which-restricted-accounts-can-recover-a-password), [AUTH-03](#auth-03--does-successful-recovery-clear-failed-password-lockout) |
| 272 | Registration does not wrap account creation, default-role assignment, and token creation in one transaction. | [TECH-15](#tech-15--which-atomicity-and-failure-guarantees-are-required) |
| 273 | Registration ignores `AddToRoleAsync` failure and can issue credentials without the expected default role. | [TECH-15](#tech-15--which-atomicity-and-failure-guarantees-are-required) |
| 274 | Reset can change the password before refresh revocation fails. | [TECH-15](#tech-15--which-atomicity-and-failure-guarantees-are-required) |
| 275 | Refresh reads token state before its transaction and has no conditional update or record concurrency token. | [TECH-04](#tech-04--how-are-concurrent-account-transitions-coordinated) |
| 276 | Concurrent refreshes can defeat single-use expectations. Concurrent issuance can exceed the session limit. | [TECH-04](#tech-04--how-are-concurrent-account-transitions-coordinated), [AUTH-09](#auth-09--what-exactly-happens-when-a-sixth-session-starts) |
| 277 | Session-limit eviction has no per-user lock. Equal creation times have no explicit tie-breaker. | [TECH-04](#tech-04--how-are-concurrent-account-transitions-coordinated), [AUTH-09](#auth-09--what-exactly-happens-when-a-sixth-session-starts) |
| 278 | Cleanup runs after refresh commit without exception handling. A failure can withhold credentials after the old credential stops working. | [TECH-15](#tech-15--which-atomicity-and-failure-guarantees-are-required) |
| 279 | Rotated history lasts only until expiry cleanup removes it. No background cleanup appears in this flow. | [AUTH-08](#auth-08--how-long-does-old-token-reuse-trigger-account-wide-termination) |
| 280 | Email uniqueness lacks a database constraint. Concurrent duplicate-email behavior remains unverified. | [TECH-15](#tech-15--which-atomicity-and-failure-guarantees-are-required), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 284 | Registration accepts passwords above 128 characters. Password change rejects current passwords above 128 characters. | [DEC-06](#confirmed-answers), [TECH-03](#tech-03--how-do-existing-sessions-migrate-to-the-new-contract) |
| 285 | Email DTOs lack the mapped 256-character maximum. Provider failures can differ from normal validation errors. | [TECH-09](#tech-09--what-uniform-input-validation-contract-is-required) |
| 286 | AuthServiceTests substitutes Identity managers and uses EF InMemory. | [FACT-11](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 287 | That fixture suppresses transaction-ignored warnings. It cannot establish PostgreSQL transaction or concurrency behavior. | [FACT-11](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 288 | Controller tests call actions directly. They do not prove authorization, automatic validation, rate limiting, or middleware integration. | [FACT-11](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 289 | Real-store security-stamp persistence, JWT rejection, reset-token single use, token expiry, and data-protection key persistence need integration checks. | [FACT-10](#code-established-facts-and-engineering-work), [TECH-13](#tech-13--what-are-the-authentication-deployment-prerequisites), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 290 | `PasswordSignInAsync` can involve framework sign-in behavior. The audit does not establish a cookie-free login contract. | [FACT-10](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 291 | Normalization, lockout counters, and two-factor behavior still need integration checks. | [FACT-10](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |

### SDD 0003

[Source: 0003-role-administration.md](sdd/0003-role-administration.md#open-questions-and-risks)

| Baseline line | Source risk | Disposition |
|---|---|---|
| 148 | The product owner must decide whether assignment should immediately change existing access. | [ROLE-02](#role-02--when-do-newly-assigned-permissions-take-effect) |
| 149 | Removal, demotion, self-assignment restrictions, deleted-account restrictions, and user notices remain product questions. | [ROLE-01](#role-01--is-removal-or-demotion-included-now), [ROLE-03](#role-03--may-an-admin-add-lower-roles-to-their-own-account), [ROLE-04](#role-04--may-staff-assign-roles-to-deleted-accounts), [ROLE-06](#role-06--are-role-notices-and-administrative-audit-required) |
| 150 | The method enforces no caller permissions itself. Other callers must supply an authorized boundary. | [FACT-07](#code-established-facts-and-engineering-work) |
| 151 | Concurrent requests can pass the membership check together. Identity or database failures can then differ from the ordinary duplicate response. | [TECH-04](#tech-04--how-are-concurrent-account-transitions-coordinated), [TECH-15](#tech-15--which-atomicity-and-failure-guarantees-are-required) |
| 152 | The composite membership key prevents duplicate records, but mocked tests do not establish concurrent error behavior. | [FACT-11](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 153 | AuthServiceTests substitutes `UserManager` and `SignInManager` and uses EF InMemory. | [FACT-11](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 154 | The assignment success test checks the Identity call, not persisted additive membership or security-stamp behavior. | [FACT-11](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 155 | AdminControllerTests calls the action directly with a substituted service. | [FACT-11](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 156 | That test does not establish authorization, model validation, middleware errors, or actual role persistence. | [FACT-11](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 157 | No dedicated inspected check proves old-JWT behavior after assignment or new-role inclusion after a real refresh. | [ROLE-02](#role-02--when-do-newly-assigned-permissions-take-effect), [FACT-11](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 158 | `AuthService` omits cancellation tokens and operation logging required by the current project standards. | [FACT-08](#code-established-facts-and-engineering-work) |
| 159 | Identity string identifiers follow the updated standards. The remaining differences do not authorize standards exceptions. | [FACT-08](#code-established-facts-and-engineering-work), [REVIEW-01](#review-01--approve-the-identified-final-specification-revision) |

### SDD 0004

[Source: 0004-game-system-management.md](sdd/0004-game-system-management.md#open-questions-and-risks)

| Baseline line | Source risk | Disposition |
|---|---|---|
| 177 | The PRD leaves broader outcomes, success measures, content rules, and correction responsibilities unresolved. | [CAT-01](#cat-01--what-outcome-and-editorial-model-should-the-catalog-support), [CAT-02](#cat-02--which-systems-and-variants-belong-in-the-catalog), [CAT-03](#cat-03--who-handles-incorrect-or-duplicate-entries), [CAT-04](#cat-04--how-is-catalog-success-measured) |
| 178 | Draft status does not establish approval for future changes. | [REVIEW-01](#review-01--approve-the-identified-final-specification-revision) |
| 179 | Physical deletion has no recovery path in this implementation. | [FACT-01](#code-established-facts-and-engineering-work) |
| 180 | The service permits duplicate names and has no format check for cover image references. It does not assign corrections to a specific role. | [FACT-02](#code-established-facts-and-engineering-work), [CAT-03](#cat-03--who-handles-incorrect-or-duplicate-entries) |
| 181 | Catalog strings have no null-byte guard. Provider-specific failures remain untested. | [TECH-09](#tech-09--what-uniform-input-validation-contract-is-required), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 182 | No concurrency token or conditional update exists. Concurrent update and delete outcomes lack direct tests. | [TECH-06](#tech-06--do-catalog-writes-detect-conflicting-edits), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 183 | PostgreSQL and live HTTP behavior remain unverified in this task. | [FACT-11](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |

### SDD 0005

[Source: 0005-game-system-discovery.md](sdd/0005-game-system-discovery.md#open-questions-and-risks)

| Baseline line | Source risk | Disposition |
|---|---|---|
| 205 | The PRD leaves success measures, user-facing catalog terms, and empty-result presentation unresolved. | [CAT-04](#cat-04--how-is-catalog-success-measured), [CAT-05](#cat-05--what-terminology-is-required-for-users), [CAT-06](#cat-06--what-should-the-empty-result-interface-show) |
| 206 | Draft status does not establish approval for future behavior changes. | [REVIEW-01](#review-01--approve-the-identified-final-specification-revision) |
| 207 | PostgreSQL supplies runtime query behavior; InMemory does not verify SQL translation, collation, case folding, or UUID ordering. | [TECH-08](#tech-08--what-search-sort-and-time-semantics-are-portable-guarantees), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 208 | Search input has no null-byte guard. Provider-specific failures remain untested. | [TECH-09](#tech-09--what-uniform-input-validation-contract-is-required), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 209 | Count and page reads use separate queries. Concurrent writes can make their results inconsistent. | [TECH-07](#tech-07--must-list-totals-and-page-items-share-a-snapshot) |
| 210 | The identifier tie-breaker stabilizes an unchanged result set, not pages across concurrent writes. | [TECH-07](#tech-07--must-list-totals-and-page-items-share-a-snapshot) |
| 211 | No live HTTP or PostgreSQL verification occurred in this task. | [FACT-11](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |

### SDD 0006

[Source: 0006-user-discovery.md](sdd/0006-user-discovery.md#open-questions-and-risks)

| Baseline line | Source risk | Disposition |
|---|---|---|
| 178 | The directory uses the same account fields for all recognized roles. There is no separate public profile response. | [DEC-02](#confirmed-answers), [USER-05](#user-05--are-separate-public-profiles-included) |
| 179 | Product review must decide which fields users can see or search, and who can request deleted accounts. | [DEC-02](#confirmed-answers), [DEC-02a](#confirmed-answers) |
| 180 | PostgreSQL collation and Unicode casing can differ from EF InMemory behavior. | [TECH-08](#tech-08--what-search-sort-and-time-semantics-are-portable-guarantees), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 181 | Leading and trailing spaces can prevent otherwise expected matches. | [FACT-04](#code-established-facts-and-engineering-work), [TECH-08](#tech-08--what-search-sort-and-time-semantics-are-portable-guarantees) |
| 182 | Count, page retrieval, and ban lookup use separate reads. Concurrent writes can change their results. | [TECH-07](#tech-07--must-list-totals-and-page-items-share-a-snapshot) |
| 183 | The captured ban time does not provide a database snapshot across those reads. | [TECH-07](#tech-07--must-list-totals-and-page-items-share-a-snapshot), [TECH-08](#tech-08--what-search-sort-and-time-semantics-are-portable-guarantees) |
| 184 | Deleted accounts remain linkable through retained identifiers and deterministic replacement details. | [FACT-05](#code-established-facts-and-engineering-work), [USER-01](#user-01--is-deletion-an-access-disabling-scrub-or-a-broader-erasure-process), [USER-02](#user-02--which-retention-periods-or-additional-removals-are-required) |
| 185 | Directory disclosure is current evidence, not an approved privacy policy. | [DEC-02](#confirmed-answers), [REVIEW-01](#review-01--approve-the-identified-final-specification-revision) |

### SDD 0007

[Source: 0007-user-deletion.md](sdd/0007-user-deletion.md#open-questions-and-risks)

| Baseline line | Source risk | Disposition |
|---|---|---|
| 180 | Product review must define future disclosure, retention periods, and any complete erasure process. | [DEC-02a](#confirmed-answers), [USER-01](#user-01--is-deletion-an-access-disabling-scrub-or-a-broader-erasure-process), [USER-02](#user-02--which-retention-periods-or-additional-removals-are-required) |
| 181 | Identifier-based replacement preserves linkage. It is not a claim of irreversible anonymity. | [FACT-05](#code-established-facts-and-engineering-work) |
| 182 | Original personal data can remain in history text, Identity records, issued token contents, logs, and backups. | [USER-01](#user-01--is-deletion-an-access-disabling-scrub-or-a-broader-erasure-process), [USER-02](#user-02--which-retention-periods-or-additional-removals-are-required), [TECH-11](#tech-11--how-much-request-and-response-data-may-logs-contain) |
| 183 | Existing directory access permits every recognized role to request deleted accounts. | [DEC-02a](#confirmed-answers) |
| 184 | The current operation lacks a last-Admin safeguard and a deletion-actor audit field. | [USER-03](#user-03--may-an-admin-delete-another-admin), [ROLE-06](#role-06--are-role-notices-and-administrative-audit-required) |
| 185 | Real Identity stamp changes and JWT rejection remain integration-test gaps. | [FACT-10](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 186 | Overlapping login, refresh, role, ban, and deletion requests can affect access or retained state. | [MOD-02](#mod-02--what-access-cutoff-must-bans-and-deletion-provide), [MOD-03](#mod-03--what-result-must-overlapping-restriction-changes-guarantee), [TECH-04](#tech-04--how-are-concurrent-account-transitions-coordinated) |
| 187 | A ban or lift action can still target a deleted account. Neither action restores the removed password or deletion status. | [MOD-01](#mod-01--may-ban-or-lift-actions-target-deleted-accounts) |
| 188 | Restoration, self-service deletion, and legal compliance remain outside the implemented operation. | [USER-01](#user-01--is-deletion-an-access-disabling-scrub-or-a-broader-erasure-process), [USER-04](#user-04--are-self-service-deletion-or-restoration-included) |

### SDD 0008

[Source: 0008-user-moderation.md](sdd/0008-user-moderation.md#open-questions-and-risks)

| Baseline line | Source risk | Disposition |
|---|---|---|
| 283 | Product review must decide future moderation, disclosure, and history-retention policy. | [MOD-04](#mod-04--what-attribution-and-access-should-moderation-history-provide), [MOD-06](#mod-06--are-appeals-or-broader-moderation-policy-included), [USER-02](#user-02--which-retention-periods-or-additional-removals-are-required) |
| 284 | Each ban and lift uses a transaction. The service does not explicitly lock the target or serialize requests. | [MOD-03](#mod-03--what-result-must-overlapping-restriction-changes-guarantee), [TECH-04](#tech-04--how-are-concurrent-account-transitions-coordinated) |
| 285 | The filtered index on `UserId` is not unique. Replacement and lifting select only the latest active row, so duplicate active rows can remain. | [MOD-03](#mod-03--what-result-must-overlapping-restriction-changes-guarantee), [TECH-04](#tech-04--how-are-concurrent-account-transitions-coordinated) |
| 286 | With duplicates, lifting can clear Identity lockout while another active ban row remains. | [MOD-03](#mod-03--what-result-must-overlapping-restriction-changes-guarantee) |
| 287 | Ban, lift, deletion, and role changes can overlap after target and rank checks. | [MOD-03](#mod-03--what-result-must-overlapping-restriction-changes-guarantee), [TECH-04](#tech-04--how-are-concurrent-account-transitions-coordinated) |
| 288 | Refresh issuance can overlap token revocation. The refresh method lacks an independent account-state gate. | [MOD-02](#mod-02--what-access-cutoff-must-bans-and-deletion-provide), [TECH-04](#tech-04--how-are-concurrent-account-transitions-coordinated) |
| 289 | Ban status and Identity lockout can diverge after overlapping operations or separate password-lockout changes. | [MOD-02](#mod-02--what-access-cutoff-must-bans-and-deletion-provide), [MOD-03](#mod-03--what-result-must-overlapping-restriction-changes-guarantee), [AUTH-03](#auth-03--does-successful-recovery-clear-failed-password-lockout) |
| 290 | The service can target deleted accounts. A lift does not restore their password, roles, or deletion status. | [MOD-01](#mod-01--may-ban-or-lift-actions-target-deleted-accounts) |
| 291 | Current account emails change history presentation. They do not provide immutable actor attribution. | [MOD-04](#mod-04--what-attribution-and-access-should-moderation-history-provide) |
| 292 | Nullable end-time order and UTC handling need relational-provider checks. | [TECH-08](#tech-08--what-search-sort-and-time-semantics-are-portable-guarantees), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 293 | An expiry boundary can separate active filtering from `IsActive` response mapping. | [TECH-08](#tech-08--what-search-sort-and-time-semantics-are-portable-guarantees) |
| 294 | Correct-password ban feedback creates a password-correctness distinction during lockout. | [MOD-05](#mod-05--what-feedback-should-a-banned-user-receive-during-login) |
| 295 | Real Identity, rollback-on-failure, JWT rejection, and concurrent-request behavior remain verification gaps. | [FACT-11](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |

### SDD 0009

[Source: 0009-shared-list-queries.md](sdd/0009-shared-list-queries.md#open-questions-and-risks)

| Baseline line | Source risk | Disposition |
|---|---|---|
| 98 | Count and item queries do not share a snapshot transaction. Concurrent writes can change their relationship. | [TECH-07](#tech-07--must-list-totals-and-page-items-share-a-snapshot) |
| 99 | Lowercase matching can depend on the database provider and collation. | [TECH-08](#tech-08--what-search-sort-and-time-semantics-are-portable-guarantees) |
| 100 | Nullable-field and UUID sort behavior can differ between providers. | [TECH-08](#tech-08--what-search-sort-and-time-semantics-are-portable-guarantees) |
| 101 | NUL validation does not cover all resource fields. | [TECH-09](#tech-09--what-uniform-input-validation-contract-is-required) |
| 102 | No explicit enum validator protects `SortDirection` inside the helper. | [TECH-09](#tech-09--what-uniform-input-validation-contract-is-required) |
| 103 | PostgreSQL translation, constraints, and concurrent reads need provider tests. In-memory results do not prove them. | [FACT-11](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |

### SDD 0010

[Source: 0010-api-infrastructure.md](sdd/0010-api-infrastructure.md#open-questions-and-risks)

| Baseline line | Source risk | Disposition |
|---|---|---|
| 142 | Password fields and recovery tokens can enter logs through the paths above. | [DEC-04](#confirmed-answers), [TECH-11](#tech-11--how-much-request-and-response-data-may-logs-contain) |
| 143 | Query strings can contain sensitive data. Response buffering has no explicit size limit here. | [TECH-11](#tech-11--how-much-request-and-response-data-may-logs-contain) |
| 144 | Reverse-proxy address handling can affect the rate-limit partition. This code does not establish a trusted proxy configuration. | [TECH-13](#tech-13--what-are-the-authentication-deployment-prerequisites) |
| 145 | Role assignment does not update the role claims in existing JWTs. See role administration. | [ROLE-02](#role-02--when-do-newly-assigned-permissions-take-effect) |
| 146 | Direct controller tests do not exercise middleware, model binding, or authentication. | [FACT-11](#code-established-facts-and-engineering-work), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 147 | Identity-backed stamp behavior, rate limiting, and all error paths need complete HTTP tests. | [FACT-10](#code-established-facts-and-engineering-work), [TECH-13](#tech-13--what-are-the-authentication-deployment-prerequisites), [TECH-16](#tech-16--which-future-verification-scope-is-approved) |
| 148 | The application has no explicit positive-range validation for the JWT lifetime and session-limit settings. | [TECH-09](#tech-09--what-uniform-input-validation-contract-is-required), [FACT-09](#code-established-facts-and-engineering-work) |
