{
  lib,
  buildDotnetModule,
  dotnet-sdk_10,
  dotnet-aspnetcore_10,
  buildNpmPackage,
  nodejs_24,
}:

let
  frontend = buildNpmPackage {
    pname = "unrolld-web";
    version = "0.0.0-unstable";
    src = lib.cleanSourceWith {
      src = ../src/Unrolld.Web;
      filter = path: type: type != "directory" || !(lib.elem (baseNameOf path) [ "node_modules" "dist" ]);
    };
    nodejs = nodejs_24;
    npmDepsHash = "sha256-Mp88DxiPtfsCFiCDu+PS+BCuAsmXUCh+rFVE+A4gDWw=";
    installPhase = ''
      runHook preInstall
      mkdir -p "$out"
      cp -R dist/. "$out/"
      runHook postInstall
    '';
  };
in
buildDotnetModule {
  pname = "unrolld";
  version = "0.0.0-unstable";

  src = lib.fileset.toSource {
    root = ../.;
    fileset = lib.fileset.unions [
      ../.editorconfig
      ../Directory.Build.props
      (lib.fileset.fromSource (
        lib.cleanSourceWith {
          src = ../src;
          filter =
            path: type:
            type != "directory"
            || !(lib.elem (baseNameOf path) [
              "bin"
              "obj"
              "node_modules"
              "dist"
            ]);
        }
      ))
    ];
  };

  projectFile = "src/Unrolld.Api/Unrolld.Api.csproj";
  nugetDeps = ./nuget-deps.json;
  dotnet-sdk = dotnet-sdk_10;
  dotnet-runtime = dotnet-aspnetcore_10;
  dotnetFlags = [
    "-p:BuildFrontend=false"
    "-p:FrontendDist=${frontend}"
  ];
  executables = [ "Unrolld.Api" ];

  meta = {
    description = "RPG campaign management API";
    homepage = "https://github.com/maksym-kalani/unrolld";
    license = lib.licenses.agpl3Only;
    mainProgram = "Unrolld.Api";
    platforms = [ "x86_64-linux" ];
  };
}
