# Account access — SDD 0002

- Feature: `account-access`
- Status: Draft overall. The user approved the v0.1 recovery delivery design.
- Approved recovery delivery design: Git blob `dc0c39f838664bfe47365e62e6286fc39eced2c1`.
- Recovery message amendment: Use an HTML template and configurable sender, host, and port, as the user directed.
- Pending email amendment: Keep an unexpired pending email for the same account. The user approved removal at expiry.
- PRD: [Account access](../prd/0001-account-access.md)
- PRD source revision: Git blob `9787ddc7f7ecbbfd2139e955bb575ded53bc25fe`.
- Codebase inspected at: `46e2688d4f2d9aaab72f87c24f5f19839593ab3f` (logout and renewal), `4e76979` (baseline), `bcbfe96` (logging), `d7f2bb89` (recovery delivery).
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [Role administration](0003-role-administration.md); [User deletion](0007-user-deletion.md); [User moderation](0008-user-moderation.md); [API infrastructure](0010-api-infrastructure.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

This SDD defines the target design for US-0001 from the [confirmed register](../specification-review.md).
Current code evidence does not approve conflicting behavior.
The PRD and SDD remain Draft. REVIEW-01 has no final approval.
The explicit user bootstrap decision of 2026-12-29 authorizes only first-registration Admin assignment and role-only seeds.
It supersedes only the TECH-14 seed-password policy. Other Draft decisions and unrelated implementation gaps remain unchanged.

[Project standards](0001-project-standards.md) remain binding.
The infrastructure SDD owns shared authentication wiring, Problem Details, safe logging, and deployment prerequisites.
Deletion and moderation SDDs own their restriction transitions and retained-data rules.
The v0.1 recovery design replaces the historical TECH-12 reset-link and synchronous-delivery decisions.
Account-wide logout and bounded replay are post-first-release changes. They do not change v0.1 scope or approve the full PRD or SDD.
The transaction-only scope supersedes the earlier concurrency and retry design for login, logout, and renewal.
The accepted [task #35](https://todo.laufin.xyz/tasks/261) decisions approve the affected login boundary only.
The user-approved task #38 applies the same single-attempt scope to password change and reset.
It preserves the later task #32 background email design and `IPasswordResetTokenSender` boundary.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Assign Admin only to the first successful registration; seed roles only. | No known account or password exists. Any existing account prevents automatic elevation. | Explicit user bootstrap decision, 2026-12-29; supersedes only TECH-14 seed-password policy. |
| Make one registration attempt, without automatic retries. | A pre-commit EF concurrency failure returns the existing safe 409. The client can submit a new request. Other account retry policies remain unchanged. | Explicit user registration simplification decision, 2026-12-29. |
| Keep PostgreSQL, EF Core, Identity, JWT, and account-wide security stamps. | Current account state supplies revocation. Separate logical sessions, `sid`, and an external session cache are excluded. | TECH-01. |
| Log out the authenticated account everywhere. | Stamp rotation and all-active refresh revocation replace current-session-only logout. No refresh-token body is required. | TECH-02; DEC-03a. |
| Remove count-based limits entirely. | Expiry and rate limiting remain. A sixth login causes neither rejection nor eviction. | AUTH-09; DEC-40. |
| Keep 15-minute access and sliding seven-day refresh lifetimes. | Renewal has no separate absolute maximum session age. | DEC-05, DEC-05a; AUTH-07. |
| Bound replay detection by original token expiry. | Retained rows must not permit indefinite termination of later access. | AUTH-08. |
| Use one ordinary transaction for login. | Successful Identity changes and refresh storage commit together. Failed-password state commits before authentication failure. No retry or stronger cross-request ordering applies. | Accepted task #35 login scope. |
| Use an ordinary transaction for logout, replay termination, and rotation. | Required writes commit together. This change adds no retry or cross-request ordering. | Post-first-release logout and renewal decision. |
| Commit related writes atomically. | Default-role or credential failures cannot leave partial registration. Cleanup cannot hide committed rotation success. | TECH-15. |
| Use one password policy and separate registration conflicts. | Length is 8–128 without truncation. Explicit duplicate-email disclosure remains intentional. | DEC-06; AUTH-05. |
| Use eligible-account email recovery without separate confirmation. | Reset clears only failed-password lockout. Change and reset terminate all sessions. | AUTH-01–AUTH-04. |
| Save recovery email before responding. Send through Brevo SMTP with MailKit in a background job. | A send does not delay the HTTP response. The email contains a code, not a link. | v0.1 recovery design; user-selected MailKit. |
| Remove pending email during account deletion. | Deletion removes queued recovery credentials without waiting for a send. | User-selected deletion exception; [deletion inventory](0007-user-deletion.md#deletion-inventory-and-invariants). |
| Use uniform responses and keep credentials secret except for the disabled-email fallback. | The fallback deliberately exposes a usable code to operators. SMTP failures do not select it. | TECH-10, DEC-04, and the v0.1 recovery design. |
| Defer provider and full HTTP verification. | These checks remain unexecuted. | [SDD 0014](0014-integration-test-policy.md#account-access). |

## Components and data

### Service boundary

[AuthController](../../src/Unrolld.Api/Controllers/AuthController.cs) calls [IAuthService](../../src/Unrolld.Business/Interfaces/IAuthService.cs).
[AuthService](../../src/Unrolld.Business/Services/AuthService.cs) coordinates Identity and `AppDbContext` directly.
`IAuthContext` supplies the authenticated `sub`; request fields cannot select the actor.
The target service contract removes the refresh request parameter from logout.
Database operations require cancellation support under SDD 0001.
`AuthResponseMapper` maps the exact issued JWT expiry. `UserMapper.ToEntity` constructs registration accounts.
All auth actions forward request cancellation. Supported EF calls use that token within existing transaction boundaries.
Check cancellation before Identity writes without token parameters and before successful multi-write commits.
Reset keeps password, stamp, failed-password state, and refresh revocation in its existing transaction.
Login and password change commit counted failed-password accounting with `CancellationToken.None` before returning the authentication error.
Auth starts use Debug logs. Completed outcomes use Information logs with only the operation name and outcome.
Recovery uses the same accepted outcome for eligible and ineligible accounts. Queue and console fallback behavior remain unchanged.
Exception diagnostics and Production masking remain separate.

### Identity and refresh records

`User` remains an Identity account with `long` identifiers, `CreatedAt`, and `DeletedAt`.
Identity still maps this entity to `AspNetUsers`.
Its security stamp controls account-wide access revocation.
Its EF concurrency state orders conflicting writes; a concurrency revision is not an access-token revocation stamp.
Role assignment can advance concurrency state without invalidating issued access claims.

[RefreshToken](../../src/Unrolld.Data/Entities/RefreshToken.cs) retains its account relationship, token hash, timestamps, and revocation reason.
Generate refresh secrets from 64 random bytes. Return the Base64 secret only to the client.
Store its lowercase SHA-256 hexadecimal hash, never the raw secret.
Keep the unique hash index and required account relationship.
Do not add logical-session records, `sid`, token-family sessions, or an external session cache.

The target requires database uniqueness for normalized usernames and normalized email addresses.
Use Identity normalization consistently with the unique indexes.
Map expected uniqueness conflicts to separate username and email 409 errors.
Identity validation alone does not protect concurrent registration.

### Settings and validation

| Setting or input | Target |
|---|---|
| Access lifetime | Default: 15 minutes. Validate a positive integer and a usable expiry date at startup. |
| Refresh lifetime | Default: seven days from each issuance. Validate a positive integer and a usable expiry date at startup. |
| Session-count setting | Remove `MaxActiveSessionsPerUser` and its eviction logic. Do not replace it with another count cap. |
| Passwords | 8–128 characters, without truncation. Newly set passwords require uppercase, lowercase, digit, and special character. |
| Failed-password lockout | Five failed attempts and a 15-minute duration. Count login and current-password failures through Identity. |
| Reset-token lifetime | One hour, using Identity token services. |
| `UserName` | Required; maximum 256 characters, with existing Identity character and normalization rules. |
| `Email` | Required where applicable; valid email format and maximum 256 characters, aligned with storage. |
| Text validation | Reject NUL and overlong mapped fields before persistence. Do not silently trim passwords. |
| Authentication limiter | One API instance; ten requests per minute per trusted client IP, without a queue. |

Apply password length bounds to registration, login, current-password verification, change, and reset.
Enforce new-password strength through the shared Identity policy.
Do not invent a legacy-password exception or truncate an existing password to fit.

### Account concurrency and atomic writes

Keep one transaction for each logout, replay termination, and successful rotation.
Use the same scoped `AppDbContext` for the Identity stamp write and the refresh-token writes.
Follow `BansService.BanUserAsync`: check the `UserManager.UpdateSecurityStampAsync` result and use `RefreshTokenHelper.RevokeAllActiveAsync`.
Logout and replay call the same termination operation. Report success or a replay 401 only after commit.
A required stamp or revocation write failure returns a safe failure without committing a partial termination.

Do not add an account coordinator, custom Identity store, `WriteRevision`, or automatic retry.
This change does not order two simultaneous uses of one token or issuance that overlaps termination.
Password change and reset each use a separate ordinary, single-attempt transaction.
Moderation and deletion transitions remain outside this account-write scope.
Login uses one transaction on the same scoped `AppDbContext` as the Identity stores.
Begin it before `PasswordSignInAsync`. Check its native result before generating credentials.
Commit successful Identity changes and refresh storage before returning the response.
Commit intended failed-password and lockout changes before throwing the authentication failure.
A required write or commit failure must not expose credentials or cookies or leave a partial successful change.
Keep the existing exception diagnostics. Do not add a custom store, coordinator, or automatic retry.
The broader cross-request guarantees remain deferred. Existing `ConcurrencyStamp` mapping does not establish these guarantees.

Registration commits account creation, checked Admin or User assignment, and credential persistence together.
After complete request and normalized-field validation, use one transaction and one registration attempt.
Create a fresh user. Do not add a retry loop or clear tracking for retries.
Load the tracked seeded Admin role, change its `ConcurrencyStamp`, and save before `Users.AnyAsync`.
Identity maps this role stamp as an EF concurrency token. Keep the persisted stamp-write pattern from `UserTrackingHelper.TrackForWriteAsync`.
Use the existing single-attempt `DbUpdateConcurrencyException` to `ConflictException` mapping.
The role write orders registrations even when no user exists. Keep the transaction through membership, token persistence, and commit.
Check all users without deletion, lockout, ban, or membership filters. Assign only Admin if none exist; otherwise assign only User.
A failed role result raises `BusinessValidationException`. All failed registration writes roll back and leave the initial assignment available.
On a pre-commit `DbUpdateConcurrencyException`, log the exception without request values.
Dispose the transaction to roll back before reading current committed account data.
Check normalized username first, then normalized email, with `AsNoTracking` queries.
Return the corresponding duplicate conflict if found; otherwise return `ConflictException(AccountChangedConcurrently)`.
Do not retry automatically.
Keep commit outside this catch. Do not retry commit failures. Do not add raw SQL, process locks, coordination tables, or automatic promotion of existing accounts.
Check all required Identity write results. A failed-password response must not erase a counted attempt.

The [deletion SDD](0007-user-deletion.md) owns shared coordination for the last working Admin across affected accounts.
Role assignment and relevant account transitions must participate in that coordination.
Per-account revisions alone cannot protect a cross-account Admin invariant.
No handwritten SQL or process-local lock may replace the selected persistent coordination.

## Contracts and access control

### Requests and responses

All operations use POST. All listed body fields are required.
Logout has no required body and no refresh-token dependency.

| Route | Body fields | Access | Success |
|---|---|---|---|
| `api/auth/register` | `UserName`, `Email`, `Password` | Anonymous | 201 with `AuthResponse`. |
| `api/auth/login` | `UserName`, `Password` | Anonymous | 200 with `AuthResponse`. |
| `api/auth/refresh` | `RefreshToken` | Anonymous | 200 with `AuthResponse`. |
| `api/auth/forgot-password` | `Email` | Anonymous | Generic empty 200 when the recovery request succeeds. |
| `api/auth/reset-password` | `Email`, `Token`, `NewPassword` | Anonymous | Empty 200 after successful reset. |
| `api/auth/revoke` | None required | Authenticated | 204 after account-wide termination commits. |
| `api/auth/change-password` | `CurrentPassword`, `NewPassword` | Authenticated | 204 after change and termination commit. |

`AuthResponse` contains `AccessToken`, `RefreshToken`, and `ExpiresAt`.
Map response `ExpiresAt` from the issued JWT's `ValidTo`. It has the same seconds precision as the `exp` claim.
Do not calculate a second expiry from the clock.
Do not add session identifiers, account profiles, or a client-selected actor.
The auth limiter applies to every listed endpoint.
Already-invalid bearer requests need not become successful anonymous logout requests.
The [web frontend SDD](0046-mobile-web-frontend.md#browser-session-restore) defines browser cookie issuance and session restore. Other API clients continue to use the same bearer and refresh-token contracts.

### Registration and login

Registration uses the independent username and email. It does not require separate email confirmation.
Retain duplicate-username precedence when Identity reports both duplicate conditions.
After a concurrent role-stamp conflict rolls back, classify known normalized collisions from current committed data.
Username takes precedence over email. Independent contenders retain the safe account-changed 409.
The client can submit a separate request.
Never return credentials after failed default-role assignment or an uncommitted account operation.

Login uses username lookup, without an email fallback.
Check current deletion and ban state before Identity sign-in. This also prevents an Identity cookie for a restricted account.
Use Identity sign-in for eligible accounts and preserve failed-password lockout and two-factor behavior.
Keep successful-login cookies. They remain pending response headers until commit and response delivery.
The existing exception middleware clears pending headers on failure. Do not start the HTTP response before commit.
Wrong passwords receive generic 401 failure, including for locked or banned accounts.
Only correct passwords permit ban reason and temporary end or permanent-ban information.
This password-correctness distinction is an accepted trade-off under MOD-05.
Temporary-ban expiry or lift permits a later eligible login; it does not revive revoked credentials.

### JWT validation

Retain `sub`, `email`, `username`, `jti`, `stamp`, and role claims.
Use HMAC-SHA256, explicit algorithm validation, issuer and audience validation, disabled inbound mapping, and zero clock skew.
Validate against current committed account state for every authentication.
Reject missing accounts, deleted accounts, active bans, missing required claims, and mismatched security stamps.
Do not use stale cached state or a lagging replica to weaken the termination boundary.
Existing JWT role claims remain unchanged after additive assignment.
New login and refresh read current memberships.

After account-wide termination commits, a subsequent authentication with terminated credentials fails.
The JWT event checks the stored account and stamp and uses the current active-ban query.
Requests already executing are not cancelled. This design gives no stronger ordering guarantee for overlapping issuance.

### Renewal and revocation

A refresh record is usable only when unrevoked and strictly before `ExpiresAt`.
Refresh additionally checks current account eligibility, including bans and deletion.
Successful rotation atomically marks the original record `Rotated` and persists its replacement.
The replacement receives a fresh seven-day expiry without an absolute session-age deadline.
Count-based eviction is forbidden.

If a `Rotated` credential is replayed before its original expiry, terminate account-wide access.
Change the security stamp and revoke all active refresh credentials in one committed operation.
Commit that termination before returning the replay-detected 401.
Do not throw inside a rollback boundary that would undo termination.
If termination cannot commit, return a safe failure without claiming successful account-wide revocation.
Retain the original rotated record through its original expiry, including after later account-wide revocation.
Do not overwrite its replay reason or original expiry during bulk revocation.
At or after original expiry, reject reuse without changing the account stamp or revoking later credentials.

Logout gets the account ID from `IAuthContext`.
It changes that account's stamp and revokes all active refresh records atomically.
It requires no refresh-token body or ownership lookup for a supplied credential.

After rotation commits, clean at most one batch of ten stale records for the same account, in ID order.
Stale records are expired records or revoked records without the `Rotated` reason.
Never remove unexpired rotated records. A later successful renewal can attempt cleanup again.
If cleanup fails, return the committed response. Log the failure without credential values in structured operation fields.
Keep full diagnostic exception messages and stacks. Do not treat a required write or commit failure as a cleanup failure.

### Password change and recovery

Password change retains authenticated access, Identity password validation, and current-password checks.
Start its transaction before the Identity current-password check, which can save a counter reset.
Commit intended wrong-password accounting before returning the conventional authentication error.
Success changes the password and security stamp and revokes all active refresh credentials, including the caller's renewal rights.
Return no replacement credentials. The user must sign in again.

Recovery lookup uses normalized email and never bypasses ban or deletion restrictions.
Check eligibility for both recovery requests and reset completion.
Failed-password lockout alone does not exclude reset.
A successful reset clears its failed-access count and failed-password lockout only.
Ban and deletion remain independent checks even when Identity lockout fields overlap.
Validate reset password policy through the normal Identity validators before account lookup or token checks.
Use an account without stored identity for this policy check, as the configured validators use password rules only.
Use the existing normalized-email lookup and independent deletion and active-ban guard at reset completion.
In one transaction, check the Identity reset, failed-counter reset, and lockout-clear results.
Commit the password, stamp, failed-password state, and active refresh revocation together.
Any required write failure rolls back all successful changes, including pre-check writes for password change.
Do not add retries, a coordinator, sessions, or stronger cross-request ordering.
Earlier token generation does not authorize a later restricted reset.

### v0.1 recovery delivery

#### Request and storage

1. Keep the `forgot-password` route, request validation, and normalized Identity lookup. Check deletion and active bans before generating a code. Failed-password lockout alone does not prevent recovery.
2. Keep `IPasswordResetTokenSender`. Pass the account, token, and UTC expiry to the selected implementation. Calculate expiry from the time immediately before token generation and the configured Identity token lifespan. `ConsolePasswordResetTokenSender` logs the token when disabled. `EmailPasswordResetTokenService` queues it when enabled.
3. Add a `PendingEmails` table with a generated `long` key, recipient account ID, protected recovery token, UTC expiry, and nullable last-attempt time. Use the existing DataProtection provider with a dedicated purpose. Do not copy the email address into the table.
4. Use `UserTrackingHelper` to write the account row in the same transaction as the queue insert. Recheck active bans. Keep an unexpired pending email unchanged. At or after expiry, delete the old row and insert the new email in the same transaction. The account-row write prevents duplicate queue inserts and inserts after account deletion commits. Do not rotate the security stamp or add automatic retries.
5. Return the same empty HTTP 200 for valid requests regardless of account existence, eligibility, or the queue-write result. Pass handled queue-write exceptions to the logger. Do not add credential values or recipient addresses to the log message. No SMTP call runs in the request.

#### Background delivery

- Reuse the scope and schedule pattern of `NotificationCleanupJob` and [SDD 0028](0028-scheduled-jobs.md). Register the recovery job with `AddJobs()` and use `QueuedEmailService` for each run.
- When Brevo is disabled, exit before resolving the email service or opening a connection.
- Start after migrations. Run immediately, then wait 15 seconds after each run. Process at most 10 entries per run with a 30-second run limit. Pass cancellation to database and SMTP operations.
- In one scope per run, select pending rows in least-recently-attempted order, with never-attempted rows first and ID as the tie breaker. Record an attempt before sending so a repeatedly failing row does not hold up later rows.
- Resolve the current account address. Skip banned accounts until eligible. Account deletion removes that account's rows in the existing deletion transaction. Do not send for a deleted account or an account without an address. Do not hold a database transaction open during SMTP.
- Use `BrevoEmailService` with MailKit. Require STARTTLS and standard certificate validation for the configured relay. Authenticate with the resolved credentials.
- Use the configured sender and a fixed Ukrainian subject. Render the escaped Identity token in the Ukrainian HTML template with inline styles. Embed the Unrolld PNG as a MIME resource. Keep the plain-text token. Neither format has a link or an external image.
- Check expiry before SMTP. Delete a row at or after its expiry without sending it, including for banned accounts.
- Delete the row after MailKit reports SMTP acceptance. A disconnect error after acceptance does not make the send fail.
- Keep the row on failed, uncertain, or cancelled sending. Retry only before expiry. Pass delivery and job exceptions to the logger. Exception details can include SMTP responses and recipient addresses. Do not add message bodies or credentials to log messages. A failed attempt does not use the console fallback.

#### Configuration and logs

| Input | Rule |
|---|---|
| `Email__Brevo__Enabled` | A missing value is `false`. If false, ignore other Brevo inputs. Do not read credential files or connect. |
| `Email__Brevo__Username` or `Email__Brevo__UsernameFile` | When enabled, use exactly one nonempty username value or a readable runtime file. |
| `Email__Brevo__Password` or `Email__Brevo__PasswordFile` | When enabled, use exactly one nonempty password value or a readable runtime file. |
| `Email__Brevo__Sender` | Sender email address. Default: `no-reply@unrolld.app`. |
| `Email__Brevo__Host` | SMTP relay host. Default: `smtp-relay.brevo.com`. |
| `Email__Brevo__Port` | SMTP relay port, from 1 to 65535. Default: `587`. |

Use Business options and startup validation. Resolve each credential independently, and allow a direct input for one and a file for the other.
Reject a conflict, missing or blank content, or an invalid or unreadable file. Report the affected input without its value or raw exception.
Remove trailing LF or CRLF from file content. Do not trim directly supplied values. Never load files for disabled Brevo.
Validate the sender, host, and port at startup when Brevo is enabled. Keep the subject and schedule fixed in code.
The [NixOS options](0026-nixos-deployment.md#recovery-email) use the same defaults and accept credentials only through runtime files.

Keep the Production formatter's default masking. Exempt only the structured `Token` field for the console fallback's category and event ID.
Keep masking its `Email` field. Keep the existing scope and unrelated-event masking.
Emit the fallback event at `Warning`. Apply normal log filtering without a category override.
Keep `SkipBodyLogging` for the reset endpoint.
Task #38 also structurally masks valid JSON bodies as a separate safeguard.
Mask sensitive property values at every object and array depth, including current and new passwords and reset tokens.
Decode JSON property names before matching, without case sensitivity. Replace the complete sensitive value.
Keep bounded JSON parsing. If parsing rejects a request declared as JSON, log only `[JSON body omitted]` for its body.
Use `HasJsonContentType` to identify JSON requests. Keep the existing fallback for non-JSON requests and responses.
Keep full diagnostic exception messages and stacks.
Do not change the Production formatter or its disabled-email fallback exception.

### Error responses and secret protection

Use the infrastructure Problem Details contract with `application/problem+json`, `status`, `title`, `type`, and `traceId`.
Preserve meaningful 400, 401, 403, 404, 409, 429, and generic 500 distinctions where applicable.
Validation, bearer challenges, authorization failures, and rate-limit rejection use the same envelope.
Password validation may include safe field errors, never supplied values.
Apply recovery password-policy validation independently of account lookup, so field errors cannot disclose account existence or token validity.
Recovery errors must not expose existence, eligibility, tokens, SMTP details, or internal exceptions.

[Shared logging](0010-api-infrastructure.md#request-logging) defines the Production formatter and its limits.
DEC-04 requires password and recovery credential secrecy except for the deliberate disabled-email fallback.
This requirement covers application, proxy, notification, exception, and analytics output. Administrative audit stays separate.

## Migration and rollout

The logout contract changes. Credential storage and token lifetimes stay the same.
The logout and renewal design needs no schema migration. Normalized-email uniqueness and future concurrency state remain outside its scope.
Add an EF-generated migration that makes the existing `EmailIndex` unique. Preserve the applied migration history and `UserNameIndex`.
The migration changes no account data. Unresolved normalized-email duplicates cause index creation to fail and leave the preceding schema and data unchanged.
Assess existing normalized-email duplicates before rollout. No live data inspection or migration is authorized by this change.
Do not silently merge accounts, erase registrations, or select a duplicate-repair policy.
Migration rollout must stop on unresolved incompatible data rather than weaken uniqueness.

Remove the session-count setting from options and configuration.
Existing refresh hashes and account stamps remain usable under the selected design.
No `sid` migration or forced sign-in is required solely for the rejected session architecture.
Assess other credential incompatibilities separately.
Historical passwords outside 8–128 require an operational migration assessment without truncation or an invented policy exception.
The new logout contract changes client behavior: call the authenticated route without supplying a refresh token.
Older one-token logout expectations are not a compatibility guarantee.

TECH-13 requires one API instance, durable DataProtection keys, protected JWT signing keys, HTTPS, and trusted proxy handling.
Do not claim that repository configuration proves these deployment prerequisites.
Keep startup migrations. Seed only Admin, Moderator, and User roles, without an account, membership, or password.
Update the unreleased seed migration under [SDD 0038](0038-numeric-entity-identifiers.md); no existing database conversion is required.
Keep its migration identity. Do not delete existing accounts or add a data-delete migration.
Initialized development databases need recreation to use the changed seed policy. No live database action is authorized.
Register the intended initial Admin before public access. No separate bootstrap credential or configuration is required.
Add the pending-email table in an EF Core migration. Apply it through the existing startup migration path.
Preserve the token lifetime and persistent DataProtection keys. Do not add a client route, reset link, or live provider setup.

## Requirements coverage and verification

The target checks for `US-0001-AC-01` through `US-0001-AC-24` are in [SDD 0014](0014-integration-test-policy.md#account-access).
Extend the HTTP and PostgreSQL credential tests for AC-04, AC-05, AC-07, AC-11, AC-13, AC-19, and AC-21.
Check two sessions on one account and a session on a different account. Check access and renewal after committed termination.
Check the original expiry boundary, an explicitly revoked record, rollback, cleanup failure, and exact JWT expiry mapping.
For AC-17, verify sequential cutoff only. Overlapping requests are outside this scope.
For v0.1, test the HTTP and PostgreSQL queue with a controlled SMTP transport and the existing job clock.
Test startup with direct, file, and mixed credentials, and with invalid enabled settings. Test that disabled mode reads no credential files.
Check that the NixOS module loads the runtime files only when enabled. Verify the Production fallback and unrelated token masking.
Use disposable mail data. Do not send through Brevo or to a real recipient without separate authorization.

### Current implementation evidence

The table records the account-access implementation. The infrastructure and validation rows retain baseline findings.

| Source | Observed implementation and target gap |
|---|---|
| [AuthService](../../src/Unrolld.Business/Services/AuthService.cs), `RegisterAsync`. | Registration uses one transaction, checked membership, and an Admin-role stamp write without automatic retries. Focused PostgreSQL tests cover initial assignment and rollback. |
| `AuthService.LoginAsync`. | Checks deletion and active bans before Identity sign-in. Uses one transaction for sign-in and refresh storage. Commits intended failed-password state before authentication failure. Ban and lockout details require a correct password. |
| `AuthService.RefreshTokenAsync`. | Checks expiry before replay. Commits rotation before bounded cleanup. Overlapping operations are not coordinated. |
| `AuthService.LogoutAsync`; [AuthController](../../src/Unrolld.Api/Controllers/AuthController.cs). | Accepts no logout body. Changes the stamp and revokes active refresh tokens in the same transaction as for replay termination. |
| `AuthService.ForgotPasswordAsync` and `ResetPasswordAsync`. | Both paths check bans and deletion. Reset validates password policy before lookup and commits password, stamp, failed-password state, and revocation together. |
| `AuthService.ChangePasswordAsync`. | The transaction includes the Identity password pre-check. Wrong-password accounting commits before the authentication error. |
| `AuthService.GenerateAuthResponseAsync`; [AuthResponseMapper](../../src/Unrolld.Business/Mappers/AuthResponseMapper.cs). | JWT issuance reads current roles. Refresh secrets are hashed. No count cap applies. Response expiry matches the issued JWT. |
| [Identity settings](../../src/Unrolld.Data/Extensions/ServiceCollectionExtensions.cs), lines 20–38. | Configures password strength, five failures, 15-minute lockout, and one-hour reset lifetime. Request models enforce the 8–128-character password bounds. |
| [Auth request models](../../src/Unrolld.Business/Models/Auth/RegisterRequest.cs); related login, reset, change, and recovery models. | DataAnnotations enforce password bounds, mapped text limits, and NUL rejection. `RequestValidationHelper` checks normalized identity limits before database access. This is an existing baseline, not new work in the cancellation and mapping change. |
| [Model snapshot](../../src/Unrolld.Data/Migrations/AppDbContextModelSnapshot.cs), `User` mapping. | Username and normalized email have unique indexes. Account `ConcurrencyStamp` is mapped, without complete coordinated-path evidence. |
| [RefreshTokenConfiguration](../../src/Unrolld.Data/Configurations/RefreshTokenConfiguration.cs); [RefreshTokenHelper](../../src/Unrolld.Business/Helpers/RefreshTokenHelper.cs). | Hash index is unique. Bulk revocation updates active refresh rows only. No explicit shared concurrency protocol exists. |
| [Bearer events](../../src/Unrolld.Api/Auth/ProblemDetailsJwtBearerEvents.cs). | Checks the stored stamp and independently rejects deleted or banned accounts. |
| [ConsolePasswordResetTokenSender](../../src/Unrolld.Business/Services/ConsolePasswordResetTokenSender.cs); [business registration](../../src/Unrolld.Business/Extensions/ServiceCollectionExtensions.cs). | Disabled email logs a usable token with masked recipient details. Enabled email uses `EmailPasswordResetTokenService` and the background queue through `IPasswordResetTokenSender`. |
| [Request logging](../../src/Unrolld.Api/Middleware/RequestLoggingMiddleware.cs). | Structurally masks sensitive values in valid JSON Debug bodies. Suppresses parser-rejected JSON request bodies. Retains non-JSON and response fallback behavior, endpoint exclusions, raw queries, and full exception diagnostics. |
| [Authentication setup](../../src/Unrolld.Api/Extensions/AuthenticationExtensions.cs); [JWT options](../../src/Unrolld.Business/Configuration/JwtSettings.cs). | Uses shared DI options, startup lifetime validation, and a 32-byte UTF-8 key minimum in all environments. Rejects the development-key marker outside Development. Keeps explicit JWT validation and zero skew. |
| [Rate limiting](../../src/Unrolld.Api/Extensions/RateLimitingExtensions.cs); [Program](../../src/Unrolld.Api/Program.cs). | Registers ten-per-minute/IP limiting without a queue and startup migrations. Proxy correctness and deployment keys remain unverified. |

### Existing test definitions and limits

[AuthServiceTests](../../tests/Unrolld.Business.Tests/Services/AuthServiceTests.cs) substitutes `UserManager`, `SignInManager`, and notifications.
Its context is a substitute, not an EF InMemory database.
Unit cases cover validation order, Identity result mapping, missing accounts, lockout disclosure, recovery delegation, and password-proof failures.
[Auth integration tests](../../tests/Unrolld.IntegrationTests/Auth/) check real credentials, persistence, expiry, restart, and credential logging.
These tests do not prove every target account-write guarantee.
Task #38 adds a nonzero failed-counter baseline to password-change fault tests.
Reset fault tests use real provider tokens through a test-only sender and check fresh PostgreSQL state.
They cover revocation, counter, lockout, and commit failures, plus successful reset during failed-password lockout.
Restriction tests use unchanged security stamps to check deletion and active bans independently.
JSON tests use synthetic credentials and check structural masking without printing their values.
[AuthControllerTests](../../tests/Unrolld.Api.Tests/Controllers/AuthControllerTests.cs) directly calls actions with a substituted service.
Its revoke test checks delegation to account-wide logout. The HTTP tests verify bodyless logout and committed credential termination.

[Registration uniqueness tests](../../tests/Unrolld.IntegrationTests/Auth/RegistrationUniquenessTests.cs) check database enforcement, a clean upgrade, and migration failure on duplicates without data loss.
[Account access tests](../../tests/Unrolld.IntegrationTests/Auth/AccountAccessTests.cs) check concurrent duplicate classification and the generic conflict for independent contenders.
[Bootstrap tests](../../tests/Unrolld.IntegrationTests/Auth/BootstrapTests.cs) cover sequential and concurrent initial registration, rollback, and existing ordinary accounts without an Admin.
[Seed tests](../../tests/Unrolld.IntegrationTests/Auth/SeedTests.cs) cover role-only seeds and registered Admin credentials across restart.
The unit definitions alone do not prove PostgreSQL rollback, uniqueness races, real Identity persistence, authorization, automatic validation, middleware, or HTTP content types.
HTTP tests cover lockout counters, username normalization, security-stamp rejection, cookies, and inherited two-factor behavior.
Focused login tests inject refresh-save and pre-commit failures after a real failed-password count.
Fresh PostgreSQL contexts check rollback and successful retry. Failed responses contain no credentials or cookies.
A native Identity counter-reset failure prevents credential issuance.
No external-login or two-factor feature is added by those checks.

## Open questions and risks

### Recovery delivery limits

No link or client token handoff is part of v0.1.
A crash after SMTP acceptance and before row deletion can cause a duplicate email. SMTP acceptance does not guarantee mailbox receipt.
A code can expire after an SMTP attempt starts, including while a relay holds the message. The queue checks expiry before it starts each send.
A send already started when a ban or deletion commits cannot be recalled. A later attempt uses current account state.
When Brevo is disabled, protect access to logs that contain usable recovery codes.

### Known implementation gaps

Task #38 covers atomic password change and reset, independent reset restrictions, and JSON body masking.
Storage-aligned auth and catalog validation is an implemented baseline. The cancellation and mapping change does not reopen validation rules.
Login checks the native sign-in result. Identity checks counter-reset and failed-attempt results.
In ASP.NET Core 10.0.15, the internal password-rehash update does not pass its `IdentityResult` to the caller.
The login transaction includes those writes, but this change does not replace that native result handling.
Complete account concurrency participation and last-working-Admin coordination are not established by existing transaction code.
Normalized-email duplicates and legacy password incompatibilities require rollout assessment.
Production console masking does not prove DEC-04. Other environments, raw HTTP values, and exception text can still expose credentials.
Cancellation cannot interrupt Identity methods without token parameters. The cancellation and mapping alignment preserves the earlier transaction boundaries. Successful multi-write operations check cancellation before commit; counted failed-password accounting commits without request cancellation.

### Verification and operational limits

Other provider races, complete Identity and HTTP behavior, and deployment key persistence remain unverified.
No exploit, successful SMTP delivery, production configuration, or live-account remediation is claimed.
Public registration before the intended initial Admin registers can give another registrant Admin access.
REVIEW-01 has no final document approval.

## Implementation sequence

Logout and renewal do not depend on the separate account-access corrections.

1. Add the shared termination operation and remove the logout request body.
2. Apply the original expiry check before replay termination. Keep the existing successful rotation transaction.
3. Check current restrictions in login, refresh, and JWT validation.
4. Bound post-commit cleanup and map `ExpiresAt` from the issued JWT.
5. Verify the logout and renewal criteria with the existing account-access test infrastructure.
