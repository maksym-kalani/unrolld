# IMP-10 — Implement safe self-service deletion and complete live identity cleanup

- Status: Not started.
- Type: implementation.
- Source: [0007](../sdd/0007-user-deletion.md); [0006](../sdd/0006-user-discovery.md); [0008](../sdd/0008-user-moderation.md); [0003](../sdd/0003-role-administration.md); [0006](../prd/0006-user-deletion.md).
- Decisions: `DEC-27`, `DEC-28`, `DEC-29`, `DEC-30`, `DEC-33`, `DEC-53`, `USER-01`, `USER-02`, `USER-03`, `USER-04`, `MOD-02`, `FACT-05`, `TECH-04`, `TECH-15`.
- Depends on: [IMP-01](IMP-01.md), [IMP-03](IMP-03.md), [IMP-09](IMP-09.md), [IMP-19](IMP-19.md)

**Required work:**

- [ ] Retain authenticated User/Moderator self-deletion. Derive the target from trusted actor identity; defer Admin self-deletion and currently return 403.
- [ ] Allow administrative deletion of User/Moderator targets, but reject another account with any Admin membership.
- [ ] Apply the completed live-data inventory atomically. Remove PII, credentials, and references to former identity without deleting associated resources.
- [ ] Use deleted user attribution without a resolvable former-identity link in directory, history, and administrative audit projections.
- [ ] Prevent replacement-name collisions. Do not use former account IDs in publicly resolvable replacement details.
- [ ] Apply stamp/refresh cutoff and per-account coordination with two total whole-operation attempts: initial attempt plus one retry. No restoration is added.

**Acceptance:**

- [ ] User, Moderator, and User+Moderator can delete only themselves; forged target input cannot select another account.
- [ ] Admin deletion of another Admin fails even if that target also has lower roles.
- [ ] Any Admin membership receives 403, including Admin+User, Admin+Moderator, all-three memberships, and concurrent requests, without persisted account, role, credential, or history changes.
- [ ] Admin self-deletion remains deferred, not permanently removed or fully implemented. No shared working-Admin runtime guarantee applies while all Admin deletion is forbidden.
- [ ] PII and identity-reference inventory checks pass while all resource rows and content remain unchanged.
- [ ] Fault injection rolls back all scrub, credential, role, and reference writes. New authentication and renewal fail after commit.
- [ ] Deleted history/audit participants use deleted user without the former account ID, email, or resolvable link.

**Current evidence:** [UsersService.cs](../../src/Unrolld.Business/Services/UsersService.cs); [UsersController.cs](../../src/Unrolld.Api/Controllers/UsersController.cs); [UserBanConfiguration.cs](../../src/Unrolld.Data/Configurations/UserBanConfiguration.cs).
