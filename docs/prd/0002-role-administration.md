# Role administration — PRD 0002

- Feature: `role-administration`
- Status: Approved
- Approved attribution revision: Draft Git blob `cff91b7af22e4aadefb9f2dbc06bb919c37dc85c`, approved by the user.
- Approved baseline: Draft Git blob `524e4b4e6615279064f1852e69e9d245bad13530`, approved by the user under REVIEW-01.
- Related PRDs/SDDs: [Role administration SDD](../sdd/0003-role-administration.md); [Account access](0001-account-access.md); [User deletion](0006-user-deletion.md).

## Problem and desired outcome

Administrators need to add account permissions through roles.
Each addition needs a durable administrative record without changing existing access immediately.
These requirements define target behavior, not acceptance of current implementation gaps.

## Users and scenarios

**US-0002:** As an administrator, I want to add roles to an account so that the account receives additional permissions.

- An administrator identifies another account by account ID.
- An administrator adds a role that the account does not have.
- The account receives new permissions after login or renewal.
- An authorized administrator can account for each successful role addition.

## Scope

This story covers additive role assignment, assignment failures, and durable administrative audit.
The available roles are Admin, Moderator, and User.
Admin includes the permissions available through Moderator and User access checks.
Moderator includes the permissions available through User access checks.

## Non-goals

- Role removal, replacement, or demotion.
- Custom roles or changes to role definitions.
- Immediate changes to existing access after assignment.
- Automatic session termination after assignment.
- User notifications about role additions.
- An audit-discovery interface or a new retention period.

## Business rules

- Only administrators can assign roles.
- The administrator identifies the target account by account ID.
- Assignment adds a role and leaves existing roles in place.
- Accept only the exact names Admin, Moderator, and User. Reject other casing and surrounding spaces.
- Reject missing target accounts and deleted target accounts.
- Administrators cannot assign any role to their own accounts, including a lower role.
- Repeated assignment of an existing role succeeds without adding a duplicate membership or successful-change audit record.
- Successful assignment leaves existing access and sessions unchanged.
- Added permissions apply after a new login or session renewal.
- Record the acting account, target account, added role, and change time in a durable administrative audit.
- Commit the role addition and its audit together, or commit neither.
- Do not send a user notification for assignment.
- Conflicting role, access, moderation, and deletion operations must preserve account restrictions and membership integrity.
- Audit records keep the original actor and target IDs after account deletion. Authorized readers can still see both IDs.
- Where an audit shows a username, it shows the replacement username for a deleted participant. It does not show former profile details.
- The linked deletion story governs account data removal. This story does not select retention periods.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0002-AC-01 | An administrator identifies another existing, non-deleted account and a missing available role. | The product adds the role and leaves existing roles in place. |
| US-0002-AC-02 | A person without administrator access requests assignment. | The product refuses assignment. |
| US-0002-AC-03 | An administrator identifies an account that does not exist. | The product reports that the account does not exist. |
| US-0002-AC-04 | An administrator supplies an unsupported role, other casing, or surrounding spaces. | The product rejects the role. Only Admin, Moderator, and User match. |
| US-0002-AC-05 | An administrator assigns an existing role, including through overlapping requests. | The product accepts the existing assignment without adding duplicate memberships or successful-change audit records. |
| US-0002-AC-06 | Assignment fails, or the account continues using existing access after success. | Failure leaves no partial change. Success does not immediately update existing access or automatically end sessions. |
| US-0002-AC-07 | The account logs in or renews after successful assignment. | New access includes current roles and their added permissions. |
| US-0002-AC-08 | An administrator assigns any role to their own account. | The product refuses assignment, including lower roles. |
| US-0002-AC-09 | An administrator assigns a role to a deleted account. | The product refuses assignment without changing roles or restoring access. |
| US-0002-AC-10 | A role addition succeeds. | A durable audit records actor, target, added role, and change time. Assignment sends no user notification. |
| US-0002-AC-11 | Role assignment overlaps account deletion or restriction changes. | The operations preserve deletion, restrictions, and valid memberships. Conflicts leave no partial role changes. |
| US-0002-AC-12 | An audit participant is deleted. | The original participant ID remains visible to authorized readers. Any username shown is the replacement username. No former profile details appear. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Keep a separate additive-role story. | Existing confirmed grouping; [review register](../specification-review.md), ROLE-01. |
| Apply new permissions after login or renewal. | Register ROLE-02. |
| Reject all self-assignment and deleted targets. | Register ROLE-03 and ROLE-04. |
| Require exact role names. | Register ROLE-05. |
| Require durable audit without user notifications. | Register ROLE-06. |
| Commit membership and audit in one single-attempt transaction. | The later transaction-only decision replaces shared coordination and automatic retries for assignment. |
| Preserve 204 for an existing membership without a write or audit. | The current duplicate-conflict ticket criterion needs a separate explicit decision. Unsafe concurrent writes can return 409. |
| Keep audit participant IDs visible to authorized readers after deletion. | The user confirmed the [deletion rules](0006-user-deletion.md#business-rules) for both actors and targets. |
| Define target behavior and record approval separately from implementation. | Register DEC-01 and REVIEW-01. |

## Open questions

The ticket requests 409 for every duplicate. The approved PUT contract requires 204 for an existing membership.
Keep 204 without a write or audit until an explicit decision changes this contract.
A concurrent update that cannot complete safely returns 409 without partial changes.
REVIEW-01 applies to the baseline only.
