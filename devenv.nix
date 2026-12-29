{
  pkgs,
  lib,
  config,
  ...
}:
let
  new-migration = pkgs.writeShellScriptBin "new-migration" ''
    set -e

    if [ -z "$1" ]; then
      echo "Usage: new-migration <MigrationName>"
      exit 1
    fi

    dotnet ef migrations add "$1" \
      --project src/Unrolld.Data \
      --startup-project src/Unrolld.Api
  '';
in
{
  packages = [ 
    new-migration
    pkgs.nodejs
    pkgs.postgresql_16
  ];

  languages.dotnet = {
    enable = true;
    package = pkgs.dotnet-sdk_10;
  };

  services.postgres = {
    enable = true;
    package = pkgs.postgresql_16;
    listen_addresses = "127.0.0.1";
    port = 5432;

    initialDatabases = [
      { name = "unrolld"; }
    ];

    initialScript = ''
      CREATE USER api WITH PASSWORD 'devpassword';
      GRANT ALL PRIVILEGES ON DATABASE unrolld TO api;
      \c unrolld
      GRANT ALL ON SCHEMA public TO api;
    '';
  };

  env = {
    ASPNETCORE_ENVIRONMENT = "Development";
    FileStorage__RootPath = "${config.devenv.state}/uploads";
    ConnectionStrings__DefaultConnection =
      "Host=localhost;Port=5432;Database=unrolld;Username=api;Password=devpassword";
  };
  
  enterShell = ''
    install -d -m 700 "$FileStorage__RootPath"
    dotnet tool restore
  '';

}
