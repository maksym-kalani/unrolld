# User deletion — PRD 0006

- Feature: `user-deletion`
- Status: Approved
- Approved visible ID and username revision: Draft Git blob `0a09d156450de901981f0558873d57ec7b4b0951`, approved by the user.
- Approved baseline: Draft Git blob `10bf524015d634ac508622e48b12524c19d08ede`, approved by the user under REVIEW-01.
- Approved internal account ID revision: Draft Git blob `5172c8ee94909a801f9f5776fb6345071cadf13d`, approved by the user.
- Approved revision for all retained records: Draft Git blob `5662cfdf3f5a975cb10b1500cf54e8e547c360e7`, approved by the user.
- Current revision: User-approved ordinary single-attempt transactions and deferred Admin self-deletion.
- Related PRDs/SDDs: [User deletion SDD](../sdd/0007-user-deletion.md); [User discovery](0005-user-discovery.md); [User moderation](0007-user-moderation.md).

## Problem and desired outcome

Account owners need irreversible removal of personal account details without losing retained resources.
Admins need administrative deletion of User and Moderator accounts under the same rules.

## Users and scenarios

**US-0006:** As an account owner or permitted Admin, I want to remove personal account details without losing resources or changing their account IDs.

- An Admin deletes a User or Moderator account.
- A User or Moderator without Admin membership deletes their own account.
- Any Admin self-deletion receives 403, including mixed memberships.
- Readers keep access to retained resources under existing visibility rules.

## Scope

Keep the account row, original ID, and all retained resource and history references.
Remove all other account PII, credentials, and permissions. Assign a unique replacement username.
Commit related deletion writes together in one ordinary transaction, without automatic operation retries.

## Non-goals

- Account restoration. Admin self-deletion remains deferred.
- Stronger account-write interleaving guarantees or parallel same-refresh single-use guarantees.
- Inspection or editing of retained content for embedded PII.
- Log or backup cleanup, new retention periods, or legal compliance claims.
- Cancellation of requests already executing or new resource visibility rights.

## Business rules

1. Only Admin can administratively delete another account.
2. No account with Admin membership can be an administrative deletion target.
3. User and Moderator accounts without Admin membership can delete themselves.
4. Self-service deletion uses only the authenticated account identity.
5. Any Admin self-deletion returns 403 without changes to account data, roles, credentials, or history.
6. No cross-account working-Admin guarantee applies while all Admin deletion is forbidden.
7. Missing accounts receive 404. Already-deleted targets receive 409. Deletion does not run twice.
8. Keep the original account ID. Remove all other account PII, normalized copies, and external identity links.
9. Remove passwords, roles, claims, logins, Identity tokens, two-factor keys, recovery material, and all refresh credentials.
10. Subsequent login, refresh, recovery, and bearer authentication fail after deletion. Already executing requests are not cancelled.
11. Native conflicts fail without replay or partial deletion. Stronger overlapping-writer guarantees are deferred.
12. Reviews and all other retained resources keep their original account references and visibility rules.
13. Existing account ID fields keep the original ID for authorized readers. Username fields use the stored replacement.
14. Rule 13 applies to every participant in bans, moderation history, and administrative audit. Existing ID filters still match.
15. Non-deleted participants retain current details. Do not store old-email snapshots for attribution.
16. Do not inspect or change retained resource content, review text, descriptions, or ban reasons for PII.
17. Logs and backups remain separate work without a selected retention period.
18. Deletion does not create, lift, erase, or otherwise change any moderation ban. Ban and lift reject deleted targets.
19. Ordinary discovery excludes deleted accounts. Staff deleted-account output keeps the ID and replacement, not former details.
20. Related deletion writes succeed together or leave prior state unchanged. Expected conflicts expose no internal details.
21. Assign `deleted-user-` followed by eight random characters from `abcdefghijklmnopqrstuvwxyz0123456789`. Generate at most three candidates. Check existing names before cleanup and choose a fresh candidate when taken. Exhaustion returns 409. A native collision after lookup can return 409 with full rollback, without retrying the operation.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0006-AC-01 | Administrative deletion is requested. | Only Admin can delete another User or Moderator. Any Admin target is forbidden. |
| US-0006-AC-02 | Self-deletion is requested. | User and Moderator without Admin membership can delete themselves. The caller cannot select another target. |
| US-0006-AC-03 | The target is missing or already deleted. | Distinct 404 and 409 results; no repeat cleanup or restoration. |
| US-0006-AC-04 | Deletion completes. | Original ID remains; unique approved replacement is stored; all other account PII is removed. |
| US-0006-AC-05 | The account has credentials and roles. | No password, role, claim, external login, Identity token, two-factor key, recovery material, or refresh credential remains. |
| US-0006-AC-06 | Later access is attempted. | Login, refresh, recovery, and bearer authentication fail. Already executing requests need not stop. |
| US-0006-AC-07 | The account has reviews or resources. | Resources, ratings, visibility, and account references remain unchanged. Reviews return the original author ID without a username. |
| US-0006-AC-08 | A retained participant is deleted. | Content and IDs remain unchanged. Existing participant filters still match. Username fields use the persisted replacement. No former profile details appear. |
| US-0006-AC-09 | Any Admin requests self-deletion, including mixed roles or overlapping requests. | 403 without persisted changes. Admin self-deletion remains deferred. |
| US-0006-AC-10 | A native conflict occurs during deletion. | One attempt, safe failure, and full rollback. Stronger account interleaving guarantees remain deferred. |
| US-0006-AC-11 | A replacement is taken or a required write fails. | Choose another candidate before cleanup, up to three generation checks. Exhaustion or a native collision after lookup fails safely without partial deletion or operation retry. |
| US-0006-AC-12 | Restoration, ban, or lift is attempted afterward. | Restoration is unavailable. Ban and lift reject the deleted target without changes. |

## Confirmed decisions and precedents

The approved ID revisions keep original participant IDs and select persisted replacement usernames.
The current user-approved revision retains User/Moderator self-deletion, forbids every Admin deletion, and selects ordinary single-attempt account transactions for at most 100 users.
[Historical USER-02 and TECH-15](https://github.com/maksym-kalani/unrolld/blob/99c01e2a62ade9531a572299a12469205bc7f36b/docs/specification-review.md) retain content/log/backup exclusions and atomic writes. The register is historical evidence, not an active document.

## Open questions

No deletion policy question remains open.
Retained IDs can link records to each other and to external copies. Deletion does not guarantee anonymity.
Log and backup treatment remains separate work. Approval does not establish deployment readiness.
