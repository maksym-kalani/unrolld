# Instance time zone — PRD 0019

- Feature: `instance-time-zone`
- Status: Approved
- Approved system-default revision: The user approved draft Git blob `70bfba9b35d8667c9feb6195265d9e8a8c34197f`.
- Approved baseline: The user approved draft Git blob `9e252a7867cab3c8adbdef7f59295bf6738984a9`.
- NixOS revision: The user directed a NixOS module option for the instance time zone.
- System-default revision: The user selected the system time zone as the default for all deployments.
- Story SDD: [Instance time zone](../sdd/0029-instance-time-zone.md).
- Related PRDs/SDDs: [NixOS deployment](0017-nixos-deployment.md), [Notifications](0018-notifications.md#business-rules), and [Scheduled jobs](../sdd/0028-scheduled-jobs.md#components-and-data).

## Problem and desired outcome

Unrolld needs one time zone for calendar rules. The application uses the system time zone unless the administrator specifies a different time zone.

## Users and scenarios

Story ID: `US-0019`.

As an administrator, I want a configurable instance time zone so that calendar rules follow the intended local day.

- An administrator starts Unrolld with the default time zone.
- An administrator sets `TZ` to use a different time zone.
- Unrolld uses the calendar date and day boundaries for that time zone when the local offset changes.

## Scope

- One time zone for all instance-wide calendar rules.
- Startup validation of the `TZ` override.
- A NixOS module option for the instance time zone.
- Deployment instructions for the default and override.

## Non-goals

- Separate time zones for users or campaigns.
- Campaign recurrence or automatic session accounting.
- Changes to stored timestamps or existing rules based on elapsed time, such as notification retention.

## Business rules

1. If `TZ` is not set, Unrolld uses the system time zone of the API process. In a container, this is the container's time zone.
2. If `TZ` is set, it must contain a valid IANA time zone identifier. An empty or invalid value stops startup.
3. Instance-wide local dates and day boundaries follow the configured time zone, including its daylight-saving rules.
4. Unrolld continues to store and process exact event timestamps in UTC.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0019-AC-01 | `TZ` is not set. | Unrolld uses the system time zone of the API process. A container uses its own system time zone. |
| US-0019-AC-02 | An administrator sets `TZ` to a valid IANA time zone identifier. | Unrolld uses that time zone instead of the system time zone. |
| US-0019-AC-03 | An administrator sets `TZ` to an empty or invalid value. | Unrolld refuses to start and reports a configuration error that identifies `TZ`. |
| US-0019-AC-04 | An instance-wide calendar rule uses a local date or day boundary, including on a daylight-saving transition day. | The result follows the configured time zone. A local day can be shorter or longer than 24 hours. |
| US-0019-AC-05 | Unrolld stores or processes an exact event timestamp. | The timestamp stays in UTC, regardless of the instance time zone. Existing stored timestamps do not change. |
| US-0019-AC-06 | An administrator reads the deployment documentation. | The documentation explains the system time zone default, its effect in containers, and how to override it with `TZ`. |
| US-0019-AC-07 | An administrator configures the instance time zone through the Unrolld NixOS module. | Unrolld uses the selected time zone without a separate environment variable setting. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Use one instance time zone, with the system time zone as the default and `TZ` as the override. | The user selected the system default for all deployments. The original override requirements still apply. |
| Make the instance time zone a NixOS module option. | The administrator requested a NixOS option when approving the PRD. |
| Keep exact timestamps in UTC and do not change stored timestamps. | The supplied acceptance criteria and exclusions. |
| Keep existing elapsed-time rules unchanged. | The administrator story scope confirmed in review. [Notification retention](0018-notifications.md#business-rules) is an example. |

## Open questions

None for the product scope. The SDD will define configuration and calendar calculations.
