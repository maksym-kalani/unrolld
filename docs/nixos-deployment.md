# Deploy Unrolld on NixOS

The flake exports `nixosModules.default` and `packages.x86_64-linux.unrolld`. The default package is also available as `packages.x86_64-linux.default`.

## Consuming flake

Use this `flake.nix` on an x86-64 NixOS host. If your configuration uses a different Nixpkgs input, keep that input and import the Unrolld module in the same way.

Required configuration is active below. Optional options are commented out with their defaults.

```nix
{
  inputs = {
    unrolld.url = "github:maksym-kalani/unrolld/develop";
    nixpkgs.follows = "unrolld/nixpkgs";
  };

  outputs = { nixpkgs, unrolld, ... }: {
    nixosConfigurations.tabletop = nixpkgs.lib.nixosSystem {
      system = "x86_64-linux";
      modules = [
        ./configuration.nix
        unrolld.nixosModules.default
        {
          services.unrolld = {
            enable = true; # Default: false.

            # package = unrolld.packages.x86_64-linux.unrolld; # Default: flake package.
            # port = 5000; # Default: 5000; overridden by settings.Urls.
            # timeZone = "Europe/Kyiv"; # Default: null; host time zone.
            # jwtKeyFile = "/run/secrets/unrolld-jwt"; # Default: null; generates a persistent key.

            # database.createLocally = true; # Default: true; managed local PostgreSQL.
            # database.connectionStringFile = "/run/secrets/unrolld-database"; # Default: null; external mode only.

            # email.brevo.enable = false; # Default: false; logs recovery codes.
            # email.brevo.sender = "no-reply@unrolld.app"; # Default: no-reply@unrolld.app.
            # email.brevo.host = "smtp-relay.brevo.com"; # Default: smtp-relay.brevo.com.
            # email.brevo.port = 587; # Default: 587.
            # email.brevo.usernameFile = "/run/secrets/brevo-username"; # Default: null; required when enabled.
            # email.brevo.passwordFile = "/run/secrets/brevo-password"; # Default: null; required when enabled.

            # settings.Urls = "http://localhost:5000"; # Default: http://localhost:<port>.
            # settings.AllowedHosts = "*"; # Default: *.
            # settings.FileStorage.RootPath = "/var/lib/unrolld/files"; # Default: /var/lib/unrolld/files.
            # settings.Jwt.Issuer = "unrolld"; # Default: unrolld.
            # settings.Jwt.Audience = "unrolld"; # Default: unrolld.
            # settings.Jwt.AccessTokenExpirationMinutes = 15; # Default: 15 minutes.
            # settings.Jwt.RefreshTokenExpirationDays = 7; # Default: 7 days.
            # settings.ForwardedHeaders.KnownProxies = [ "127.0.0.1" ]; # Default: []; trust listed IPs only.
            # settings.Logging.LogLevel.Default = "Information"; # Default: Information.
          };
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