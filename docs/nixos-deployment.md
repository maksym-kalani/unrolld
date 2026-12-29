# Deploy Unrolld on NixOS

The flake exports `nixosModules.default` and `packages.x86_64-linux.unrolld`. The default package is also available as `packages.x86_64-linux.default`.

## Consuming flake

Use this `flake.nix` on an x86-64 NixOS host. Keep the host's existing `configuration.nix` and its hardware configuration import.
Keep `system.stateVersion` in the existing host configuration.
If your configuration uses a different Nixpkgs input, keep that input and import the Unrolld module in the same way.

```nix
{
  description = "NixOS host with Unrolld";

  inputs = {
    unrolld.url = "github:maksym-kalani/unrolld";
    nixpkgs.follows = "unrolld/nixpkgs";
  };

  outputs = { nixpkgs, unrolld, ... }: {
    nixosConfigurations.tabletop = nixpkgs.lib.nixosSystem {
      system = "x86_64-linux";
      modules = [
        ./configuration.nix
        unrolld.nixosModules.default
        {
          services.unrolld.enable = true;
        }
      ];
    };
  };
}
```

1. Rebuild the host with `sudo nixos-rebuild switch --flake .#tabletop`.
2. Check the service with `systemctl status unrolld.service`.
3. Send `curl -i http://localhost:5000/api/games`. Expect `401 Unauthorized` without a bearer token.
4. Register the intended initial Admin before you give other users access. Only roles are seeded; no account or password is supplied. The first successful registration receives Admin. Later registrations receive User, even if existing accounts are deleted or disabled and no Admin remains.

Use `journalctl -u unrolld.service -b` to inspect startup errors. The API validates its upload directory and applies database migrations before it listens.

## Defaults and listener port

The default deployment needs no application environment variables or `.env` file. The module sets the Production environment and supplies the configuration.
It uses a local database, a generated JWT signing key, and persistent uploads. The options below list the other defaults.

To change the port without exposing the listener on the network, set `services.unrolld.port = 8080;`.
Use `services.unrolld.settings.Urls` instead if you need a different bind address or more than one listener. An explicit `Urls` overrides `port`.
The service runs without a capability for privileged ports. Such ports can require additional host configuration, including loopback listeners.
Use the default high port behind a TLS proxy unless you configure those permissions yourself.

## Instance time zone

Unrolld uses the system time zone by default. To use a different time zone, set `services.unrolld.timeZone = "Europe/Paris";` and rebuild the host.
The module sets `TZ` for Unrolld only. It does not change `time.timeZone`. Use a valid IANA time zone identifier. An empty or invalid value stops startup.
The setting applies to calendar rules. Exact event timestamps stay in UTC.

## Runtime secrets

Use an absolute path string such as `"/run/secrets/unrolld-jwt"`. Do not use a Nix path literal, `builtins.readFile`, or `environment.etc.*.text` for secrets.
Keep secret source files out of the flake directory and the Nix store. Use root ownership and mode `0600`.
Systemd reads these files for the service. The module does not copy the values to JSON, the process environment, or the command line.

By default, first startup generates the JWT signing key at `/var/lib/unrolld/secrets/jwt-key`. Restarts and rebuilds keep the existing key.
To use your own key, set `services.unrolld.jwtKeyFile` to its protected path. Make the file available before `unrolld.service` starts.
If you replace a secret at the same path, run `sudo systemctl restart unrolld.service`. Changing the JWT key invalidates previously signed access tokens.

## Database modes

**Managed PostgreSQL (default).** When you enable Unrolld, the module creates the local `unrolld` database and its owner role by default.
The service connects through `/run/postgresql` with peer authentication. Do not supply a password or connection string for this mode.
NixOS manages the PostgreSQL version and data directory. If you change its authentication rules, preserve peer access for the `unrolld` service user.
Do not select this mode if the local cluster already uses the `unrolld` database name for a different application.

**Existing PostgreSQL.** Use a database and login role that can apply the Unrolld migrations. The module does not create either resource in this mode.
Disable local provisioning and set the connection string file:

