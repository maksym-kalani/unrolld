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

Select a numbered screen or use Previous and Next. Select an image to view it at full size.

<details name="user-content-unrolld-screenshots" open>
<summary>1 / 6 · Game catalog</summary>
<p id="user-content-unrolld-shot-catalog"><a href="#user-content-unrolld-shot-feed">← Previous</a> · <a href="#user-content-unrolld-shot-reviews">Next →</a></p>
<p align="center">
<a href="docs/screenshots/01-game-catalog-desktop.png"><img src="docs/screenshots/01-game-catalog-desktop.png" width="570" alt="Desktop game catalog with three illustrated game cards"></a>
<a href="docs/screenshots/01-game-catalog-mobile.png"><img src="docs/screenshots/01-game-catalog-mobile.png" width="180" alt="Mobile game catalog with the Brindlewood Bay and Cairn illustrations"></a>
</p>
</details>
<details name="user-content-unrolld-screenshots">
<summary>2 / 6 · Game reviews</summary>
<p id="user-content-unrolld-shot-reviews"><a href="#user-content-unrolld-shot-catalog">← Previous</a> · <a href="#user-content-unrolld-shot-campaign">Next →</a></p>
<p align="center">
<a href="docs/screenshots/02-game-reviews-desktop.png"><img src="docs/screenshots/02-game-reviews-desktop.png" width="570" alt="Mausritter artwork, ratings, and reviews on desktop"></a>
<a href="docs/screenshots/02-game-reviews-mobile.png"><img src="docs/screenshots/02-game-reviews-mobile.png" width="180" alt="Three Mausritter reviews and ratings on mobile"></a>
</p>
</details>
<details name="user-content-unrolld-screenshots">
<summary>3 / 6 · Campaign</summary>
<p id="user-content-unrolld-shot-campaign"><a href="#user-content-unrolld-shot-reviews">← Previous</a> · <a href="#user-content-unrolld-shot-co-players">Next →</a></p>
<p align="center">
<a href="docs/screenshots/03-campaign-desktop.png"><img src="docs/screenshots/03-campaign-desktop.png" width="570" alt="Lanterns Under Hawthorn campaign overview with sessions and participants on desktop"></a>
<a href="docs/screenshots/03-campaign-mobile.png"><img src="docs/screenshots/03-campaign-mobile.png" width="180" alt="Campaign participants and two of their character portraits on mobile"></a>
</p>
</details>
<details name="user-content-unrolld-screenshots">
<summary>4 / 6 · Yearly recap: co-players</summary>
<p id="user-content-unrolld-shot-co-players"><a href="#user-content-unrolld-shot-campaign">← Previous</a> · <a href="#user-content-unrolld-shot-game-master">Next →</a></p>
<p align="center">
<a href="docs/screenshots/04-recap-co-players-desktop.png"><img src="docs/screenshots/04-recap-co-players-desktop.png" width="570" alt="Desktop yearly recap ranking three co-players with their avatars"></a>
<a href="docs/screenshots/04-recap-co-players-mobile.png"><img src="docs/screenshots/04-recap-co-players-mobile.png" width="180" alt="Mobile yearly recap ranking Inez, Rowan, and Quill"></a>
</p>
</details>
<details name="user-content-unrolld-screenshots">
<summary>5 / 6 · Yearly recap: game master</summary>
<p id="user-content-unrolld-shot-game-master"><a href="#user-content-unrolld-shot-co-players">← Previous</a> · <a href="#user-content-unrolld-shot-feed">Next →</a></p>
<p align="center">
<a href="docs/screenshots/05-recap-game-master-desktop.png"><img src="docs/screenshots/05-recap-game-master-desktop.png" width="570" alt="Desktop yearly recap showing nine sessions as game master"></a>
<a href="docs/screenshots/05-recap-game-master-mobile.png"><img src="docs/screenshots/05-recap-game-master-mobile.png" width="180" alt="Mobile yearly recap showing nine sessions as game master"></a>
</p>
</details>
<details name="user-content-unrolld-screenshots">
<summary>6 / 6 · Activity feed</summary>
<p id="user-content-unrolld-shot-feed"><a href="#user-content-unrolld-shot-game-master">← Previous</a> · <a href="#user-content-unrolld-shot-catalog">Next →</a></p>
<p align="center">
<a href="docs/screenshots/06-feed-desktop.png"><img src="docs/screenshots/06-feed-desktop.png" width="570" alt="Desktop activity feed with reviews and first plays from followed players"></a>
<a href="docs/screenshots/06-feed-mobile.png"><img src="docs/screenshots/06-feed-mobile.png" width="180" alt="Recent activity from followed players in the mobile feed"></a>
</p>
</details>

## Self-hosting

Choose a deployment method:

- [Docker Compose](docs/docker-deployment.md): run the GHCR image with PostgreSQL and persistent storage.
- [NixOS flake](docs/nixos-deployment.md): enable the NixOS module with managed or external PostgreSQL.

Both guides include configuration examples, defaults, and behavior when options are supplied or omitted.

## Development

See the [developer guide](docs/developer-guide.md) for local setup, migrations, and verification.
