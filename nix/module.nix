{
  config,
  lib,
  pkgs,
  ...
}:
let
  inherit (lib)
    mkEnableOption
    mkIf
    mkOption
    types
    ;
  cfg = config.services.unrolld;
  brevo = cfg.email.brevo;
  brevoUsernameCredential = "ignore.brevo-username";
  brevoPasswordCredential = "ignore.brevo-password";
  json = pkgs.formats.json { };
  stateDir = "/var/lib/unrolld";
  dataDir = "${stateDir}/data";
  defaultUploadDir = "${stateDir}/files";
  uploadDir = cfg.settings.FileStorage.RootPath;
  separateUploadDir =
    lib.all (dir: !lib.hasPrefix "${dir}/" "${uploadDir}/" && !lib.hasPrefix "${uploadDir}/" "${dir}/")
      [
        dataDir
        "${stateDir}/secrets"
      ];
  generateJwtKey = cfg.jwtKeyFile == null;
  jwtKeyFile = if generateJwtKey then "${stateDir}/secrets/jwt-key" else cfg.jwtKeyFile;

  runtimePath = types.addCheck types.str (
    path:
    !builtins.hasContext path
    && lib.hasPrefix "/" path
    && path != builtins.storeDir
    && !lib.hasPrefix "${builtins.storeDir}/" path
    && !lib.hasInfix "\n" path
    && !lib.hasInfix "\r" path
    && lib.all (
      part:
      !lib.elem part [
        ""
        "."
        ".."
      ]
    ) (lib.tail (lib.splitString "/" path))
  );
  escapePercent = lib.replaceStrings [ "%" ] [ "%%" ];
  systemdUploadPath = escapePercent (builtins.toJSON uploadDir);
  setting =
    type: default: description:
    mkOption { inherit type default description; };

  settingNames =
    parents: value:
    if builtins.isAttrs value then
      lib.concatLists (lib.mapAttrsToList (name: settingNames (parents ++ [ name ])) value)
    else
      [ (lib.toLower (lib.concatStringsSep ":" parents)) ];
  publicKeys = settingNames [ ] cfg.settings;
  publicSettings = lib.recursiveUpdate cfg.settings (
    {
      Email.Brevo = {
        Enabled = brevo.enable;
        Sender = brevo.sender;
        Host = brevo.host;
        Port = brevo.port;
      };
    }
    // lib.optionalAttrs cfg.database.createLocally {
      ConnectionStrings.DefaultConnection = "Host=/run/postgresql;Port=${toString config.services.postgresql.settings.port};Database=unrolld;Username=unrolld";
    }
  );
  workingDir = pkgs.writeTextDir "appsettings.json" (builtins.toJSON publicSettings);
  setupUnits =
    lib.optional generateJwtKey "unrolld-jwt-key.service"
    ++ lib.optionals cfg.database.createLocally [
      "postgresql.service"
      "postgresql-setup.service"
    ];
