# Mobile web frontend — PRD 0035

- Feature: `mobile-web-frontend`
- Status: Approved. The user approved Git blob `3291d5adac170b707843da11e23ec5d283da0ad6` for WEB-51.
- Previous approval: The user approved Git blob `b9e0460f905ff02cad7e2baf835d043f73b57af0` and confirmed avatar placement and weekday boxes without check marks.
- Related SDD: [Mobile web frontend](../sdd/0046-mobile-web-frontend.md).

## Problem and desired outcome

Users need an Unrolld website that works on a phone and can open from the home screen.

## Users and scenarios

Signed-in users plan sessions from a campaign overview. Staff create games with tags. All users can change the interface language.

## Scope

Use the approved round7 Vellum design and its desktop and mobile journeys. Ordinary users manage campaigns, sessions, invitations, characters, game selections, reviews, follows, and notifications. Staff use the account, ban, catalog, review, and media actions available to their role. Account access includes sign-in and code-based password recovery.

## Non-goals

Offline data access, queued changes, background synchronization, and a new yearly recap screen are outside scope.

## Business rules

A visitor without a valid browser session starts signed out. A valid session restores access after a reload or in a new tab of the same browser. The app does not offer to remember the user after the browser session ends. Password reset returns to sign-in. Signing out ends access on all devices when the server confirms the request. If confirmation fails, the app does not restore access in the same browser without a new sign-in.

