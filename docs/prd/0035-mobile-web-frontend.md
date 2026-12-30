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

A visitor without a valid browser session starts signed out. A valid session restores access after a reload or in a new tab of the same browser. The app does not offer to remember the user after the browser session ends. Password reset returns to sign-in. Signing out ends access on all devices when the server confirms the request. If confirmation fails, the app does not restore access in the same browser without a new sign-in.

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
| WEB-09 | A user opens the default signed-in page or selects the logo | The feed opens. It is the first main navigation item. A saved link still opens its destination. |
| WEB-10 | A user opens the main navigation | My campaigns and Users identify the two lists. The user selects their name and avatar to open their account. |
| WEB-11 | A staff user opens Administration | One entry opens the staff area. Accounts, Restrictions, and Catalog management share the same tabs. |
| WEB-12 | A user receives a campaign invitation | Notifications shows an actionable card in the message. A pending invitation stays available on that page without its message. |
| WEB-13 | A user opens the site or selects a language | The interface starts in Ukrainian by default. The browser saves the selection of Ukrainian or English across launches. |
| WEB-14 | A user with a valid browser session reloads or opens another tab | The app opens the requested page without asking the user to sign in again. An expired or revoked session returns to sign-in. |
| WEB-15 | A signed-in user opens the app or leaves it open | The Notifications menu item shows the unread total when it is greater than zero. It updates on sign-in or session restore, every minute in an active tab, and after the user marks notifications as read. |

## Confirmed decisions and precedents

Task 317 and comment 38 record the approved design and service requirements. The accepted implementation plan sets the offline behavior.
The user approved the navigation, invitation cards, and language changes in follow-up decisions. The Users list puts each name directly after the avatar.
The user selected session restore after reload and across tabs, and an unread count that updates every minute.

## Open questions

None for the selected implementation scope.
