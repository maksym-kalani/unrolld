# Mobile web frontend — PRD 0035

- Feature: `mobile-web-frontend`
- Status: Approved requirements from task 317, its round7 handoff, and the accepted implementation plan.
- Related SDD: [Mobile web frontend](../sdd/0046-mobile-web-frontend.md).

## Problem and desired outcome

Users need an Unrolld website that works on a phone and can open from the home screen.

## Scope

Use the approved round7 Vellum design and its desktop and mobile journeys. Ordinary users manage campaigns, sessions, invitations, characters, game selections, reviews, follows, and notifications. Staff use the account, ban, catalog, review, and media actions available to their role. Account access includes sign-in and code-based password recovery.

## Non-goals

Offline data access, queued changes, background synchronization, and a new yearly recap screen are outside scope.

## Business rules

A visitor starts signed out. Reloading or reopening the app requires sign-in. Password reset returns to sign-in. Signing out ends access on all devices when the server confirms the request.

Show an offline page with a retry action on a failed offline launch. Do not retain private records for offline use. A disconnected action can require users to check the current record before they try again.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| WEB-01 | A user opens Unrolld on a phone or desktop | The approved layout adapts to the screen and supports touch and keyboard interaction. |
| WEB-02 | A supported browser opens Unrolld | The user can install the application and launch it from the home screen. |
| WEB-03 | An installed application opens without a connection | It shows the offline page and a retry action. Private content is unavailable. |
| WEB-04 | A user signs in, resets a password, or signs out | The application follows the account access rules and shows the result. |
| WEB-05 | An authenticated user opens a supported workflow | The application shows current records and actions permitted for the user. |
| WEB-06 | A user opens a saved application link | The application restores the route and applicable filters after any required sign-in. |
| WEB-07 | A user visits the public service address | The browser opens the application and reaches the service through the same HTTPS address. |
| WEB-08 | A developer starts the API with `dotnet run` in the project shell | The site and the API open on the same address. A separate frontend server is not necessary. |

## Confirmed decisions and precedents

Task 317 and comment 38 record the approved design and service requirements. The accepted implementation plan sets the offline and session behavior.

## Open questions

None for the selected implementation scope.