```nix
database = {
  createLocally = false;
  connectionStringFile = "/var/lib/unrolld/secrets/postgresql";
};
```

Before the first rebuild in external mode, create the connection string file with mode `0600` in a root-only directory.
Use one line with your own values:

```text
Host=db.example.org;Port=5432;Database=unrolld;Username=unrolld;Password=<password>;SSL Mode=VerifyFull
```

If the server uses a private certificate authority, add `Root Certificate=<path>` with a CA certificate path that the service can read.

## Module options

All names below are relative to `services.unrolld`. Additional public ASP.NET Core settings can go in `settings`.
Do not put any credentials in `settings`. Unrolld does not expose Development tools in this service.

| Option | Type | Default | Purpose and conditions |
|---|---|---|---|
| `enable` | Boolean | `false` | Install and start the service. |
| `package` | Package | Exported Unrolld package | Override the package if necessary. |
| `port` | Integer from 1 to 65535 | `5000` | HTTP port for the loopback listener. Applies unless `settings.Urls` is set explicitly. Privileged ports can require additional host configuration. |
| `timeZone` | Null or IANA time zone identifier | `null` | Set `TZ` for Unrolld. If null, the service uses the system time zone. |
| `jwtKeyFile` | Null or runtime path string | `null` | Generate and keep a key when null. A supplied key must contain at least 32 characters and must not contain `dev-key`. |
| `database.createLocally` | Boolean | `true` | Provision local PostgreSQL when Unrolld is enabled. Set to `false` for an existing database. |
| `database.connectionStringFile` | Null or runtime path string | `null` | Required in external mode only. Holds the Npgsql connection string. |
| `settings` | JSON attribute set | Defaults below | Supply public ASP.NET Core settings. |
| `settings.Urls` | String | `http://localhost:<port>` | Kestrel listener URLs separated by semicolons. An explicit value overrides `port`. |
| `settings.AllowedHosts` | String | `*` | HTTP host names separated by semicolons. Use the public host name for access through a proxy. |
| `settings.FileStorage.RootPath` | Absolute path string | `/var/lib/unrolld/files` | Dedicated persistent upload directory. The module prepares only the default path. Prepare custom directories and declare their mounts yourself. |
| `settings.Jwt.Issuer` | String | `unrolld` | Access token issuer. |
| `settings.Jwt.Audience` | String | `unrolld` | Access token audience. |
| `settings.Jwt.AccessTokenExpirationMinutes` | Positive integer | `15` | Access token lifetime in minutes. |
| `settings.Jwt.RefreshTokenExpirationDays` | Positive integer | `7` | Refresh token lifetime in days. |
| `settings.Logging.LogLevel` | Map of category names to log levels | `Default = "Information"; "Microsoft.AspNetCore" = "Warning";` | Minimum log level per category. |
| `settings.Logging.Console.FormatterOptions.AdditionalSecretProperties` | List of strings | `[]` | Extra structured fields to mask. This does not mask raw request text. |
| `settings.Logging.Console.FormatterOptions.IncludeScopes` | Boolean | `false` | Include log scopes. |
| `settings.Logging.Console.FormatterOptions.TimestampFormat` | Null or string | `null` | Set the timestamp format. A null value omits timestamps. |
| `settings.Logging.Console.FormatterOptions.UseUtcTimestamp` | Boolean | `false` | Use UTC if timestamps are enabled. |
| `settings.ForwardedHeaders.KnownProxies` | List of IP address strings | `[]` | Enable forwarded client addresses and schemes from the listed proxies only. |

## Password recovery email

Brevo email is disabled by default. When disabled, the service logs usable recovery codes at `Warning`, including in Production. Restrict access to these logs.
When enabled, failed sends stay pending. They do not cause the service to log recovery codes.

For NixOS, set these options under `services.unrolld`:

```nix
email.brevo = {
  enable = true;
  sender = "no-reply@unrolld.app";
  host = "smtp-relay.brevo.com";
  port = 587;
  usernameFile = "/run/secrets/brevo-username";
  passwordFile = "/run/secrets/brevo-password";
};
```

