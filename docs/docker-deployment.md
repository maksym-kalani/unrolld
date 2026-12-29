# Deploy Unrolld with Docker Compose

Run the published `ghcr.io/maksym-kalani/unrolld:latest` image with PostgreSQL. You need Docker with the Compose plugin.

## Configuration

Create a deployment directory. Put `compose.yaml` and a private `.env` file there. No repository checkout is required.

```dotenv
POSTGRES_PASSWORD=REPLACE_WITH_A_RANDOM_DATABASE_PASSWORD
UNROLLD_JWT_KEY=REPLACE_WITH_A_RANDOM_SIGNING_KEY
```

Generate a separate value for each secret with `openssl rand -hex 32`. Set `.env` permissions to `0600`. Keep it outside version control.

The signing key must contain at least 32 characters. Production rejects keys containing `dev-key`, regardless of case.

Use this `compose.yaml`. Required application settings are active. Optional settings are commented out with their defaults.

```yaml
services:
  db:
    image: postgres:16
    restart: unless-stopped
    environment:
      POSTGRES_DB: unrolld
      POSTGRES_USER: unrolld
      POSTGRES_PASSWORD: "${POSTGRES_PASSWORD:?Set POSTGRES_PASSWORD in .env}"
    volumes:
      - postgres-data:/var/lib/postgresql/data
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U $${POSTGRES_USER} -d $${POSTGRES_DB}"]
      interval: 5s
      timeout: 5s
      retries: 10

  api:
    image: ghcr.io/maksym-kalani/unrolld:latest
    restart: unless-stopped
    depends_on:
      db:
        condition: service_healthy
    ports:
      - "127.0.0.1:8080:8080"
    environment:
      Urls: "http://0.0.0.0:8080" # Required; default: http://localhost:5000.
      ConnectionStrings__DefaultConnection: "Host=db;Port=5432;Database=unrolld;Username=unrolld;Password=${POSTGRES_PASSWORD:?Set POSTGRES_PASSWORD in .env}" # Required; no usable default.
      Jwt__Key: "${UNROLLD_JWT_KEY:?Set UNROLLD_JWT_KEY in .env}" # Required; no usable default.
      FileStorage__RootPath: /var/lib/unrolld/files # Required; no default.

      # TZ: Europe/Kyiv # Default: process time zone.
      # AllowedHosts: "*" # Default: *.
      # Jwt__Issuer: unrolld # Default: unrolld.
      # Jwt__Audience: unrolld # Default: unrolld.
      # Jwt__AccessTokenExpirationMinutes: "15" # Default: 15 minutes.
      # Jwt__RefreshTokenExpirationDays: "7" # Default: 7 days.

      # Email__Brevo__Enabled: "false" # Default: false; logs recovery codes.
      # Email__Brevo__Sender: no-reply@unrolld.app # Default: no-reply@unrolld.app.
      # Email__Brevo__Host: smtp-relay.brevo.com # Default: smtp-relay.brevo.com.
      # Email__Brevo__Port: "587" # Default: 587.
      # Email__Brevo__Username: "${BREVO_USERNAME:?Set BREVO_USERNAME}" # Default: unset; value or file required when enabled.
      # Email__Brevo__Password: "${BREVO_PASSWORD:?Set BREVO_PASSWORD}" # Default: unset; value or file required when enabled.
      # Email__Brevo__UsernameFile: /run/secrets/brevo-username # Default: unset; replaces Username.
      # Email__Brevo__PasswordFile: /run/secrets/brevo-password # Default: unset; replaces Password.

      # ForwardedHeaders__KnownProxies__0: 172.20.0.2 # Default: []; replace this example proxy IP.
      # Logging__LogLevel__Default: Information # Default: Information.
      # UNROLLD_CREDENTIALS_DIRECTORY: /run/unrolld-credentials # Default: unset; loads settings from files.
    volumes:
      - uploads:/var/lib/unrolld/files
      - data-protection:/root/.aspnet/DataProtection-Keys
      # - ./secrets/brevo-username:/run/secrets/brevo-username:ro
      # - ./secrets/brevo-password:/run/secrets/brevo-password:ro
      # - ./credentials:/run/unrolld-credentials:ro

volumes:
  postgres-data:
  uploads:
  data-protection:
```

PostgreSQL 16 matches the development environment. For repeatable deployments, replace the moving application tag with a published version tag or digest.

## Start the application

```sh
docker compose pull
docker compose up -d
docker compose logs api
curl -i http://localhost:8080/api/games
```

Register the intended initial administrator before public access. The first successful registration receives Admin. No account is supplied automatically.