# Instance time zone — SDD 0029

- Feature: `instance-time-zone`
- Status: Approved
- Approved design: The user approved draft Git blob `f797b23e3ee94e25b2a47e557203ef3929275b78`.
- PRD: [Instance time zone](../prd/0019-instance-time-zone.md).
- PRD source revision: Git blob `294a3e3db436f5ca9dc1d10e95829700fa2c81e4`.
- Codebase inspected at: `493947952260bc355dc915367a345fbafe9b11ff` with the current feed and notification changes.
- Related SDDs: [Project standards](0001-project-standards.md), [File uploads](0018-file-uploads.md#storage-and-writes), [NixOS deployment](0026-nixos-deployment.md#nixos-options), [Notifications](0027-notifications.md), and [Scheduled jobs](0028-scheduled-jobs.md).

## Context and constraints

Unrolld has no shared local calendar service. Notifications use `TimeProvider` for UTC time. The cleanup job uses an elapsed interval.
Use the instance time zone for calendar rules and [feed, notification and invitation display](0046-mobile-web-frontend.md#notification-display-and-profile-tabs). No separate time zone endpoint is necessary.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use Noda Time for calendar operations. | It handles local days that do not start at midnight. Use its bundled IANA data to validate explicit overrides. | The user selected Noda Time. |
| Use the time zone of the API process when `TZ` is absent. | Noda Time can use the system rules without mapping the system identifier to its bundled data. | The user selected the system default for all deployments. |
| Resolve the time zone once before startup migrations. | Invalid configuration stops startup before database changes. The zone stays fixed until restart. | [PRD 0019](../prd/0019-instance-time-zone.md#business-rules); reuse the startup validation order from [File uploads](0018-file-uploads.md#storage-and-writes). |
| Expose `services.unrolld.timeZone` and pass it as `TZ`. | The operator does not need a separate environment variable setting. The module does not change the system time zone. | The user requested a NixOS option. Reuse the module's systemd service environment. |

## Components and data

- The API entry point reads the process environment variable `TZ` and passes its value to `AddBusiness()`.
- The business layer resolves the identifier and registers the immutable Noda Time `DateTimeZone` as a singleton. Do not change the `TimeProvider` registration.
- Calendar consumers use the registered zone for instant-to-date conversion and the start of a local date. Use the library operations directly. Do not add a second clock or a calendar wrapper.
- The NixOS module uses its existing option declaration helper and systemd service environment. It does not write `TZ` to `appsettings.json` or change `time.timeZone`.

## Contracts and access control

### Configuration and validation

- If `TZ` is absent, use `BclDateTimeZone.ForSystemDefault()`. It uses the local `TimeZoneInfo` of the API process without an IANA identifier lookup.
- If `TZ` is present, require an exact identifier from the bundled IANA data. Accept links that the data includes. Do not trim the value or convert Windows time zone names.
- If lookup fails, stop startup. The error identifies `TZ` and states that it must contain a valid IANA time zone identifier. An empty value does not select the default.
- Only the process environment sets `TZ`. No HTTP caller, JSON setting, or runtime reload can change it.
- `services.unrolld.timeZone` is a string or `null`, with a default of `null`. If it is `null`, the module does not set `TZ`. Otherwise it passes the value to the service unchanged. The API validates it.

### Calendar calculations and UTC

- To get a local date, convert the exact instant through the registered zone and take its date.
- To find the beginning of a local date, use `DateTimeZone.AtStartOfDay()`. It returns the first valid time on that date. If midnight repeats, it returns the first occurrence.
- A date that the time zone skipped has no beginning. Noda Time reports `SkippedTimeException`. Do not replace it with the start of a different date.
- Calculate each day boundary from its local date. Do not add 24 hours to get the next boundary. Calendar conversions do not change stored event timestamps or existing elapsed-time rules.

## Migration and rollout

No database migration or data conversion applies. Keep the existing API and job start order after configuration validation.
Document the system time zone default, the `TZ` override, and the NixOS option. In a container, the default is the container's time zone.
A new process uses the changed setting.
Pin the Noda Time package in the Nix NuGet inputs. Updates to that package can update the bundled time zone rules.

## Requirements coverage and verification

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0019-AC-01 | Configuration and validation | Resolve an absent value. Check that the identifier and offsets match the process's local `TimeZoneInfo`. |
| US-0019-AC-02 | Configuration and validation | Resolve a valid override and check a local date near midnight. Start the API with a valid override and confirm readiness. |
| US-0019-AC-03 | Configuration and validation | Verify that an empty value and an unknown identifier fail startup with a `TZ` configuration error before database work. Use an isolated process for each case. |
| US-0019-AC-04 | Calendar calculations and UTC | Exercise application calendar operations near midnight and on 23-hour and 25-hour days. Include a date that skips midnight. Check saved application dates, not Noda Time calculations alone. |
| US-0019-AC-05 | Calendar calculations and UTC | Review that event timestamp writes, reads, and elapsed-time rules are unchanged. Run the existing UTC and retention tests. |
| US-0019-AC-06 | Migration and rollout | Review the README and NixOS deployment guide for the system default, container behavior, and override instructions. |
| US-0019-AC-07 | Configuration and validation | Extend the Nix module check for the omitted option and an override. Use the existing deployment VM to check service startup and its environment after an option change. |

Use the project test policies. Resolver unit tests check selection, accepted identifiers, and configuration errors.
Calendar verification must exercise application behavior. A library-only day-length assertion does not verify that behavior.
Run the solution checks and the applicable Nix flake checks. Do not change process environment variables in the in-process test suite.

## Open questions and risks

Time zone rules can change. The system supplies the default zone rules. Update the bundled data for overrides through the normal dependency update process.
No unresolved design question remains.

## Implementation sequence

1. Add Noda Time and update the pinned Nix NuGet inputs.
2. Resolve `TZ` during business registration. Add focused tests for resolution and calendar boundaries.
3. Add `services.unrolld.timeZone` and extend the existing Nix checks.
4. Update the deployment guide, README, and NixOS deployment SDD.
5. Run the solution, startup, and Nix checks against the finished change.
