# Unrolld

RPG campaign management API built with ASP.NET Core and PostgreSQL.

For NixOS deployment, see the [deployment guide](docs/nixos-deployment.md).

## Prerequisites

- [Nix](https://nixos.org/download) with [devenv](https://devenv.sh/getting-started/)

That's it — devenv provides .NET SDK and PostgreSQL automatically.

## Getting started

### 1. Start services

```bash
devenv up
```

This starts PostgreSQL. Run it in a separate terminal (or use `-d` for detached mode).

The local database name is `unrolld`. An existing local `app` database is not renamed automatically.
Back up data before you explicitly rename the database to `unrolld` or recreate it. Recreation deletes existing data.

### 2. Enter the dev shell

In another terminal:

```bash
devenv shell
```

### 3. Build

```bash
dotnet build Unrolld.sln
```

### 4. Run the API

```bash
dotnet run --project src/Unrolld.Api
```

The API starts at `http://localhost:8080`. Database migrations run automatically on startup.

### 5. Run tests

```bash
dotnet test Unrolld.sln
```

## EF Core migrations

Create a new migration:

```bash
dotnet ef migrations add MigrationName --project src/Unrolld.Data --startup-project src/Unrolld.Api
```

The API applies migrations at startup. Use the artwork upload route for new cover images. Back up PostgreSQL and the file volume together.

## Production environment variables

| Variable | Description | Example |
|----------|-------------|---------|
| `ConnectionStrings__DefaultConnection` | PostgreSQL connection string | `Host=db;Port=5432;Database=unrolld;Username=api;Password=secret` |
| `Jwt__Key` | JWT signing key (min 32 bytes, must not contain "dev-key") | |
| `FileStorage__RootPath` | Required absolute path to a private, writable, persistent directory outside the web root. | `/var/lib/unrolld/files` |
| `TZ` | IANA calendar time zone. Default: process time zone. | `Europe/Paris` |
