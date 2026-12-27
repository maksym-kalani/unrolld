{
  pkgs,
  nixosSystem,
  module,
}:
let
  lib = pkgs.lib;
  evaluate =
    options:
    (nixosSystem {
      system = pkgs.stdenv.hostPlatform.system;
      modules = [
        module
        {
          system.stateVersion = "26.11";
          services.unrolld = {
            enable = true;
          }
          // options;
        }
      ];
    }).config;
  config = evaluate {
    port = 5080;
    timeZone = "Europe/Paris";
    jwtKeyFile = "/run/secrets/jwt";
    database = {
      createLocally = false;
      connectionStringFile = "/run/secrets/postgresql";
    };
    settings = {
      AllowedHosts = "api.example.org";
      Jwt.AccessTokenExpirationMinutes = 20;
    };
  };
  local = evaluate { };
  emptyTimeZone = evaluate { timeZone = ""; };
  explicitUrls = evaluate {
    port = 5080;
    settings.Urls = "http://127.0.0.1:5090";
  };
  disabled = evaluate { enable = false; };
  invalid = evaluate {
    database.createLocally = false;
    settings."jWT:kEy" = "not-a-secret";
  };
  invalidMixed = evaluate { database.connectionStringFile = "/run/secrets/postgresql"; };
  invalidUpload = evaluate { settings.FileStorage.RootPath = "/var/lib/unrolld/secrets"; };
  invalidForwarding = evaluate { settings.ForwardedHeaders_Enabled = true; };
  invalidForwardingCase = evaluate { settings.fORWARDEDhEADERS_eNABLED = "true"; };
  invalidForwardingObject = evaluate { settings.fORWARDEDhEADERS_eNABLED = { }; };
  customUpload = evaluate { settings.FileStorage.RootPath = "/srv/unrolld/files $100% ready"; };
  hasError =
    text: cfg: lib.any (entry: !entry.assertion && lib.hasInfix text entry.message) cfg.assertions;
in
assert !config.services.postgresql.enable;
assert !disabled.services.postgresql.enable;
assert !(disabled.systemd.services ? unrolld-jwt-key);
assert !(config.systemd.services ? unrolld-jwt-key);
assert lib.elem "Jwt__Key:/run/secrets/jwt"
  config.systemd.services.unrolld.serviceConfig.LoadCredential;
assert !(hasError "services.unrolld" config);
assert local.services.postgresql.enable;
assert !(hasError "services.unrolld" local);
assert local.services.unrolld.timeZone == null;
assert !(local.systemd.services.unrolld.environment ? TZ);
assert config.systemd.services.unrolld.environment.TZ == "Europe/Paris";
assert emptyTimeZone.systemd.services.unrolld.environment.TZ == "";
assert local.services.unrolld.settings.Urls == "http://localhost:5000";
assert explicitUrls.services.unrolld.settings.Urls == "http://127.0.0.1:5090";
assert
  local.systemd.services.unrolld.serviceConfig.LoadCredential == [
    "Jwt__Key:/var/lib/unrolld/secrets/jwt-key"
  ];
assert hasError "FileStorage.RootPath must not overlap" invalidUpload;
assert hasError "Use ForwardedHeaders.KnownProxies" invalidForwarding;
assert hasError "Use ForwardedHeaders.KnownProxies" invalidForwardingCase;
assert hasError "Use ForwardedHeaders.KnownProxies" invalidForwardingObject;
assert !(hasError "services.unrolld" customUpload);
assert
  customUpload.systemd.services.unrolld.unitConfig.RequiresMountsFor
  == ''"/srv/unrolld/files $100%% ready"'';
assert
  customUpload.systemd.services.unrolld.serviceConfig.ReadWritePaths
  == ''"/srv/unrolld/files $100%% ready"'';
assert builtins.attrNames customUpload.systemd.tmpfiles.settings.unrolld == [ "/var/lib/unrolld" ];
assert local.systemd.tmpfiles.settings.unrolld."/var/lib/unrolld/files".d.mode == "0700";
assert local.systemd.tmpfiles.settings.unrolld."/var/lib/unrolld/files".d.user == "unrolld";
assert hasError "Use services.unrolld secret file options" invalid;
assert hasError "connectionStringFile is required only in external database mode" invalid;
assert hasError "connectionStringFile is required only in external database mode" invalidMixed;
pkgs.runCommand "unrolld-module-check" { nativeBuildInputs = [ pkgs.jq ]; } ''
  jq -e '
    .AllowedHosts == "api.example.org" and
    .Urls == "http://localhost:5080" and
    .Jwt.AccessTokenExpirationMinutes == 20 and
    .Jwt.Key == null and
    .ConnectionStrings.DefaultConnection == null
  ' ${config.systemd.services.unrolld.serviceConfig.WorkingDirectory}/appsettings.json
  touch "$out"
''
