<h1 align="center"><img src="docs/assets/unrolld.svg" alt="Unrolld"></h1>

[![Stand With Ukraine](https://raw.githubusercontent.com/vshymanskyy/StandWithUkraine/main/banner-direct-single.svg)](https://stand-with-ukraine.pp.ua)

Unrolld helps you keep track of the tabletop role-playing games you play. Record your sessions, write game reviews, and explore your play statistics.

## Features

- **Your play history:** track oneshots and recurring campaigns, record sessions, and keep your participation history.
- **Reviews and discovery:** rate games, share your reviews, and explore the game catalog.
- **Play statistics:** see session totals, games played, campaigns, and session counts in player and master roles.
- **Characters and groups:** keep character records and pictures, manage invitations and participants, and record session attendance.
- **Player profiles:** share profile links, keep favorites and wishlists, follow other players, and browse their activity.
- **Yearly recap:** revisit your games, sessions, co-players, reviews, and play patterns in a personal annual summary.
- **Account management:** password recovery, roles, and moderation tools.

## Self-hosting

Choose a deployment method:

- [Docker Compose](docs/docker-deployment.md): run the GHCR image with PostgreSQL and persistent storage.
- [NixOS flake](docs/nixos-deployment.md): enable the NixOS module with managed or external PostgreSQL.

Both guides include configuration examples, defaults, and behavior when options are supplied or omitted.

## Development

See the [developer guide](docs/developer-guide.md) for local setup, migrations, and verification.
