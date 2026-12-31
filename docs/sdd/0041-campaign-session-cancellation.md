# Campaign session cancellation — SDD 0041

- Feature: `campaign-session-cancellation`
- Status: Approved
- Approved design: Draft Git blob `986760081813a739e838759300bacfecaea6574d`, approved by the user.
- Task: [Unrolld #64 (Vikunja 290)](https://todo.laufin.xyz/tasks/290)
- PRD: [Campaign session cancellation](../prd/0030-campaign-session-cancellation.md).
- PRD source revision: Working Git blob `19338518321006c59a7aaa71bd84c70fec2db686`.
- User-directed conversion revision: Keep the dated original session. Remove the undated original session during conversion.
- Codebase inspected at: `3309af2fcfa652e9379adeec8590776fbae08536`.
- Related SDDs: [Project standards](0001-project-standards.md), [campaign participation](0033-campaign-participation-and-master-transfer.md#group-writes-and-coordination), [session records](0037-campaign-sessions.md#reads-session-status-and-master-attribution), and [session accounting](0039-automatic-campaign-session-accounting.md#corrections-attendance-and-deletion).

## Context and constraints

`CampaignService.SetSessionAbsenceAsync` is the closest write. Reuse its active membership check, session lookup, actor coordination, campaign version check, and transaction. Change the existing `CampaignSession.IsNotHeld` value instead of an absence record. Do not send notifications.

`CampaignService.AssignSessionDateAsync` is the session response precedent. Reuse `SessionProjection` and the mapper for the result. Use the same status rule to reject cancellation of a lifecycle-excluded session. Reversal checks the stored marker, not the computed status.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use `PUT` and `DELETE` on the cancellation subresource. | This follows the absence routes and needs no request body. `DELETE` clears the marker. It does not delete the session. | The user selected both methods on one route. |
| Return `200` with the current session on either success. | This follows the date write and returns the computed result without a list request. | The user selected the session response. |
| Add `isExplicitlyCancelled` to session responses. | Clients can distinguish an explicit cancellation from a lifecycle exclusion. The computed `status` retains its meaning. | The user selected a read-only flag. |
| Keep the stored marker and current accounting rules. | Do not add another state, history entry, or job. | PRD 0030 and SDDs 0037 and 0039. |
| Coordinate the actor and campaign only. | Neither action has notification recipients. Reuse the existing single-attempt write. | PRD 0030 and the absence write in SDD 0039. |

## Components and data

1. Add one shared `SetSessionCancellationAsync` operation to `ICampaignService` and `CampaignService`. The controller selects the direction. Get the actor from `IAuthContext`. Use the instance date from `TimeProvider` and `InstanceCalendarHelper` for status evaluation.
2. Start the existing campaign transaction pattern. Use `LoadGroupAsync` to require an active participant and `RequireNotEndedCampaign` to reject Ended. Load the session by campaign and session IDs with `LoadSessionAsync`. Reject oneshot mode and an unknown date before a tracked mutation.
3. For cancellation, query the selected session's status through `SessionProjection`. Test only whether it is `Cancelled`; do not load attendance or attribution for this check. For reversal, require `IsNotHeld` to be true. A lifecycle exclusion does not prevent reversal of an explicit cancellation.
4. Use `CoordinateAccountsAsync` with no recipients, followed by `AdvanceCampaignVersionsAsync`. Set `IsNotHeld` to the requested value. Keep the date, corrections, and all other session data. Save through the current transaction.
5. Read the stored session with the existing no-tracking projection and mapper. Use the same instance date. Return `404` if readback cannot find the session. Commit before returning the result. Do not send notifications or add history entries.

Map `isExplicitlyCancelled` directly from `CampaignSession.IsNotHeld`. Keep status calculation, status filters, and attendance lists unchanged. A lifecycle-excluded session can still show `Cancelled` after reversal. It then has a false explicit cancellation flag.

Keep generation and completion unchanged. Cancellation excludes the record from the upcoming reserve without freeing its occurrence. Reversal lets it count again. Keep any surplus reserve. Completion still removes records after the completion date.

## Contracts and access control

Use `CampaignsController`, `RequireUser`, and `no-store`. In this table, `S` is `/api/campaigns/{id:long}/sessions/{sessionId:long}`.

| Request | Success response |
|---|---|
| `PUT S/cancellation` | `200` with `CampaignSessionResponse`. No request body. Set the explicit cancellation marker. |
| `DELETE S/cancellation` | `200` with `CampaignSessionResponse`. No request body. Clear the explicit cancellation marker. |

Add the Boolean `isExplicitlyCancelled` to all `CampaignSessionResponse` results, including the session list and date write. Keep the field read-only. The flag reports the stored state, not the caller's authority. Do not change the response paging contract or the existing `DELETE S` route.

Use shared Problem Details. Return `401` without valid authentication, `403` without active membership, and `404` for a missing campaign or session. A session from another campaign is missing for this purpose. Return `409` for a blocked status, oneshot mode, an unknown date, an ineligible cancellation or reversal, or a write conflict. An authorized repeat is ineligible. Use the existing EF concurrency and PostgreSQL deadlock handling. Do not retry automatically.

## Migration and rollout

No migration or data backfill is necessary. The new routes and response field are additive. Keep existing notification kind values and stored notifications. These actions create no notification of any kind.

## Requirements coverage and verification

Follow [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Reuse the PostgreSQL fixture, fixed clock, and save probe in `CampaignTests`. Keep the checks focused on the new contract and affected accounting.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0030-AC-01, US-0030-AC-02, US-0030-AC-03 | Components and data; contracts | Cancel as an active participant in Ongoing and Paused. Check dates before and after today. Check Ended, insufficient authority, oneshot mode, and the retained dated session after conversion. Check that the removed undated session returns `404`. |
| US-0030-AC-04, US-0030-AC-12 | Components and data; contracts | Check repeated cancellation, a lifecycle exclusion, reversal without a marker, and a missing or out-of-scope session. Confirm no writes on rejection. |
| US-0030-AC-05, US-0030-AC-06, US-0030-AC-10 | Components and data | Check the stored marker, response flag, preserved identity and corrections, and attendance before and after either action. Check that reversal leaves a lifecycle exclusion in effect. |
| US-0030-AC-07, US-0030-AC-08, US-0030-AC-11 | Components and data | Run generation after cancellation. Reverse after refill. Verify no duplicate occurrence or surplus removal. Keep the existing completion check for cancelled future records. |
| US-0030-AC-09 | Components and data; migration and rollout | Check that neither action sends a notification. Inject a session save failure and verify that the marker does not change. |

Run the applicable solution checks in devenv. Verify the two routes and the session list on a separate local API with disposable data. These checks are planned, not executed.

## Open questions and risks

No design question remains open. Reversal does not guarantee `Held` or `Planned`. A derived lifecycle exclusion can still give `Cancelled`.

## Implementation sequence

1. Add the shared service operation, two controller routes, and session response flag.
2. Add focused integration checks and reuse the existing completion and generation checks.
3. Run the applicable automated and standalone API checks.
