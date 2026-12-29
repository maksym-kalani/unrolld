# Oneshot-to-recurring conversion — SDD 0040

- Feature: `oneshot-to-recurring-conversion`
- Status: Approved
- Approved design: Git blob `893baff456f0a7c3933882edae9a06c1222bcaad`, approved by the user.
- PRD: [Oneshot-to-recurring conversion](../prd/0029-oneshot-to-recurring-conversion.md).
- PRD source revision: Working Git blob `cf6e46d22a38be4d5bf1d33b361bfa33afe5a763`.
- User-directed revision: Delete only the undated original session during conversion. Keep any dated original session unchanged.
- Codebase inspected at: `e5722dd36e7bd22ee338db104c8735a2a743709d`.
- Related SDDs: [Notifications](0027-notifications.md#storage-and-internal-creation), [Campaign history](0032-campaign-history.md#event-ownership-and-context), [Campaign status](0035-campaign-status.md#components-and-data), [Campaign sessions](0037-campaign-sessions.md), and [Automatic campaign session accounting](0039-automatic-campaign-session-accounting.md#schedule-and-occurrence-generation).

## Context and constraints

`CampaignService.UpdateScheduleAsync` is the closest schedule write. Reuse its manager check, first reserve plan, schedule revision, and batch session recorder. Conversion sets the start date, accepts Ended oneshots, and does not move any session. Reuse the tracked session deletion pattern from `CompleteCampaignAsync` to remove an undated original.

`CampaignService.UpdateStatusAsync` is the closest lifecycle write. Share its reactivation record with conversion. Do not call the public status or schedule methods from conversion. They own separate transactions.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use a dedicated POST action. | Conversion is one-way and needs weekdays. A mode resource would require a target value that never varies. | The user selected the dedicated action for task #277. |
| Use the existing campaign, lifecycle facts, schedule revision, and recorder. | This preserves current identities and keeps the daily job and history query unchanged. | PRD 0029 and SDDs 0032, 0035, and 0039. |
| Use one campaign write transaction. | Separate writes could leave a mode change without its schedule, history, notifications, or required reserve. | PRD 0029 and the write conventions in SDDs 0035 and 0039. |
| Use `CampaignModeChanged` for the inbox notification. | Completion and weekday edits have different meanings. Reuse their recipient selection and context shape, not their kinds. | PRD 0029 sets the recipients. [PRD 0018](../prd/0018-notifications.md#business-rules) lists the context fields. |

## Components and data

1. Validate `ConvertCampaignToRecurringRequest` with `RequestValidationHelper.Validate`. Share weekday validation and normalization with the schedule request. Use DataAnnotations for the list length and presence.
2. Start the transaction. Use `LoadGroupAsync` and `RequireCampaignManager`. Check `IsOneshot` after authority. A recurring target returns a conflict before any write.
3. Read one UTC instant from `TimeProvider`. Use `InstanceCalendarHelper` to get the effective date. Load the original session only if its `Date` is null. If the resulting status is Ongoing, plan the reserve with the first-schedule rules. Both the start date and today's date are the effective date. A Paused campaign does not plan a reserve.
4. Select other active participant IDs from the loaded membership. Coordinate the actor and recipients with the existing account operation. Set `IsOneshot` to false and `TrackingStartDate` to the effective date. Set status to Ongoing only if it was Ended. Save with the existing campaign version check.
5. Mark the undated original session for deletion if the query found it. Add schedule revision 1 with the effective date and normalized weekdays. Add `ModeChanged` with `PreviousIsOneshot = true` and `NewIsOneshot = false`. For an Ended oneshot, add `Reactivated` through the shared status-history operation. Use the same actor, effective date, and UTC timestamp for both facts. If the reserve needs new sessions, use `RecordSessionsAsync` with the current transaction.
6. Use `NotifyAsync` with the current transaction. Create one `CampaignModeChanged` notification per recipient. Use only numeric `actorUserId` and `campaignId` in the context. Save every required change before commit. Return `CampaignResponse` through the existing mapper.

### Session and history boundaries

- Delete an undated original `CampaignSession` in the conversion transaction. Do not create a skipped occurrence. A failed conversion keeps the original session.
- Do not change a dated original session or its absence rows. A dated session occupies its date even when marked not held. Only an uncancelled session dated today or later counts toward the reserve.
- Use the existing job after conversion. A Paused campaign does not generate until resumption. The job uses the stored start date and lifecycle eligibility. This change does not alter the rules for later schedule edits.
- Do not update the history query or completion records. The existing history mapper already exposes the mode and reactivation facts.
- Append `CampaignModeChanged` to `NotificationKind` without renumbering existing kinds. The name fits the existing 26-character column. Use the existing notification fields and validation. Set title to `Campaign is now recurring` and description to `The oneshot campaign now follows a recurring schedule.` Do not send a separate reactivation or weekday notification.
- Share the campaign version checks and PostgreSQL deadlock handling. Do not add a lock, automatic retry, or new consistency mechanism.

## Contracts and access control

| Request | Success response |
|---|---|
| `POST /api/campaigns/{id:long}/convert-to-recurring` with `{ "weekdays": ["Monday", "Thursday"] }` | `200 OK` with the existing `CampaignResponse`. `isOneshot` is false, and `schedule` shows the initial weekdays and tracking start date. |

Add the action to `CampaignsController` with its `RequireUser` policy and `no-store` rule. The only request field is `weekdays`. Accept one to seven distinct case-sensitive `DayOfWeek` names. Do not bind a mode, date, or actor. Keep the existing `/status` and `/schedule` contracts.

Return shared Problem Details. Use `400` for invalid weekdays, a missing body, or insufficient dates to fill the reserve in the supported calendar range. Use `401` for missing or invalid authentication, `403` for insufficient campaign authority, and `404` for an unknown campaign. Use `409` for an already recurring campaign, including a repeated conversion, or for a write conflict.

## Migration and rollout

No schema migration, backfill, or client contract removal is necessary. Update the mode-change direction in SDD 0032 when this design is approved. Keep the old lifecycle data and the history response fields.

## Requirements coverage and verification

Use the existing PostgreSQL and Kestrel fixture, fixed clock, and save probe in `CampaignTests`. Use unit tests for shared request validation where they cover a distinct boundary. Follow [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md).

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0029-AC-01, US-0029-AC-02 | Components and data; session and history boundaries | Convert as an active creator. Check retained records and the original session identity, including an occupied selected date. Use the fixed clock near instance midnight to check the effective date and reserve. |
| US-0029-AC-03 | Components and data; session and history boundaries | Convert a Paused oneshot with an undated session. Check removal and no new sessions while Paused. Resume and run generation. Check the eligible new dates. |
| US-0029-AC-04 | Components and data | Convert as the current master after completion. Check the saved Ongoing state, the previous completion, the new history pair, and the reserve. |
| US-0029-AC-05 | Contracts and access control | Check invalid weekdays, staff without campaign authority, and a repeat after conversion. Check that neither the repeat nor a concurrent second conversion adds history or sessions. |
| US-0029-AC-06 | Components and data; session and history boundaries | Check the recorded actor, dates, and modes. Inject failure after one notification save in an Ended conversion with an undated session. Check rollback of the deletion, mode, status, history, reserve, schedule, and notifications. |
| US-0029-AC-07 | Components and data; session and history boundaries | Check exact inbox recipients, kind, and context. Include the actor, a former participant, and a pending invitee in the case. Check that the repeat sends nothing. |

## Open questions and risks

No open design question. The existing calendar limit can prevent reserve generation. Return the validation error without committing any part of the conversion.

## Implementation sequence

1. Add the conversion contract and share weekday validation with the schedule request.
2. Add the conversion write. Reuse the initial reserve plan, status-history staging, and transactional notifications.
3. Add focused HTTP and database checks. Run the applicable checks in the project devenv shell.
