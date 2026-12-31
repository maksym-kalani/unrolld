# Account access — PRD 0001

- Feature: `account-access`
- Status: Draft overall. The user approved the v0.1 recovery delivery revision.
- Approved recovery delivery revision: Git blob `17bcff5115db4b684fe77bf1f4bc1014955419cd`.
- Recovery deletion amendment: The user approved removing pending recovery emails in the account-deletion operation.
- Recovery message amendment: The user selected an HTML template and configurable sender, relay host, and relay port.
- Pending email amendment: Keep at most one pending recovery email per account. The user approved removal at expiry.
- Related PRDs/SDDs: [Account access SDD](../sdd/0002-account-access.md); [Role administration](0002-role-administration.md); [User deletion](0006-user-deletion.md); [User moderation](0007-user-moderation.md).

## Problem and desired outcome

Users need secure account access and email password recovery.
They must be able to end account access on all devices.
These requirements define target behavior, not acceptance of current implementation gaps.

## Users and scenarios

**US-0001:** As a user, I want to create and manage account access so that I can use the product.

- A new user registers with a username, email address, and password.
- A returning user logs in with a username and password.
- A user renews access or logs out on all devices.
- A user changes a known password or recovers access through email.

## Scope

Registration, login, sliding access renewal, account-wide logout, password changes, and email password recovery belong to this story.
Restriction effects follow the linked deletion and moderation stories.
[Task #32](https://todo.laufin.xyz/tasks/193) covers v0.1 recovery delivery and eligibility checks before delivery.
It does not change reset completion or password changes.
The user-approved [task #38](https://todo.laufin.xyz/tasks/264) covers those operations and valid JSON credential masking.
It uses single-attempt atomic writes without automatic retries or stronger cross-request ordering.
The later task #32 background email design and disabled-email log fallback remain unchanged.

## Non-goals

- Login through external identity services.
- Changes to usernames or email addresses.
- Separate email confirmation.
- A recovery user interface, reset-page address, or recovery link.
- Mobile push, campaign email, oneshot email, and invitation email in the v0.1 recovery delivery change.
- Per-device logout, session-count limits, or an absolute maximum session age.
- Role administration or changes to moderation and deletion policy.

## Business rules

- Registration requires an independent username, an email address, and a password.
- Usernames and email addresses must be unique, including during simultaneous registration.
- Duplicate usernames and duplicate email addresses have separate registration errors, including simultaneous requests. The username error takes precedence when both conflicts are known.
- No account or password is seeded. Migrations seed only the Admin, Moderator, and User roles.
- The first successfully registered account receives only Admin membership. Later registrations receive only User membership.
- Any existing account prevents this initial Admin assignment, including deleted or disabled accounts and accounts without an Admin.
- Existing accounts are never automatically promoted. Restart preserves credentials and memberships.
- Registration creates the account, its selected membership, and access credentials together, or creates none.
- Concurrent registrations produce exactly one initial Admin. A conflicting registration can return HTTP 409 without an account or credentials.
- Registration makes one attempt, without automatic retries. The client can submit a new request after a conflict.
- Failed registration does not consume the initial Admin assignment.
- Login uses the username, without a separate email-login option.
- Successful login changes and renewal-credential storage commit together before credentials or cookies reach the client.
- A required login write failure leaves no partial successful change. A failed Identity result prevents credential issuance.
- A wrong-password response preserves its intended failed-password count or lockout change.
- Passwords contain 8–128 characters, with uppercase, lowercase, a digit, and a special character.
- Apply this password policy consistently. Never truncate passwords.
- Five failed password attempts cause a 15-minute failed-password lockout.
- Reveal lockout or ban details only after a correct password check. Wrong passwords receive a generic login failure.
- Throttle authentication attempts.
- Access credentials last 15 minutes. Each successful renewal provides a new seven-day renewal credential.
- Sliding renewal has no separate absolute maximum age. Expiry and account-wide termination still apply.
- No active-credential or concurrent-login count limit applies. A sixth login does not evict earlier credentials.
- Renewal replaces its previous credential. Reuse ends account-wide access until that credential's original expiry.
- After the original expiry, old-credential reuse fails without terminating later account access.
- Authenticated logout ends access on all devices for the authenticated account.
- Logout requires no renewal credential and cannot select another account.
- After termination completes, subsequent authentication and renewal fail for terminated credentials. Already executing requests are not cancelled.
- Password changes require the current password.
- Successful password changes and resets end all account sessions, including the current session. The user must sign in again.
- Password changes, reset effects, and credential termination succeed together or leave no partial successful change.
- A failed password-change write preserves the earlier failed-password count. A wrong current password still counts as a failed attempt.
- Reset password-policy errors do not depend on account eligibility or recovery-token validity.
- When recovery email is enabled, send a code to the eligible account's email address. Provide an HTML message and a plain-text alternative. Do not include a link or page address.
- Save the email for later delivery. The request does not wait for the send, and success does not guarantee mailbox receipt.
- If the account already has a pending recovery email with an unexpired code, keep it unchanged. A later request can replace an expired email with a fresh one.
- Retry a failed or cancelled send only while the code has not expired. Remove the email after SMTP acceptance, at expiry, or during account deletion.
- When recovery email is disabled or unset, record a usable recovery code in the service log, including in Production. Do not attempt email delivery.
- A failed send does not activate the log fallback. Do not log email-service credentials or passwords.
- The log fallback is the only exception to recovery code secrecy. The email setting does not control mobile push.
- Separate email confirmation is not required.
- Missing, banned, and deleted accounts receive no recovery notification. Banned and deleted accounts cannot complete a reset.
- Public recovery responses do not disclose account existence, eligibility, recovery codes, or internal delivery details.
- Reset requires valid recovery information and an acceptable new password. Recovery information lasts one hour.
- Successful reset clears failed-password lockout and its counter. It never clears a ban or deletion restriction.
- Conflicting account operations must not restore terminated access or bypass independent restrictions.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0001-AC-01 | A new user submits valid registration information. | The product creates the account, Admin membership if no account exists or User membership otherwise, and credentials together. The username can differ from the email address. |
| US-0001-AC-02 | Registration has a duplicate username, duplicate email address, or invalid password. | Registration fails. Duplicate username and duplicate email have separate HTTP 409 errors, including simultaneous requests. The username error takes precedence when both conflicts are known. Independent concurrent requests can return the generic state conflict. |
| US-0001-AC-03 | A user submits login information. | Correct username and password permit eligible-account login after related writes commit. Incorrect information produces a generic failure without erasing its intended failed-password count or lockout change. |
| US-0001-AC-04 | A locked, banned, or deleted account attempts login. | The product refuses login. Only a correct password permits lockout or ban details. |
| US-0001-AC-05 | A user renews access or submits an unusable renewal credential. | Valid renewal returns replacement credentials. Unusable renewal fails. Reuse within the original lifetime ends all account access. |
| US-0001-AC-06 | An account starts a sixth or later concurrent login. | Valid login succeeds without count-based rejection or eviction of earlier credentials. |
| US-0001-AC-07 | An authenticated user logs out. | All account access ends on every device. No renewal credential is required. The request cannot target another account. |
| US-0001-AC-08 | An authenticated user requests a password change. | A correct current password and acceptable new password permit the change. All sessions end, including the current session. |
| US-0001-AC-09 | A user requests password recovery while email is enabled. | For an eligible account, save an email with a code and no link unless an unexpired email is pending. A repeat request can replace an expired email. Do not start a send for an expired code. The request does not wait for a send. Missing, banned, and deleted accounts produce no email. Public responses do not disclose existence or eligibility. |
| US-0001-AC-10 | A user submits recovery information and a new password. | Valid information permits reset and ends all sessions. Invalid information or an unacceptable password prevents reset. |
| US-0001-AC-11 | A user lacks authentication or repeatedly supplies a wrong password. | Password change and logout require authentication. Five failed password attempts cause a 15-minute lockout. |
| US-0001-AC-12 | A password is supplied during registration, login, change, or reset. | The 8–128-character policy applies consistently. Passwords are never truncated. Newly set passwords require all four character categories. |
| US-0001-AC-13 | Access is issued, renewed, or allowed to expire. | Access lasts 15 minutes. Each renewal credential lasts seven days. Sliding renewal has no separate absolute session-age limit. |
| US-0001-AC-14 | A banned or deleted account requests recovery or completes reset. | Recovery is denied without disclosing account existence or eligibility. Neither path removes the restriction. |
| US-0001-AC-15 | An eligible account completes reset during failed-password lockout. | Reset clears that lockout and its counter. Ban and deletion restrictions remain unchanged. The user signs in again. |
| US-0001-AC-16 | A user registers or uses emailed recovery information. | No separate email confirmation is required. Valid recovery information establishes mailbox control for that reset and expires after one hour. |
| US-0001-AC-17 | Termination, ban, or deletion completes during conflicting access operations. | Subsequent authentication and renewal cannot bypass the completed transition. Already executing requests are not cancelled. |
| US-0001-AC-18 | Account operations produce logs or public errors. | Passwords and email-service credentials remain secret. Recovery codes appear in logs only in the disabled-email fallback. Public errors disclose no credentials or internal details. |
| US-0001-AC-19 | A required registration, login, password-change, reset, or credential write fails. | The operation leaves no partial successful change. Maintenance failure cannot hide an already completed successful renewal. |
| US-0001-AC-20 | A send succeeds, fails, or is cancelled, or the account is deleted. | Success and account deletion remove pending email. Send failure and cancellation leave it pending for a later attempt and do not activate the log fallback. Public responses do not disclose delivery details. |
| US-0001-AC-21 | A replaced renewal credential is reused at or after its original expiry. | Renewal fails without ending later account access. Retained history does not extend the termination window. |
| US-0001-AC-22 | A database has no accounts, including during concurrent registration or after a failed registration. | Exactly one successful first registration receives Admin membership. Concurrent state conflicts return HTTP 409 without automatic retries or partial accounts. A separate later request can create a User account. No seeded account or password exists. |
| US-0001-AC-23 | An account exists, including a deleted or disabled account with no current Admin, or the API restarts. | Later registration receives User membership. Existing accounts are not promoted. Restart preserves the first account's credentials and membership. |
| US-0001-AC-24 | A user requests recovery while recovery email is disabled or unset. | The service does not attempt email delivery. It logs a usable code only for an eligible account, also in Production. This does not change mobile push. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Replace the seeded account with first-registration Admin assignment. | Explicit user bootstrap decision, 2026-12-29. Supersedes only the TECH-14 seed-password policy. |
| Keep login atomicity within one attempt, without stronger cross-request ordering or automatic retries. | Accepted [task #35](https://todo.laufin.xyz/tasks/261) login scope. |
| Make one registration attempt and return HTTP 409 on a concurrent state conflict. | Explicit user registration simplification decision, 2026-12-29. The client can submit a new request; no automatic retry applies. |
| Define target behavior and retain Draft status. | [Review register](../specification-review.md), DEC-01 and REVIEW-01. |
| Keep one account-access story and separate role administration. | Existing confirmed story grouping; [Role administration](0002-role-administration.md). |
| Use account-wide logout, sliding lifetimes, and no count limit. | Register DEC-03–DEC-05a, DEC-13–DEC-15; AUTH-07–AUTH-09; TECH-01–TECH-03. |
| Apply consistent passwords and explicit registration conflicts. | Register DEC-06 and AUTH-05. |
| Send a code without a link, use background delivery, and keep a disabled-email log fallback. | [Task #32](https://todo.laufin.xyz/tasks/193) replaces the earlier link and synchronous-delivery requirements. The user confirmed that an unset setting selects the fallback. |
| Limit v0.1 eligibility changes to the recovery request. | The user selected ban and deletion checks before delivery. [Task #38](https://todo.laufin.xyz/tasks/264) separately covers reset completion and password changes with single-attempt atomic writes and structural JSON masking. |
| Preserve atomic writes, concurrency safety, and secret protection. | Register TECH-04, TECH-09–TECH-11, TECH-15. |
| Enforce moderation and deletion access boundaries. | Register MOD-02 and MOD-03; linked moderation and deletion PRDs. |

## Open questions

- No product question remains for the v0.1 recovery delivery scope. The account access SDD will specify its technical design.
- The full account access PRD remains Draft. Approval covers v0.1 recovery delivery and the narrow task #38 changes stated above.