in
{
  options.services.unrolld = {
    enable = mkEnableOption "the Unrolld API";

    package = mkOption {
      type = types.package;
      defaultText = lib.literalExpression "packages.x86_64-linux.unrolld";
      description = "Unrolld package to run. The flake supplies the default package.";
    };

    port = setting (types.ints.between 1 65535) 5000 ''
      Port of the default loopback listener. An explicit `settings.Urls` takes precedence.
      Privileged ports can require additional host configuration. The module does not grant a bind capability.
    '';

    timeZone = setting (types.nullOr types.str) null ''
      IANA time zone identifier for Unrolld calendar rules. If null, Unrolld uses the system time zone.
      A configured value sets `TZ` for the service only. An empty or invalid value stops startup.
    '';

    jwtKeyFile = setting (types.nullOr runtimePath) null ''
      Absolute runtime file with the JWT signing key. If null, the module creates a
      signing key on the first start in `${stateDir}/secrets/jwt-key`.
      Use a random key of at least 32 characters. Do not use `dev-key` in a supplied key.
    '';

    database = {
      createLocally = setting types.bool true ''
        Provision PostgreSQL and a database and role named `unrolld` on this host.
        Use a Unix socket and peer authentication. Do not set `connectionStringFile` in this mode.
      '';
      connectionStringFile = setting (types.nullOr runtimePath) null ''
        Absolute runtime file with the PostgreSQL connection string.
        Required when Unrolld is enabled and `createLocally` is false.
      '';
    };

    email.brevo = {
      enable = mkEnableOption "Brevo recovery email";
      sender = setting types.str "no-reply@unrolld.app" ''
        Sender email address for recovery messages.
      '';
      host = setting types.str "smtp-relay.brevo.com" ''
        SMTP relay host for recovery messages. The relay must support STARTTLS.
      '';
      port = setting (types.ints.between 1 65535) 587 ''
        SMTP relay port for recovery messages.
      '';
      usernameFile = setting (types.nullOr runtimePath) null ''
        Absolute runtime file with the Brevo SMTP username. Required when Brevo is enabled.
      '';
      passwordFile = setting (types.nullOr runtimePath) null ''
        Absolute runtime file with the Brevo SMTP password. Required when Brevo is enabled.
      '';
    };

    settings =
      setting
        (types.submodule {
          freeformType = json.type;
          options = {
            Urls = setting types.str "http://localhost:${toString cfg.port}" ''
              Semicolon-separated Kestrel listener URLs. Set these to override the default loopback listener.
            '';
            AllowedHosts = setting types.str "*" "Semicolon-separated HTTP host names that the API accepts.";
            FileStorage.RootPath = setting runtimePath defaultUploadDir ''
              Absolute path of the private, persistent directory for uploads.
              The module prepares only the default directory. Prepare custom directories and their mounts before startup.
            '';
            Jwt = {
              Issuer = setting types.str "unrolld" "Issuer of JWT access tokens.";
              Audience = setting types.str "unrolld" "Audience of JWT access tokens.";
              AccessTokenExpirationMinutes = setting types.ints.positive 15 "Access token lifetime in minutes.";
              RefreshTokenExpirationDays = setting types.ints.positive 7 "Refresh token lifetime in days.";
            };
            Logging = {
              LogLevel =
                setting
                  (types.attrsOf (
                    types.enum [
                      "Trace"
                      "Debug"
                      "Information"
                      "Warning"
                      "Error"
                      "Critical"
                      "None"
                    ]
                  ))
                  {
                    Default = "Information";
                    "Microsoft.AspNetCore" = "Warning";
                  }
                  ''
                    Minimum log levels by category. Use `Default` for categories without an entry.
                  '';
              Console.FormatterOptions = {
                AdditionalSecretProperties = setting (types.listOf types.str) [ ] ''
                  Extra structured field names to mask in Production console logs.
                '';
                IncludeScopes = setting types.bool false "Include scopes in Production console logs.";
                TimestampFormat = setting (types.nullOr types.str) null ''
                  Timestamp format for Production console logs. A null value omits timestamps.
                '';
                UseUtcTimestamp = setting types.bool false "Use UTC for Production console log timestamps.";
              };
            };
            ForwardedHeaders.KnownProxies = setting (types.listOf types.str) [ ] ''
              IP addresses of reverse proxies that can forward the client address and scheme.
              An empty list disables forwarded-header processing.
            '';
          };
        })
        { }
        ''
          Public ASP.NET Core settings written to the Nix store. Do not put secret values here.
          Use `jwtKeyFile` and `database.connectionStringFile` for application secrets.
          Use `ForwardedHeaders.KnownProxies` for proxy trust. `ForwardedHeaders_Enabled` is reserved.
        '';
  };

  config = mkIf cfg.enable {
    assertions = [
      {
        assertion = pkgs.stdenv.hostPlatform.system == "x86_64-linux";
        message = "services.unrolld supports x86_64-linux only.";
      }
      {
        assertion = separateUploadDir;
        message = "services.unrolld.settings.FileStorage.RootPath must not overlap the Unrolld data or secrets directories.";
      }
      {
        assertion = cfg.database.createLocally == (cfg.database.connectionStringFile == null);
        message = "services.unrolld.database.connectionStringFile is required only in external database mode.";
      }
      {
        assertion =
          !lib.elem "jwt:key" publicKeys && !lib.elem "connectionstrings:defaultconnection" publicKeys;
        message = "Use services.unrolld secret file options, not settings, for the JWT key and database connection string.";
      }
      {
        assertion =
          !lib.elem "forwardedheaders_enabled" (map lib.toLower (builtins.attrNames cfg.settings));
        message = "Use ForwardedHeaders.KnownProxies instead of ForwardedHeaders_Enabled in services.unrolld.settings.";
      }
      {
        assertion = !brevo.enable || (brevo.usernameFile != null && brevo.passwordFile != null);
        message = "services.unrolld.email.brevo requires usernameFile and passwordFile when enabled.";
      }
      {
        assertion = !lib.any (
          key:
          let
            normalized = lib.replaceStrings [ "__" ] [ ":" ] key;
          in
          normalized == "email:brevo" || lib.hasPrefix "email:brevo:" normalized
        ) publicKeys;
        message = "Use services.unrolld.email.brevo instead of supplying Brevo settings in services.unrolld.settings.";
      }
    ];

    users.users.unrolld = {
      description = "Unrolld service user";
      isSystemUser = true;
      group = "unrolld";
      home = dataDir;
    };
    users.groups.unrolld = { };

    systemd.tmpfiles.settings.unrolld = {
      ${stateDir}.d = {
        mode = "0750";
        user = "root";
        group = "unrolld";
      };
    }
    // lib.optionalAttrs (uploadDir == defaultUploadDir) {
      ${defaultUploadDir}.d = {
        mode = "0700";
        user = "unrolld";
        group = "unrolld";
      };
    };

    services.postgresql = mkIf cfg.database.createLocally {
      enable = true;
      ensureDatabases = [ "unrolld" ];
      ensureUsers = [
        {
          name = "unrolld";
          ensureDBOwnership = true;
        }
      ];
      authentication = lib.mkBefore "local unrolld unrolld peer";
    };

    systemd.services.unrolld-jwt-key = mkIf generateJwtKey {
      description = "Initialize the Unrolld JWT signing key";
      after = [ "systemd-tmpfiles-setup.service" ];
      serviceConfig = {
        Type = "oneshot";
        RemainAfterExit = true;
        StateDirectory = "unrolld/secrets";
        StateDirectoryMode = "0700";
        UMask = "0077";
        NoNewPrivileges = true;
        ProtectSystem = "strict";
      };
      script = ''
        set -o pipefail
        key="$STATE_DIRECTORY/jwt-key"
        if [ -e "$key" ]; then
          exit 0
        fi

        temporary=$(mktemp "$STATE_DIRECTORY/.jwt-key.XXXXXXXX")
        trap 'rm -f -- "$temporary"' EXIT
        head -c 64 /dev/urandom | base64 -w 0 > "$temporary"
        ln -T -- "$temporary" "$key"
      '';
    };

    systemd.services.unrolld = {
      description = "Unrolld API";
      wantedBy = [ "multi-user.target" ];
      wants = [ "network-online.target" ];
      requires = setupUnits;
      after = [
        "network-online.target"
        "systemd-tmpfiles-setup.service"
      ]
      ++ setupUnits;
      unitConfig.RequiresMountsFor = systemdUploadPath;
      environment = {
        ASPNETCORE_ENVIRONMENT = "Production";
        HOME = dataDir;
        UNROLLD_CREDENTIALS_DIRECTORY = "%d";
      }
      // lib.optionalAttrs (cfg.timeZone != null) {
        TZ = escapePercent cfg.timeZone;
      }
      // lib.optionalAttrs brevo.enable {
        Email__Brevo__UsernameFile = "%d/${brevoUsernameCredential}";
        Email__Brevo__PasswordFile = "%d/${brevoPasswordCredential}";
      };
      serviceConfig = {
        User = "unrolld";
        Group = "unrolld";
        WorkingDirectory = workingDir;
        ExecStart = lib.getExe cfg.package;
        LoadCredential = [
          "Jwt__Key:${escapePercent jwtKeyFile}"
        ]
        ++ lib.optional (
          cfg.database.connectionStringFile != null
        ) "ConnectionStrings__DefaultConnection:${escapePercent cfg.database.connectionStringFile}"
        ++ lib.optional (brevo.enable && brevo.usernameFile != null) "${brevoUsernameCredential}:${escapePercent brevo.usernameFile}"
        ++ lib.optional (brevo.enable && brevo.passwordFile != null) "${brevoPasswordCredential}:${escapePercent brevo.passwordFile}";
        StateDirectory = "unrolld/data";
        StateDirectoryMode = "0700";
        UMask = "0077";
        PrivateTmp = true;
        NoNewPrivileges = true;
        ProtectSystem = "strict";
        ReadWritePaths = systemdUploadPath;
        Restart = "on-failure";
        RestartSec = "5s";
      };
    };
  };
}
