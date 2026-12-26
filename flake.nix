{
  description = "Unrolld API and NixOS deployment module";

  inputs.nixpkgs.url = "github:NixOS/nixpkgs/nixpkgs-unstable";

  outputs =
    { self, nixpkgs }:
    let
      system = "x86_64-linux";
      pkgs = nixpkgs.legacyPackages.${system};
    in
    {
      packages.${system} = rec {
        unrolld = pkgs.callPackage ./nix/package.nix { };
        default = unrolld;
      };

      nixosModules.default = {
        imports = [ ./nix/module.nix ];
        services.unrolld.package = nixpkgs.lib.mkDefault self.packages.${system}.unrolld;
      };

      checks.${system} = {
        package = self.packages.${system}.unrolld;
        module = import ./nix/check-module.nix {
          inherit pkgs;
          inherit (nixpkgs.lib) nixosSystem;
          module = self.nixosModules.default;
        };
        deployment = import ./nix/vm-test.nix {
          inherit pkgs;
          module = self.nixosModules.default;
        };
      };
    };
}
