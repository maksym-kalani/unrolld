# Campaign pause, completion, and reactivation — SDD 0035

- Feature: `campaign-status`
- Status: Approved
- Approved design: Draft Git blob `14989f3e87ca3a4a4c3ca8e9ac92f5f0bd8de216`, approved by the user.
- Task: [Unrolld #85](https://todo.laufin.xyz/tasks/314)
- PRD: [Campaign status](../prd/0025-campaign-status.md).
- PRD source revision: Git blob `af33ef05baf0e8e56b381c6c1c78b21a453a052a`.
- Codebase inspected at: `028a7e4980302090299083873ac597dfc3ea2e04`.
- Related PRDs/SDDs: [Project standards](0001-project-standards.md), [notifications](0027-notifications.md), [instance time zone](0029-instance-time-zone.md), [campaign history](0032-campaign-history.md), [campaign participation](0033-campaign-participation-and-master-transfer.md), and [campaign invitations](0034-campaign-invitations.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

`CampaignService.TransferMasterAsync` is the closest write. Reuse its active membership query, manager check, account coordination, and campaign version check. Status changes do not change a participant or a master assignment.

Reuse `CampaignService.CreateAsync` for lifecycle facts and response mapping. Reuse the completion facts from `EndParticipationForDeletedUserAsync`. Manual completion has a different cause and sends a notification. It does not run deletion cleanup.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use one PUT for the target status. Return `200` with `CampaignResponse` when the status changes. | The same route handles all transitions. The client does not need a second request for the new state. | Task #85 and the user's API response decision. |
| Reject a request for the current status with `400`. | The response identifies a request that does not change the status. Do not write a version, event, or notification. | The user's same-status response decision. |
| Save through the existing campaign transaction and version check. | A status change cannot commit separately from its facts or required notifications. Conflicting writes use the existing conflict response. | [SDD 0032](0032-campaign-history.md#writes-and-consistency) and [SDD 0033](0033-campaign-participation-and-master-transfer.md#group-writes-and-coordination). |
| Keep group, invitation, and account-deletion rules in their existing operations. | A status update changes what those operations can do. It does not replace their validation or cleanup. | [SDD 0033](0033-campaign-participation-and-master-transfer.md) and [SDD 0034](0034-campaign-invitations.md). |

## Components and data

1. Validate the request before database access. Start a transaction. Load the eligible actor and tracked campaign with the active periods and current master assignment. Check manager authority before comparing statuses.
2. If the status is unchanged or the transition is invalid, return the applicable error without tracked writes. Otherwise, coordinate the actor and, for completion only, the active recipients in the existing account ID order.
3. Read one operation instant from `TimeProvider`. Derive the instance calendar date with the existing conversion. Set the new status and save with the campaign version check before adding its history fact.
4. Add the history fact below. On completion, send `CampaignCompleted` to each active participant other than the actor in the same transaction. Use the established notification overload and context fields `actorUserId` and `campaignId`.
5. Save all facts and notifications before commit. Return the campaign through `CampaignMapper.ToResponse` with the loaded current master and active participant IDs. Use participant ID order, as in the directory.

| Transition | Source and fact |
|---|---|
| Ongoing → Paused | `CampaignLifecycleChanges`, kind `Paused`. |
| Paused → Ongoing | `CampaignLifecycleChanges`, kind `Resumed`. |
| Ongoing or Paused → Ended | `CampaignCompletions`, cause `ManualCompletion`. Store the actual previous status. |
| Ended → Ongoing | `CampaignLifecycleChanges`, kind `Reactivated`. |

Store the actor, effective date, and UTC recording time in each fact. Leave lifecycle mode fields empty. Do not write completion to the lifecycle table or change any earlier rows.

Keep `RequireNotEndedCampaign` as the existing guard for group operations, sending invitations, and joining. Acceptance checks status through join. Decline does not use the guard. Account deletion does not use the manual status operation. Future session and character writes must apply the status rules from PRD 0025.

## Contracts and access control

| Request | Success response |
|---|---|
| `PUT /api/campaigns/{id:long}/status` with `{ "status": "Paused" }` | `200 OK` with `CampaignResponse`. |

Use `RequireUser` and `no-store` on the existing campaign controller. Use one request field, `status`. Accept the case-sensitive strings `Ongoing`, `Paused`, and `Ended`. Use `[Required]` and `[AllowedValues]`, as for the invitation response, and call `RequestValidationHelper.Validate` in the service. Do not bind an actor or effective date.

Use shared Problem Details. Return `400` for invalid input or the current status. Use the existing business validation error for the current status. Return `401` for missing or invalid authentication, `403` for missing campaign authority, and `404` for a missing campaign. Return `409` for a different status with no allowed transition, an EF concurrency conflict, or a PostgreSQL deadlock. Do not retry the write.

## Migration and rollout

No schema migration, backfill, dependency, or read contract change is necessary. The route adds to the existing API. Earlier campaign, invitation, and history operations keep their existing routes.

## Requirements coverage and verification

Follow [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Reuse `CampaignTests`, its fixed clock and save probes, and the existing PostgreSQL and HTTP fixtures.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0025-AC-01 | Contracts and access control | Check active creator and current master, and reject staff without campaign authority. Check invalid input, a missing campaign, and Ended to Paused. |
| US-0025-AC-02, US-0025-AC-04 | Components and data | Exercise pause, resume, completion, reactivation, and later completion. Check the directory response, history, instance date near midnight, and the repeat response without writes. |
| US-0025-AC-03, US-0025-AC-05 | Components and data | Complete from Ongoing and Paused. Verify one fact, unchanged membership and assignments, and notifications with exact recipients and context. Inject a notification failure and verify rollback. |
| US-0025-AC-06, US-0025-AC-07 | Components and data | Reuse group and invitation tests for Ended and Paused. Use the new status route in an existing Ended scenario. Retain the account-deletion coverage. |

Run the applicable repository checks in devenv. Exercise the new route on a standalone local API with disposable data. These checks are planned, not executed.

## Open questions and risks

- No design question remains open in this draft.
- A conflicting request can receive `409` and must read the latest status before it retries. The API does not retry the operation on the caller's behalf.

## Implementation sequence

1. Add the request DTO, service operation, and controller route.
2. Add focused integration tests for status changes, authority, and rollback. Connect the existing Ended test to the new route.
3. Run the final repository checks and verify the route on a standalone API.