Use absolute runtime file paths, such as decrypted sops-nix secret paths. Do not put the values in `settings`, Git, or the Nix store.
Systemd makes the files available to the service only when Brevo is enabled. You can omit `sender`, `host`, and `port` to use the defaults shown above.

For API deployments outside the NixOS module, use these environment inputs:

| Input | Purpose |
|---|---|
| `Email__Brevo__Enabled` | Set `true` to enable email. Set `false` or leave it unset to use the log fallback. |
| `Email__Brevo__Sender` | Sender email address. Default: `no-reply@unrolld.app`. |
| `Email__Brevo__Host` | SMTP relay host. Default: `smtp-relay.brevo.com`. |
| `Email__Brevo__Port` | SMTP relay port. Default: `587`. |
| `Email__Brevo__Username` | Supply the Brevo SMTP username directly. |
| `Email__Brevo__UsernameFile` | Supply the runtime file path for the username. |
| `Email__Brevo__Password` | Supply the Brevo SMTP password directly. |
| `Email__Brevo__PasswordFile` | Supply the runtime file path for the password. |

For each credential, use its value or its file, not both. You can use a file for one and a value for the other.
Enabled mode rejects missing, blank, or unreadable credentials at startup. Disabled mode ignores all other Brevo inputs.
The API removes trailing LF or CRLF from credential files. It does not trim credentials supplied directly.

## TLS reverse proxy

For public access, keep the API on loopback and terminate HTTPS at your proxy. Enable forwarding only from the proxy's connection address.
If you change the API port, set the proxy upstream port to the same value.
Use one proxy hop. Replace `X-Forwarded-For` and `X-Forwarded-Proto` at that proxy. Do not pass the caller's values through.
Only trust a proxy address if untrusted clients cannot connect to the API from that address.
Use `ForwardedHeaders.KnownProxies` to configure trust. The module rejects `ForwardedHeaders_Enabled` in `settings`, including case-varied names.
Do not enable unrestricted forwarding through framework environment switches.

For example, after initial Admin registration, add this to the consuming NixOS configuration. Use a real DNS name and certificate contact address.

```nix
{
  services.unrolld.settings = {
    AllowedHosts = "unrolld.example.org";
    ForwardedHeaders.KnownProxies = [ "127.0.0.1" ];
  };

  security.acme = {
    acceptTerms = true;
    defaults.email = "operator@example.org";
  };

  services.nginx = {
    enable = true;
    virtualHosts."unrolld.example.org" = {
      enableACME = true;
      forceSSL = true;
      locations."/" = {
        proxyPass = "http://127.0.0.1:5000";
        recommendedProxySettings = false;
        extraConfig = ''
          client_max_body_size 33m;
          proxy_set_header Host $host;
          proxy_set_header X-Forwarded-For $remote_addr;
          proxy_set_header X-Forwarded-Proto $scheme;
        '';
      };
    };
  };

  networking.firewall.allowedTCPPorts = [ 80 443 ];
}
```

## Persistent data

Unrolld keeps its own state under `/var/lib/unrolld` by default. PostgreSQL keeps its standard NixOS data directory.
The service owns `files` and `data`, with mode `0700`. ASP.NET Core saves DataProtection keys in `data/.aspnet/DataProtection-Keys`.
Only root can access the managed `secrets` directory. Keep the generated signing key in protected backups.
Back up the database and upload directory together. Keep a protected backup of the DataProtection keys.
The module creates the default upload directory. For a custom path, prepare a dedicated directory owned by `unrolld`, with mode `0700`.
Declare any separate mount in the host configuration. The service waits for that mount before startup.
The module does not create custom upload directories or change their ownership or permissions. Startup fails if the directory is missing or invalid.
If you change the upload path, stop the service and move the existing files before you use the new path. A rebuild does not move these files.
A NixOS rollback does not reverse database migrations.

## Flake checks

Run `nix flake check` from an Unrolld checkout on an x86-64 builder with NixOS VM test support.
The checks build the package, evaluate module configuration, and boot test VMs for both PostgreSQL modes.
The VM tests check HTTP responses, proxy trust, and persistence across a configuration change.
