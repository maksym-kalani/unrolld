# NixOS deployment — SDD 0026

- Feature: `nixos-deployment`
- Status: Approved
- Approved baseline: Draft Git blob `02854fbc6c11c24e751d369706ad099809327a01`, approved by the user.
- Default database revision: The user directed local PostgreSQL provisioning by default and kept the standard PostgreSQL data directory.
- Signing key revision: The user directed first-start generation and default Unrolld state under `/var/lib/unrolld`.
- Configuration revision: The user directed deployment defaults and a configurable listener port.
- Instance time zone extension: See the approved [Instance time zone SDD](0029-instance-time-zone.md#configuration-and-validation).
- Recovery email extension: Draft for [task #32](https://todo.laufin.xyz/tasks/193).
- PRD: [NixOS deployment](../prd/0017-nixos-deployment.md).
- PRD source revision: Git blob `ce8a073a84e696dad85d65e35f82b6f638020776`.
- Codebase inspected at: `d36a1e36e0c4771c85eea5f4758a748eea2171d2`.
- Related SDDs: [Project standards](0001-project-standards.md), [API infrastructure](0010-api-infrastructure.md), [Integration test policy](0014-integration-test-policy.md), and [File uploads](0018-file-uploads.md).

## Context and constraints

Deploy one Production API instance on `x86_64-linux`. Keep the current Docker and devenv entry points.
The API continues to validate file storage and apply EF Core migrations before it listens for requests.
The module does not manage TLS termination, firewall rules, external PostgreSQL resources, or backups.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use the Nixpkgs .NET builder and export the application for `x86_64-linux` only. | Reuse the framework-dependent Release publish target in `Dockerfile`. Nix supplies the SDK, runtime, and dependencies. | User selected x86-64. `Dockerfile` and `devenv.nix` select .NET 10. |
| Provision local PostgreSQL by default when Unrolld is enabled. | Use the NixOS PostgreSQL module and peer authentication. An operator can disable provisioning and use an existing database. | User selected local provisioning by default. The pinned [NixOS PostgreSQL module](https://github.com/NixOS/nixpkgs/blob/5845f98838c97f955775009bea141c8e442b692c/nixos/modules/services/databases/postgresql.nix) supplies ownership and startup ordering. |
| Give ASP.NET Core access to systemd credentials through `AddKeyPerFile`. | Use `LoadCredential` as Kavita does. Read the files directly instead of making a second config file with secret values. | User selected direct file reads. The .NET 10 ASP.NET Core shared framework supplies the provider. |
| Generate the default JWT signing key in a setup service. | A dependency creates the protected file before the API tries to load it. It does not rotate an existing key. | User directed generation. The pinned [Homebox module](https://github.com/NixOS/nixpkgs/blob/5845f98838c97f955775009bea141c8e442b692c/nixos/modules/services/web-apps/homebox.nix) uses a setup service for a persistent secret. |
| Configure Unrolld with public JSON settings and separate file options for application secrets. | Reuse `appsettings.json` binding. Use Nix types for current options and allow additional non-secret ASP.NET Core settings. | Existing configuration in `src/Unrolld.Api/appsettings.json` and the pinned [Kavita module](https://github.com/NixOS/nixpkgs/blob/5845f98838c97f955775009bea141c8e442b692c/nixos/modules/services/web-apps/kavita.nix). |
| Enable forwarded headers only for configured proxy IP addresses. | Keep the direct peer address by default. Use the standard middleware to read one trusted hop. | User selected trusted proxies. [SDD 0010](0010-api-infrastructure.md#auth-rate-limit) requires trust before IP rate limiting. |
| Prepare only the default upload directory automatically. | The operator prepares custom directories and mounts. The module does not change their ownership or permissions. | User approved this contract. The pinned [Sonarr module](https://github.com/NixOS/nixpkgs/blob/5845f98838c97f955775009bea141c8e442b692c/nixos/modules/services/misc/servarr/sonarr.nix) uses the same responsibility boundary. |

## Components and data

### Flake and package

Export `nixosModules.default`, `packages.x86_64-linux.unrolld`, and `packages.x86_64-linux.default`.
Use a flake lock for Nixpkgs. Start from revision `5845f98838c97f955775009bea141c8e442b692c`, as in `devenv.lock`.
Use `buildDotnetModule` for `src/Unrolld.Api/Unrolld.Api.csproj`, the .NET 10 SDK, and the ASP.NET Core 10 runtime.
Record the NuGet inputs for offline builds. Build from the application source and its build configuration, not from local outputs.
Use the exported package as the default service package. A consuming configuration can override it.

### Service and persistent data

Run `unrolld.service` at boot under the dedicated `unrolld` system user and group.
Create `/var/lib/unrolld` with mode `0750` and owner `root:unrolld`. This prevents the API user from replacing the secrets directory.
Use systemd to create `/var/lib/unrolld/data` with mode `0700` and the API user as owner.
Set `HOME` to `/var/lib/unrolld/data` so ASP.NET Core can retain its Linux DataProtection keys.
Make the service's working directory the store directory that contains the generated, non-secret `appsettings.json`.
Use a fixed DataProtection application name so a new working directory does not invalidate protected data.
Use `PrivateTmp` for multipart buffers. Do not store uploads in the temporary directory or working directory.

Create the default upload directory through NixOS tmpfiles with mode `0700` and the service user as owner.
Order the service after directory setup and its configured mounts. Keep startup file-storage validation in the API.
A custom upload path must be an absolute, dedicated directory outside the Nix store and web root. It must not overlap protected state directories.
The operator must create a custom directory with suitable ownership and permissions before startup.
The module must not create custom directories or change their ownership or permissions.
If the path is on a separate volume, the consuming configuration must declare its mount. Do not move files when the path changes.
Preserve literal path characters in `ReadWritePaths` and `RequiresMountsFor`. Exec-specific escaping does not apply to these directives.

### Database modes

When Unrolld is enabled, `database.createLocally` is true by default. Enable NixOS PostgreSQL in this mode.
Ensure the `unrolld` database and the `unrolld` role that owns it.
Keep the standard NixOS PostgreSQL data directory. Do not change the configured PostgreSQL state location.
Use the NixOS PostgreSQL port and `/run/postgresql` socket. Use peer authentication for the service account.
Do not set a database password or enable external PostgreSQL access for this mode.
Require both `postgresql.service` and `postgresql-setup.service` before the API starts.
The API applies migrations as the `unrolld` database owner, not as a PostgreSQL superuser.

When `database.createLocally` is false, require `database.connectionStringFile`. Do not enable or configure NixOS PostgreSQL in this mode.
The operator supplies an existing database and a role with permission to apply the current migrations.
The connection string can specify Npgsql transport and TLS settings. Use certificate verification for an external production database.

## Contracts and access control

### NixOS options

All paths to secret source files are absolute strings without Nix store references. Do not use Nix path literals for secret files.
The module generates JSON only for non-secret settings. The guide lists the option type, default, purpose, and conditions.
The module sets the Production environment, service home, and runtime credential directory. The default deployment needs no operator-supplied environment variables.

| Option under `services.unrolld` | Type | Default | Purpose and conditions |
|---|---|---|---|
| `enable` | Boolean | `false` | Install and start the service when true. |
| `package` | Package | Flake package for the host system | Set the Unrolld executable and its runtime. |
| `port` | Integer from 1 to 65535 | `5000` | Set the default loopback listener port. An explicit `settings.Urls` takes precedence. Privileged ports can require additional host configuration. |
| `timeZone` | Null or IANA time zone identifier | `null` | Set `TZ` for Unrolld only. If null, use the system time zone. The API rejects empty or invalid values. |
| `jwtKeyFile` | Null or absolute runtime path string | `null` | Generate and retain a signing key when null. A supplied key must have at least 32 characters without `dev-key`. |
| `database.createLocally` | Boolean | `true` | Use the managed local PostgreSQL database and role when Unrolld is enabled. Set to `false` for external mode. |
| `database.connectionStringFile` | Null or absolute runtime path string | `null` | Read the complete PostgreSQL connection string. Required in external mode. Do not set it in local mode. |
| `settings` | JSON submodule | Declared settings below | Configure non-secret ASP.NET Core values. Never put a secret in this option. |
| `settings.Urls` | String | `http://localhost:<port>` | Set the Kestrel listener URLs. The default binds only to loopback. |
| `settings.AllowedHosts` | String | `*` | Set the semicolon-separated list of allowed HTTP host names. Set it to the intended hosts for a public deployment. |
| `settings.FileStorage.RootPath` | Absolute path string | `/var/lib/unrolld/files` | Set a private, writable, persistent upload directory. The operator prepares custom directories and their mounts. |
| `settings.Jwt.Issuer` | String | `unrolld` | Set the issuer of access tokens. |
| `settings.Jwt.Audience` | String | `unrolld` | Set the audience of access tokens. |
| `settings.Jwt.AccessTokenExpirationMinutes` | Positive integer | `15` | Set the access-token lifetime in minutes. |
| `settings.Jwt.RefreshTokenExpirationDays` | Positive integer | `7` | Set the refresh-token lifetime in days. |
| `settings.Logging.LogLevel` | Log-level map | `Default = "Information"; "Microsoft.AspNetCore" = "Warning";` | Set default and category log thresholds. |
| `settings.Logging.Console.FormatterOptions.AdditionalSecretProperties` | List of strings | `[]` | Add structured field names to the redaction list. |
| `settings.Logging.Console.FormatterOptions.IncludeScopes` | Boolean | `false` | Include available log scopes in the console output. |
| `settings.Logging.Console.FormatterOptions.TimestampFormat` | Null or string | `null` | Include timestamps using this format when set. |
| `settings.Logging.Console.FormatterOptions.UseUtcTimestamp` | Boolean | `false` | Use UTC for console timestamps when enabled. |
| `settings.ForwardedHeaders.KnownProxies` | List of IP address strings | `[]` | Trust forwarded client IP addresses and schemes only from the listed proxy IP addresses. An empty list disables this middleware. |

Reject `Jwt:Key` and `ConnectionStrings:DefaultConnection` as public settings, using the same case rules as ASP.NET Core.
Only the module supplies a non-secret connection string for the local database.
Reject `ForwardedHeaders_Enabled` in public settings, without regard to case. Use `ForwardedHeaders.KnownProxies` to configure trusted forwarding.
The service has no capability for privileged listener ports. The operator must configure the host for such listeners.
Do not expose compile-time constants or Development tools as deployment options.

### Recovery email

[Task #32](https://todo.laufin.xyz/tasks/193) extends the module with these options under `services.unrolld.email.brevo`:

| Option | Default | Purpose |
|---|---|---|
| `enable` | `false` | Enable Brevo recovery email. When false, the API logs usable recovery codes, including in Production. |
| `sender` | `no-reply@unrolld.app` | Sender email address. |
| `host` | `smtp-relay.brevo.com` | SMTP relay host. |
| `port` | `587` | SMTP relay port, from 1 to 65535. |
| `usernameFile` | `null` | Absolute runtime path to the SMTP username. Required when enabled. |
| `passwordFile` | `null` | Absolute runtime path to the SMTP password. Required when enabled. |

Use string paths outside the Nix store, for example the decrypted paths from sops-nix.
When enabled, use `LoadCredential` with the names `ignore.brevo-username` and `ignore.brevo-password`.
The Key-per-file provider skips these names. Set `Email__Brevo__UsernameFile` and `Email__Brevo__PasswordFile` to the systemd credential paths.
The application uses the same file reader for NixOS and other deployments. It removes trailing LF or CRLF without removing spaces.
When disabled, do not add either credential or path to the unit. Do not read these files during Nix evaluation or build.
Reject Brevo settings in the module's freeform public JSON. Do not expose plaintext username or password as NixOS options.
API deployments outside the module can use the [application inputs](0002-account-access.md#configuration-and-logs).

### Secret loading

When `jwtKeyFile` is null, require the root-owned setup service before Unrolld starts.
It creates `/var/lib/unrolld/secrets` with mode `0700` and creates `jwt-key` there with mode `0600`.
Generate 64 random bytes and encode them as Base64. Write a temporary file and publish it atomically without overwriting an existing key.
Use `LoadCredential` with the generated or supplied file as `Jwt__Key`. In external mode also load `ConnectionStrings__DefaultConnection`.
Point `UNROLLD_CREDENTIALS_DIRECTORY` to the systemd credential directory. Only the path is an environment value.
Before service registration, add the standard Key-per-file provider when that directory is configured.
It maps `__` to `:` and takes precedence over public settings. Non-NixOS starts without the directory keep their existing configuration sources.
Do not log file contents or set secret values in the service environment or command line.
Require a connection file path at evaluation in external mode. Missing or invalid required secret contents must fail startup.
If the operator supplies a file, restrict access to it. Do not read any secret file during Nix evaluation or build.

### Reverse proxy

Apply ASP.NET Core Forwarded Headers Middleware before routing and IP rate limiting when the proxy list is nonempty.
Validate each proxy address at startup. Replace the framework's default trusted addresses and networks with the explicit proxy IP list.
Accept `X-Forwarded-For` and `X-Forwarded-Proto` from one trusted hop. Do not accept forwarded host values.
The proxy must replace these headers with values from the incoming connection. Do not enable unrestricted forwarded-header processing.
Do not set the framework's forwarding environment switches. Disable `recommendedProxySettings` in the guide's nginx location with explicit proxy headers.
The guide shows how to use a TLS proxy on the same host without exposing the loopback listener. Proxy configuration stays with the operator.

## Migration and rollout

No new schema migration or API contract change applies. Preserve existing startup migrations, database files, and uploads across rebuilds.
Do not enable local provisioning over an unrelated database named `unrolld`. NixOS ensures ownership for that name.
To use an existing Unrolld deployment, back up the database and uploads together. Point the module at the existing data before switching.
A rebuild applies changed unit and public settings. Restart `unrolld.service` after replacing a credential at the same path.
Before public access, register the intended initial Admin. No account or password is seeded.
The explicit user bootstrap decision of 2026-12-29 replaces only the TECH-14 seed-password policy; see [account access](0002-account-access.md).

## Requirements coverage and verification

Use disposable credentials and data in the NixOS VM checks. Leave the existing .NET application tests in their current projects.
The checks below are planned. They do not imply a successful build or deployment.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0017-AC-01 | Flake and package; Service and persistent data | Build the default package. Import the exported module in a NixOS VM, wait for `unrolld.service`, and send an HTTP request to the configured listener. |
| US-0017-AC-02 | NixOS options; Reverse proxy | Evaluate the default port, a custom port, and the explicit URL override. Assert the generated settings. Reject case-varied `ForwardedHeaders_Enabled` settings. Check that a trusted proxy supplies the client address and scheme. Check that a direct untrusted request does not. |
| US-0017-AC-03 | Secret loading | Verify default key generation and permissions. Confirm authenticated requests, key retention after setup runs again, and the supplied-file override. Check that the key is absent from public JSON and the service environment. |
| US-0017-AC-04 | Database modes | Boot a fresh VM with the default database mode. Confirm ownership, socket access, the EF migration history, and a successful API request. |
| US-0017-AC-05 | Database modes | Run the API against a separate test PostgreSQL server over TCP with a runtime connection file. Confirm that the API host does not provision local PostgreSQL. |
| US-0017-AC-06 | Service and persistent data; Migration and rollout | Switch the test system to a changed port and an operator-prepared upload path. Include spaces, `$`, and `%` in that path. Confirm the new listener and retained data. Assert that custom paths have no module-managed tmpfiles rule. Check the upload and DataProtection directories and their permissions. |
| US-0017-AC-07 | NixOS options; Migration and rollout | Evaluate the guide's consuming-flake configuration. Check instructions for both database modes and for runtime secret files. Check its nginx location with global recommended proxy settings enabled. |
| US-0017-AC-08 | Flake and package | Run `nix flake check` on x86-64 with the package build, module evaluation, and NixOS VM runtime checks. Run the existing relevant .NET checks for startup changes. |

## Open questions and risks

- No design question remains open for the selected scope. The module does not support ARM64 in this release.
- A wrong proxy address or unsafe proxy header policy can affect IP-based rate limiting. The API only trusts the explicit list.
- Use the same persistent volumes on rebuild. NixOS does not reverse a database migration when it rolls back a generation.
- Public registration before the intended initial Admin registers can give another registrant Admin access.

## Implementation sequence

1. Add the flake, lock the Nixpkgs input, and build the .NET package with pinned NuGet inputs.
2. Add credential loading and trusted proxy configuration to the existing API startup extensions.
3. Add the NixOS options, systemd service, directory setup, and optional PostgreSQL provisioning.
4. Add package and module checks. Verify both database modes and configuration changes in test VMs.
5. Document the consuming flake, runtime secrets, proxy trust, and existing first-launch procedures.