Show an offline page with a retry action on a failed offline launch. Do not retain private records for offline use. A disconnected action can require users to check the current record before they try again.
For loading failures other than lost access, center a card with a short explanation and a brown recovery button.
Do not show a raw request error or status code. Keep form validation separate.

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
| WEB-10 | A user opens navigation or selects their avatar | My campaigns and Users identify the two lists. On phones, a hamburger button opens navigation. A separate avatar beside it opens the user's profile. On desktop, the name and avatar open the same profile. |
| WEB-11 | A staff user opens Administration | One entry opens the staff area. Accounts, Restrictions, and Catalog management share the same tabs. |
| WEB-12 | A user receives a campaign invitation | Notifications shows an actionable card in the message. A pending invitation stays available on that page without its message. |
| WEB-13 | A user opens the site or selects a language | The interface starts in Ukrainian by default. The browser saves the selection of Ukrainian or English across launches. |
| WEB-14 | A user with a valid browser session reloads or opens another tab | The app opens the requested page without asking the user to sign in again. An expired or revoked session returns to sign-in. |
| WEB-15 | A signed-in user opens the app or leaves it open | The Notifications menu item shows the unread total when it is greater than zero. It updates on sign-in or session restore, every minute in an active tab, and after the user marks notifications as read. |
| WEB-16 | A user signs in, registers, requests a recovery code or resets a password | Center the form and the large Unrolld logo above it. Show the form title without a slogan or a second heading. Do not outline the feed on arrival. Keep keyboard focus visible on controls. Show the same recovery message for all accepted requests: “На вашу пошту було надіслано лист з кодом для відновлення доступу.” |
| WEB-17 | A user opens navigation | On phones, the language selector is in the opened navigation. On desktop, it is above the profile link. Only staff have a role icon after their visible name. |
| WEB-18 | A user creates a campaign | Open the form from My Campaigns. Let the user search for and select a game. Use the current game when the user opens the form from a game. Offer “Ваншот”, the applicable dates, an optional image, and optional invitations to multiple users. Use “Ігри по днях” and “Дата старту” for recurring schedules. Keep the saved campaign if an invitation or image upload fails. |
| WEB-19 | A user opens a campaign | Show the picture, facts, sessions, participants with all active characters, and permitted invitation and management actions together. Only Characters and History need separate tabs. Characters includes inactive records. |
| WEB-20 | A user opens the session list | Show the nearest upcoming date first. For matching past sessions, expand “Попередні сесії” to see dates from the earliest. Use the instance date even for cancellations. Today and undated sessions are not past. |
| WEB-21 | A participant views a session card | Show permitted reschedule, cancel, and absence actions on the card. Let the user select the participant for an absence. |
| WEB-22 | A user selects a game or writes a review | Change favorites or wishlist with one activation. Select one to five stars by touch, mouse, or keyboard. |
| WEB-23 | A user sees a game name or opens a game | Show the available logo immediately before the name at text height. Keep the original proportions of logos and full covers. |
| WEB-24 | A user browses games or staff create a game | Show cards with large covers, tags, descriptions, and “Перейти”. Save comma-separated tags and the new game together. Reject invalid tags before creation. |
| WEB-25 | A user opens a detail page | Use headings and space instead of repeated rules between sections and rows. Keep actions near their subject. Show saved profile and game links as pale blue chips with a decorative chain icon. On phones, stack saved links and comparable rectangular task actions vertically. Give each action in a group the same width and equal gaps. |
| WEB-26 | A user selects a campaign or oneshot image | Allow one JPEG, PNG, or WebP up to 10 MiB. Check the selection before creation. If upload fails, keep the campaign and permit another upload. |
| WEB-27 | A user opens a saved campaign | Readers can see its image. Only the active creator or current master can add, replace, or remove it before the campaign ends. |
| WEB-28 | A user opens a list | Cards share surfaces, spacing, headings and action placement. Align the desktop language and profile rows. Use the supplied Unrolld identity in the app, launcher, offline page and recovery email. |
| WEB-29 | A user opens My campaigns | Show only campaigns with current participation. Select “Триває” by default. Keep explicit filters, including “Усі”, when paging or returning from a campaign. Show the campaign picture next to the name if available. Do not show a participation switch. Keep direct campaign links available. |
| WEB-30 | A user selects a catalog game | Its cover, title and action open the same game. Heart and bookmark buttons show favorite and wishlist states. Omit the My reviews button. |
| WEB-31 | Staff create a game | Allow optional logo and cover selection with separate previews. Keep link fields and controls together. Identify failed uploads and permit retry without another game. |
| WEB-32 | A user opens their profile or administration | The profile overview includes account actions. A pencil on the avatar opens the image upload. The account buttons have equal widths and gaps. The last button signs out on all devices and has a distinct color when available. Show available avatars in the staff account list. |
| WEB-33 | A user reads reviews | Use the same card on game and profile pages. Link visible authors by nickname with an avatar. Show the linked game and logo on profiles. |
| WEB-34 | A user opens the app offline or receives a recovery message | The offline screen retains language and retry. The Ukrainian email shows the logo and a copyable code without links. |
| WEB-35 | A manager invites a participant | Show a list of visible users. Search by username after each character change. Exclude current participants. Require selection, not a typed ID. |
| WEB-36 | An action needs no further input | Apply ordinary actions in one click, including invitation responses and follow changes. Keep confirmation for deletion, leaving, participant removal, authority changes and other high-risk actions. Prevent duplicate submissions. |
| WEB-37 | A recipient opens Notifications | Open Unread first. Mark displayed messages as read automatically. Keep them visible until the list refreshes. Update the unread count. Keep pending invitations available. |
| WEB-38 | A recipient manages unread messages | Replace individual and page actions with “Позначити усі прочитаними”. Apply it across all pages. Hide it when no unread notifications remain, even if read cards or invitations are visible. Do not skip unread messages when the list changes. |
| WEB-39 | A participant creates a character | Allow an optional portrait with a preview. If the upload fails, keep the character and allow a retry without a duplicate. |
| WEB-40 | A reader views campaign participants | Show each active character's portrait to the right of its name if available. Keep all active names visible. |
| WEB-41 | A user reads the feed, notifications or pending invitations | Show the instance time in `HH:mm dd.MM.yyyy` format. Keep first plays date-only. For a new follower, show the visible username, profile link and available avatar. Do not disclose hidden profile details. |
| WEB-42 | A reader opens a visible profile | Put Favorites and Wishlist on separate tabs instead of the overview. Use catalog cards, search, tags, sorting and pages. Support both directions for selection date. Show the most recent selections first by default. |
| WEB-43 | A user must confirm a high-risk action | Ask a short question that identifies the target. Explain the actual effect and any recovery limits. Give the action and the safe alternative distinct labels. Do not repeat the trigger as the entire dialog. |
| WEB-44 | The page loads unread notifications in either list | Use a warm background, a contrasting strip and a “Нове” label. Keep this distinction after automatic reading until the list refreshes. Do not highlight previously read cards. |
| WEB-45 | A user filters or searches a list | Use the brown “Запросити учасника” button style for “Застосувати” and “Пошук”. Include profile collections and staff lists. On Users and My campaigns, start one Filters disclosure closed. Keep Search or Apply outside it. Keep the relationship tabs and campaign creation action visible. |
| WEB-46 | A user creates or changes a schedule, including oneshot conversion | Show each weekday in a rectangular box. Let users select multiple days. Make the entire box clickable. Change its fill and border on selection. Do not show a check mark. |
| WEB-47 | A user creates a campaign or creates or edits a character | Use a switch for “Ваншот” and “Активний персонаж”. Keep the existing defaults and field visibility rules. Support keyboard use for switches and weekdays. |
| WEB-48 | A user reads the feed, notifications or invitations | Use a natural sentence for each known event. Keep the avatar immediately before the visible username. Link visible usernames to profiles and campaign names to campaign overviews. Keep links to relevant sessions, reviews and games. Omit unavailable details. Do not repeat the sentence as a heading. |
| WEB-49 | A campaign or oneshot appears in the interface | Show the available game logo before the name in lists, profiles, campaign headings, feed items, notifications and invitations. Keep the campaign picture separate. A missing or hidden game must not hide the campaign. |
| WEB-50 | A user opens a campaign without a session filter | Select “Заплановано”. Hide the archive, including its collapsed header. Keep “Усі” and other explicit filters when paging or returning from a session. Show the archive only for matching past sessions. |
| WEB-51 | A protected page cannot load because the user must sign in again. | Open sign-in instead of a 401 error card. Show “Увійдіть знову, щоб продовжити”. After sign-in, return to the permitted page with its filters. Keep incorrect password errors on the form. |
| WEB-52 | A user opens a visible profile overview | Only Admin and Moderator see the Moderation group and restriction history. They can restrict another account with a lower role. Admin can grant a role and edit links for another account. Admin can delete another User or Moderator who has no Admin role. Keep self-service actions separate. After a restriction or deletion hides the profile, return to Users. Keep hidden account details, restriction replacement and lifting in Administration. |

