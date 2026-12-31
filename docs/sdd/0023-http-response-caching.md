# HTTP response caching — SDD 0023

- Feature: `http-response-caching`
- Status: Approved
- Approved baseline: The user approved draft Git blob `0605da6a54b6e22034cfb20611645ebaf766436c` and authorized implementation.
- `no-store` revision: The user directed use of `no-store` alone for all non-storable responses.
- PRD: Not applicable. This SDD defines shared HTTP response header rules, not a business story.
- PRD source revision: Not applicable.
- Codebase inspected at: `7d0303ec6762f4b779ca01d8c3a40c9cebafc1f7`.
- Related PRDs/SDDs: [API infrastructure](0010-api-infrastructure.md#errors-and-validation), [File uploads PRD](../prd/0011-file-uploads.md#business-rules), [File uploads SDD](0018-file-uploads.md#transfer-and-errors), [Game system tags](0020-game-system-tags.md#contracts-and-access-control), [User profiles](0021-user-profiles.md#contracts-and-access-control), and [Profile favorite games](0022-profile-favorite-games.md#contracts-and-access-control).

## Context and constraints

This SDD defines when HTTP caches can store and reuse Unrolld responses.
It does not add server-side caching or change authorization, response bodies, or routes.
Resource requirements determine whether local storage or stale content is permitted.
The approved file uploads PRD still permits one hour of private reuse for successful downloads with the same credentials.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use `no-store` for sensitive responses and API errors. | HTTP caches must not store these responses. Extra directives are not necessary. | User-supplied policy; [RFC 9111 §5.2.2](https://www.rfc-editor.org/rfc/rfc9111.html#section-5.2.2). |
| Use one rule at the end of API response processing for errors. | An MVC attribute cannot cover responses that end before MVC. | User selected the final-response rule. |
| Use standard MVC `ResponseCache` where it can set the required headers. | A custom attribute is not necessary. MVC does not own headers on every error path. | User directed removal of `PrivateNoStoreAttribute`. |
| Keep the successful download policy. Use `no-store` alone for file IDs and metadata. | Successful downloads permit limited private reuse. File IDs and metadata remain non-storable. | User-directed `no-store` revision; [File uploads SDD](0018-file-uploads.md#transfer-and-errors). |
| Make other cacheable policies available without assigning them to current routes. | The resource must permit local storage or define its freshness interval first. | User-supplied policy. |

## Components and data

- `ApiErrorCacheControlMiddleware` owns `Cache-Control` on final API error responses. Use `HttpResponse.OnStarting` to register the rule before downstream components can start the response.
- Match the `/api` path segment, including requests that do not match a route. Register before routing, status code pages, rate limiting, authentication, authorization, and MVC.
- For a final status from `400` through `599`, replace `Cache-Control` with `no-store`. Do not change the status, body, or unrelated headers.
- MVC owns applicable success headers. Use `[ResponseCache(NoStore = true)]` without a `Location` argument. Do not use a custom attribute for this policy.
- The file download action owns the successful file header because the policy applies only when the action serves bytes. Do not set a download-specific header on errors.
- If static file middleware or a reverse proxy sets the static file policy, use that component as the sole owner. Do not repeat that policy in MVC.

Before this change, the file action wrote `private, no-store` on its `404` branch. The former `PrivateNoStoreAttribute` ran only in MVC.

## Contracts and access control

| Scenario | `Cache-Control` | Rule |
|---|---|---|
| Auth, private account data, staff data, and bans | `no-store` | Do not permit HTTP cache storage. This includes login, registration, and refresh responses that contain tokens. |
| Authorized reads that permit local storage but require a current response | `private, no-cache` | A private cache can store the response. It must revalidate the response before reuse. |
| Successful private file downloads that permit one hour of reuse | `private, max-age=3600, must-revalidate` | Keep the current Unrolld download policy. Revalidate before reuse after the response becomes stale. |
| Private files that require an access check before cached reuse | `private, no-cache` | Use when the resource does not permit one hour of reuse without an access check. |
| Public data with an approved freshness interval | `public, max-age=<TTL>` | The resource defines the TTL in seconds. Private and shared caches can store the response. |
| Public static files with a version or hash in the URL | `public, max-age=<TTL>, immutable` | Change the URL when the content changes. The content must not change during its freshness interval. |
| API errors | `no-store` | Apply to final API `4xx` and `5xx` responses, including authorization failures and hidden resources. |

### Current Unrolld route policies

- Set `no-store` on successful responses covered by the file ID or metadata contract. This includes catalog and user discovery responses with file references and responses that return upload metadata.
- Catalog and review reads are candidates for `private, no-cache`. Do not assign it until the applicable requirements permit local storage. Do not relax the existing catalog policy in this change.
- Keep the one-hour policy on successful picture and PDF downloads. Apply the shared `no-store` policy to failed downloads, including `404`.
- Error coverage includes model binding, validation, routing, rate limiting, bearer challenges, forbidden responses, controller errors, and exceptions before headers start.

### Directive rules

- Use `no-store` alone when the only requirement is to prevent storage. `private` and `max-age=0` do not add restrictions to `no-store`.
- For responses that permit private storage, use `private` with `no-cache` or an explicit TTL. `private` alone does not set a freshness interval.
- Use `public` only when access and response content do not depend on the caller or their permissions. `public` can permit shared caching of a response to a request with `Authorization`.
- Keep `Vary: Authorization` where a privately cacheable response depends on the bearer token. It separates cache entries by header value. The server still checks access. Do not add `Vary: Authorization` solely for caching a `no-store` response.
- `must-revalidate` applies after the response becomes stale. A private cache can reuse a fresh download after access ends without contacting the API. Already downloaded bytes remain with the user.
- Do not add a separate action attribute for ordinary successful, empty `PUT` or `DELETE` responses, or ordinary empty `POST` responses without explicit permission to cache. Existing shared policies still apply. Tokens and sensitive response data require `no-store` regardless of method.
- Do not use `204` alone to decide whether caching is permitted. An absent header does not prohibit caching. A cache can use heuristic freshness for eligible responses such as `GET 200` and `GET 404`. Set their policies explicitly.
- Do not add an action attribute when a shared rule already sets the required header. Verify the final response, including errors and early refusals.

## Migration and rollout

No database migration or client request change is necessary.
This design does not invalidate entries already stored by a cache.
Releases must preserve the successful download header and its authorization variant.
If the HTTP server or proxy rejects a request before the API handles it, the responding component owns the error header. The application callback cannot set that header.

## Requirements coverage and verification

No standalone PRD applies. The file uploads PRD retains its download criterion, [US-0011-AC-18](../prd/0011-file-uploads.md#acceptance-criteria).
Use the existing [integration test policy](0014-integration-test-policy.md) and HTTP fixtures. Check the final headers on the wire.

| Technical check | Design section | Planned verification |
|---|---|---|
| Sensitive success responses and file metadata. | Current Unrolld route policies. | Check `CacheControl.NoStore` on token, staff, ban, file ID, and metadata responses. |
| Errors that reach MVC and errors that do not. | Components and data. | Check `CacheControl.NoStore` on validation, `401`, `403`, routing and hidden-resource `404`, `429`, and handled `500` responses. |
| File downloads. | Current Unrolld route policies. | Check `private`, `max-age=3600`, `must-revalidate`, and `Vary: Authorization` on successful pictures and PDFs. Check `CacheControl.NoStore` on failed downloads. |
| Empty successful commands. | Directive rules. | Check that an ordinary bodyless command without a shared success rule does not add `Cache-Control`. |

### Sources

- [RFC 9111](https://www.rfc-editor.org/rfc/rfc9111.html) defines HTTP cache storage, freshness, and validation.
- [RFC 9110 §9.3](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.3) defines the cache rules for HTTP methods.
- [RFC 8246](https://www.rfc-editor.org/rfc/rfc8246.html) defines `immutable`.
- [ASP.NET Core response caching](https://learn.microsoft.com/aspnet/core/performance/caching/response) describes `ResponseCache` behavior.
- [API pipeline](../../src/Unrolld.Api/Extensions/WebApplicationExtensions.cs), [auth controller](../../src/Unrolld.Api/Controllers/AuthController.cs), and [file controller](../../src/Unrolld.Api/Controllers/StoredFileController.cs) show the application paths.

## Open questions and risks

- Local storage for catalog and review reads and TTLs for public resources remain resource decisions. This SDD does not select them.
- A download stream can fail after the server sends the headers. The API cannot change that response to an error with `no-store`.
- The application does not control error responses generated outside its pipeline. Check deployment configuration before making a claim about those responses.

## Implementation sequence

1. Add the shared final-response rule in the API pipeline.
2. Replace the custom attribute with standard MVC policy where it owns success headers. Apply the sensitive response policy where it is missing.
3. Remove the file action's separate `404` header. Keep the successful download headers.
4. Apply the shared `no-store` policy to the affected feature SDDs.
5. Update existing HTTP checks and verify the final responses.
