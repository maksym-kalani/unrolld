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

## Screenshots

| | | |
| :---: | :---: | :---: |
| [![Desktop and mobile game catalog](docs/screenshots/01-game-catalog.webp)](docs/screenshots/01-game-catalog.webp)<br>Game catalog | [![Desktop and mobile Mausritter reviews](docs/screenshots/02-game-reviews.webp)](docs/screenshots/02-game-reviews.webp)<br>Game reviews | [![Desktop and mobile campaign views with players and characters](docs/screenshots/03-campaign.webp)](docs/screenshots/03-campaign.webp)<br>Campaign |
| [![Desktop and mobile yearly recap with co-player avatars](docs/screenshots/04-recap-co-players.webp)](docs/screenshots/04-recap-co-players.webp)<br>Recap: co-players | [![Desktop and mobile yearly recap with the number of sessions as game master](docs/screenshots/05-recap-game-master.webp)](docs/screenshots/05-recap-game-master.webp)<br>Recap: game master | [![Desktop and mobile activity feed](docs/screenshots/06-feed.webp)](docs/screenshots/06-feed.webp)<br>Activity feed |

## Self-hosting

Choose a deployment method:

- [Docker Compose](docs/docker-deployment.md): run the GHCR image with PostgreSQL and persistent storage.
- [NixOS flake](docs/nixos-deployment.md): enable the NixOS module with managed or external PostgreSQL.

Both guides include configuration examples, defaults, and behavior when options are supplied or omitted.

## Development

See the [developer guide](docs/developer-guide.md) for local setup, migrations, and verification.
