{ pkgs, module }:

let
  customUpload = "/var/lib/unrolld/files $100% ready";
in
pkgs.testers.runNixOSTest {
  name = "unrolld-deployment";

  nodes = {
    managed =
      { pkgs, ... }:
      {
        imports = [ module ];
        environment.systemPackages = [
          pkgs.curl
          pkgs.jq
        ];
        time.timeZone = "America/Toronto";
        services.unrolld = {
          enable = true;
          settings = {
            ForwardedHeaders.KnownProxies = [ "127.0.0.1" ];
            Logging.LogLevel."Unrolld.Middleware.RequestLoggingMiddleware" = "Debug";
          };
        };
        specialisation.changed.configuration.services.unrolld = {
          port = 5050;
          timeZone = "Europe/Paris";
          settings.FileStorage.RootPath = customUpload;
        };
        services.postgresql = {
          enableTCPIP = true;
          authentication = ''
            host unrolld_external unrolld_external 192.168.1.0/24 scram-sha-256
            host unrolld_external unrolld_external 2001:db8:1::/64 scram-sha-256
          '';
          ensureDatabases = [ "unrolld_external" ];
          ensureUsers = [
            {
              name = "unrolld_external";
              ensureDBOwnership = true;
            }
          ];
        };
        networking.firewall.allowedTCPPorts = [ 5432 ];
      };

    external =
      { lib, pkgs, ... }:
      {
        imports = [ module ];
        environment.systemPackages = [
          pkgs.curl
          pkgs.jq
        ];
        systemd.services.unrolld = {
          wantedBy = lib.mkForce [ ];
          serviceConfig.Restart = lib.mkForce "no";
        };
        services.unrolld = {
          enable = true;
          jwtKeyFile = "/run/unrolld-secrets/jwt";
          email.brevo = {
            enable = true;
            usernameFile = "/run/unrolld-secrets/brevo-user";
            passwordFile = "/run/unrolld-secrets/brevo-password";
          };
          database = {
            createLocally = false;
            connectionStringFile = "/run/unrolld-secrets/postgresql";
          };
        };
      };
  };

  testScript = ''
    import json
    import re
    import secrets
    import shlex
    from datetime import timedelta
    from pathlib import Path
    from tempfile import TemporaryDirectory

    def check_response(node, port, *, wait_for_boot=False):
        try:
            if wait_for_boot:
                node.wait_for_console_text(
                    r"systemd\[1\]: Reached target Multi-User System\.",
                    timeout=timedelta(seconds=120),
                )
            node.wait_until_succeeds(
                f"curl -sS -o /dev/null -w '%{{http_code}}' http://localhost:{port}/api/games | grep -x 401",
                timeout=timedelta(seconds=60),
            )
        except Exception:
            try:
                if node.is_up():
                    journal = node.succeed(
                        "journalctl --boot --no-pager --lines=80 "
                        "-u unrolld.service -u postgresql.service -u postgresql-setup.service",
                        timeout=timedelta(seconds=10),
                    )
                else:
                    entries = [
                        line for line in node.get_console_log().splitlines()
                        if re.search(r"unrolld|postgres", line, re.IGNORECASE)
                    ]
                    journal = "\n".join(entries[-80:])
                print(journal or "No Unrolld or PostgreSQL startup logs are available.")
            except Exception as error:
                print(f"Could not collect startup journals: {error}")
            raise

    def authenticate(node, port, route, fields):
        url = f"http://localhost:{port}/api/auth/{route}"
        args = shlex.quote(json.dumps(fields))
        node.succeed(
            f"token=$(curl -fsS -H 'Content-Type: application/json' -d {args} {url} | jq -er .accessToken); "
            f'curl -fsS -H "Authorization: Bearer $token" http://localhost:{port}/api/games'
        )

    start_all()

    jwt_key = "/var/lib/unrolld/secrets/jwt-key"
    custom_upload = ${builtins.toJSON customUpload}

    with subtest("default local database and generated JWT key"):
        check_response(managed, 5000, wait_for_boot=True)
        managed.fail("grep -zq '^TZ=' /proc/$(systemctl show -p MainPID --value unrolld)/environ")
        managed.succeed("test $(stat -c '%a:%U:%G' /var/lib/unrolld) = 750:root:unrolld")
        managed.succeed("test $(stat -c '%a:%U' /var/lib/unrolld/files) = 700:unrolld")
        managed.succeed("test $(stat -c '%a:%U' /var/lib/unrolld/data) = 700:unrolld")
        managed.succeed("test $(stat -c '%a:%U' /var/lib/unrolld/secrets) = 700:root")
        managed.succeed(f"test $(stat -c '%a:%U' {jwt_key}) = 600:root; test $(wc -c < {jwt_key}) = 88")
        managed.fail(f"runuser -u unrolld -- test -r {jwt_key}")
        sql = 'SELECT count(*) FROM "__EFMigrationsHistory"'
        count = managed.succeed(f"runuser -u unrolld -- psql -h /run/postgresql -d unrolld -Atc {shlex.quote(sql)}")
        assert int(count) > 0
        managed.fail(f"grep -Fq -f {jwt_key} /proc/$(systemctl show -p MainPID --value unrolld)/environ")
        managed.fail(f"grep -Fq -f {jwt_key} $(systemctl show -p WorkingDirectory --value unrolld)/appsettings.json")
        assert "/nix/store/" in managed.succeed("systemctl show -p WorkingDirectory --value unrolld")

    with subtest("one trusted proxy hop"):
        for family, label in [(4, "trusted"), (6, "untrusted")]:
            managed.succeed(
                f"curl -{family} -sS -o /dev/null -H 'X-Unrolld-Check: {label}' "
                "-H 'X-Forwarded-For: 192.0.2.10' -H 'X-Forwarded-Proto: https' http://localhost:5000/proxy-check"
            )
        entries = managed.succeed("journalctl -u unrolld -o json --no-pager")
        messages = [json.loads(line).get("MESSAGE") or "" for line in entries.splitlines()]
        trusted = next(line for line in messages if "X-Unrolld-Check: trusted" in line)
        untrusted = next(line for line in messages if "X-Unrolld-Check: untrusted" in line)
        assert "X-Original-Proto: http" in trusted and "X-Original-For:" in trusted, trusted
        assert "X-Forwarded-Proto: https" in untrusted and "X-Forwarded-For: 192.0.2.10" in untrusted, untrusted

    login = {"userName": "vm-check", "password": "Vm-Only-Check1!"}
    with subtest("rebuild applies settings and preserves data"):
        authenticate(managed, 5000, "register", dict(login, email="vm-check@example.invalid"))
        managed.succeed("touch /var/lib/unrolld/files/persisted")
        key_files = managed.succeed("ls /var/lib/unrolld/data/.aspnet/DataProtection-Keys")
        assert key_files.strip()
        managed.succeed(f"cp -p {jwt_key} /run/initial-unrolld-key")
        managed.succeed("systemctl stop unrolld.service unrolld-jwt-key.service; systemctl start unrolld.service")
        managed.succeed(f"cmp -s {jwt_key} /run/initial-unrolld-key")
        managed.succeed("systemctl stop unrolld.service")
        managed.succeed(f"mv -- /var/lib/unrolld/files {shlex.quote(custom_upload)}")
        managed.succeed("/run/current-system/specialisation/changed/bin/switch-to-configuration test")
        check_response(managed, 5050)
        managed.succeed("grep -zxq 'TZ=Europe/Paris' /proc/$(systemctl show -p MainPID --value unrolld)/environ")
        managed.fail("curl -sS -o /dev/null http://localhost:5000/api/games")
        managed.succeed(f"test -f {shlex.quote(custom_upload + '/persisted')}")
        managed.succeed(f"test $(stat -c '%a:%U' {shlex.quote(custom_upload)}) = 700:unrolld")
        managed.succeed("test ! -e /var/lib/unrolld/files")
        assert key_files == managed.succeed("ls /var/lib/unrolld/data/.aspnet/DataProtection-Keys")
        managed.succeed(f"cmp -s {jwt_key} /run/initial-unrolld-key; rm /run/initial-unrolld-key")
        authenticate(managed, 5050, "login", login)

    with subtest("external database and required connection file"):
        external.succeed("umask 077; install -d /run/unrolld-secrets; head -c 64 /dev/urandom | base64 -w 0 > /run/unrolld-secrets/jwt")
        external.succeed("umask 077; printf 'test-user\\r\\n' > /run/unrolld-secrets/brevo-user; printf 'test-password \\r\\n' > /run/unrolld-secrets/brevo-password")
        external.fail("systemctl cat postgresql.service")
        external.fail("systemctl cat unrolld-jwt-key.service")
        external.execute("systemctl start unrolld.service")
        external.wait_until_succeeds("test $(systemctl show -p ActiveState --value unrolld) = failed")

        password = secrets.token_hex(32)
        with TemporaryDirectory() as directory:
            sql = Path(directory, "database.sql")
            sql.touch(mode=0o600)
            sql.write_text(f"ALTER ROLE unrolld_external PASSWORD '{password}';\n")
            managed.copy_from_host(str(sql), "/run/unrolld-secrets/database.sql")
            managed.succeed("runuser -u postgres -- psql -v ON_ERROR_STOP=1 < /run/unrolld-secrets/database.sql")
            managed.succeed("rm /run/unrolld-secrets/database.sql")
            connection = Path(directory, "postgresql")
            connection.touch(mode=0o600)
            connection.write_text(f"Host=managed;Database=unrolld_external;Username=unrolld_external;Password={password}")
            external.copy_from_host(str(connection), "/run/unrolld-secrets/postgresql")
        external.succeed("systemctl start unrolld.service")
        check_response(external, 5000)
        for key, name in [("UsernameFile", "username"), ("PasswordFile", "password")]:
            external.succeed(
                f"grep -zxq 'Email__Brevo__{key}=/run/credentials/unrolld.service/ignore.brevo-{name}' "
                "/proc/$(systemctl show -p MainPID --value unrolld)/environ"
            )
        authenticate(external, 5000, "register", dict(login, email="vm-check@example.invalid"))
  '';
}