## Confirmed decisions and precedents

The user approved profile link action variant B. Put the owner's Add link or Edit links button below the empty text or saved list, aligned left. Use subtle underlined text, the avatar pencil shape and a tap target of at least 44 pixels. Do not show the link action on other profiles. Retain saved addresses that cannot be linked.
The user approved equal-width mobile task actions for staff accounts, campaign details, game management, media, reviews, files, invitations and link editor rows. Keep desktop layouts, icon toggles, navigation, pagers, dialog footers and deliberate single-action layouts unchanged. Use the existing brown primary style only for the staff account Delete account trigger among the existing delete controls. Keep its confirmation.

The user selected separate image uploads, date filters, participant selection, and initial tags in the web review.
This revision adds only the campaign image from [phase 2](0011-file-uploads.md#scope). Other campaign files remain outside scope.

Task 317 and comment 38 record the approved design and service requirements. The accepted implementation plan sets the offline behavior.
The user approved the navigation, invitation cards, and language changes in follow-up decisions. The Users list puts each name directly after the avatar.
The user selected session restore after reload and across tabs, and an unread count that updates every minute.
The user selected persistent highlighting until refresh, linked event details and game logos for both campaign modes.
Use [notification visibility](0018-notifications.md#business-rules) and [feed visibility](0033-followed-user-activity-feed.md#access-and-visibility).

## Open questions

None for the selected implementation scope.
