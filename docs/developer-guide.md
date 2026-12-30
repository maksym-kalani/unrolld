# Develop Unrolld

Use the project devenv environment. It provides the .NET SDK, PostgreSQL, and project tools.

## Prerequisites

Install [Nix](https://nixos.org/download) and [devenv](https://devenv.sh/getting-started/).
Clone the repository and open its root directory.

## Local setup

1. Start PostgreSQL in a separate terminal:

   ```sh
   devenv up
   ```

2. Enter the development shell in another terminal:

   ```sh
   devenv shell
   ```

   Shell entry prepares the upload directory and restores local .NET tools. Start Rider from this shell if you use it.

3. Restore and build the solution:

   ```sh
   dotnet restore Unrolld.sln
   dotnet build Unrolld.sln
   ```

4. Start the application:

   ```sh
   dotnet run --project src/Unrolld.Api
   ```

Open `http://localhost:8080` for the website. The same process serves the website and API.
The build uses Node.js and npm from the project shell to build the frontend.
Run the command again after frontend source changes.
The API applies database migrations before listening.
Swagger is available at `http://localhost:8080/swagger` in the Development environment.

The first successful registration receives Admin. No account or password is seeded.

## Frontend languages

Add a message module in `src/Unrolld.Web/src/i18n/` to add a language.
Use the same keys as `uk.ts`. Register the language code, display name, and messages in `languages.ts`.
Run the frontend tests and build after you change a message module.

## Verification

Run the solution tests from the development shell:

```sh
dotnet test Unrolld.sln
```

Check formatting without changing files:

```sh
dotnet format Unrolld.sln --verify-no-changes --severity error
```

Before a commit, run the repository's required formatter and inspect its changes:

```sh
dotnet format Unrolld.sln --severity error
```

Follow the [unit test policy](sdd/0013-unit-test-policy.md) and [integration test policy](sdd/0014-integration-test-policy.md).

## EF Core migrations

Use the repository-local `dotnet-ef` tool. Shell entry restores it; use `dotnet tool restore` if necessary.

```sh
dotnet ef migrations add MigrationName --project src/Unrolld.Data --startup-project src/Unrolld.Api
```

The development shell also provides the `new-migration MigrationName` helper.
The API applies pending migrations at startup.

## Files and configuration

The development environment prepares the upload directory through `FileStorage__RootPath`.
Use the upload API for new artwork, logos, profile pictures, character pictures, and attachments.
Back up PostgreSQL and the upload directory together when retaining development data.

Deployment settings and their defaults are documented in the [Docker guide](docker-deployment.md) and [NixOS guide](nixos-deployment.md).
Read [AGENTS.md](../AGENTS.md) and the [project standards](sdd/0001-project-standards.md) before changing the application.
