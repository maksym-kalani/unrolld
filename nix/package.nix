{
  lib,
  buildDotnetModule,
  dotnet-sdk_10,
  dotnet-aspnetcore_10,
}:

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
            ]);
        }
      ))
    ];
  };

  projectFile = "src/Unrolld.Api/Unrolld.Api.csproj";
  nugetDeps = ./nuget-deps.json;
  dotnet-sdk = dotnet-sdk_10;
  dotnet-runtime = dotnet-aspnetcore_10;
  executables = [ "Unrolld.Api" ];

  meta = {
    description = "RPG campaign management API";
    homepage = "https://github.com/maksym-kalani/unrolld";
    license = lib.licenses.agpl3Only;
    mainProgram = "Unrolld.Api";
    platforms = [ "x86_64-linux" ];
  };
}
