# NixOS deployment — PRD 0017

- Feature: `nixos-deployment`
- Status: Approved
- Approved baseline: Draft Git blob `414b15b01796abdbfd2ca0fe02210b760ea0f126`, approved by the user.
- Default database revision: The user directed local PostgreSQL provisioning by default and kept the standard PostgreSQL data directory.
- Signing key revision: The user directed first-start generation and default Unrolld state under `/var/lib/unrolld`.
- Configuration revision: The user directed deployment defaults and a configurable listener port.
- Story SDD: [NixOS deployment](../sdd/0026-nixos-deployment.md).
- Related SDDs: [Project standards](../sdd/0001-project-standards.md#migration-and-rollout), [API infrastructure](../sdd/0010-api-infrastructure.md#configuration-and-key-protection), and [File uploads](../sdd/0018-file-uploads.md#storage-and-writes).

## Problem and desired outcome

NixOS operators need a supported way to install, configure, and run Unrolld from their system configuration.

## Users and scenarios

Story ID: `US-0017`.

As a NixOS operator, I want to deploy Unrolld from my system configuration so that I can rebuild it without manual installation.

- The operator enables Unrolld and provisions PostgreSQL on the same host.
- The operator enables Unrolld and connects it to an existing external PostgreSQL database.
- The operator changes the configuration and rebuilds the host without losing application data.

## Scope

- A flake with an Unrolld package and a reusable NixOS module.
- NixOS options for all supported application settings and external dependencies.
- Protected runtime files for secrets, automatic JWT signing key generation, and optional local PostgreSQL provisioning.
- Deployment instructions, flake checks, and runtime verification.

## Non-goals

- Provisioning a database or role on an external PostgreSQL server.
- Changing the API or database schema. Initial Admin registration follows [account access](0001-account-access.md).

## Business rules

1. The operator can deploy the service without installing Unrolld or its runtime dependencies manually.
2. When the operator enables Unrolld, the module provisions local PostgreSQL by default. The operator can disable provisioning and use an existing external database.
3. The module generates a random JWT signing key on first setup unless the operator supplies a key file. The generated key persists.
4. The operator can supply secrets through protected runtime files. Secret values stay outside the repository and the Nix store.
5. The module manages startup and keeps Unrolld state under `/var/lib/unrolld` by default. PostgreSQL keeps its standard data directory.
   The module prepares the default upload directory. The operator prepares any custom upload directory and its mounts.
6. The application continues to apply its database migrations at startup. Only roles are seeded. Register the intended initial Admin before public access.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0017-AC-01 | An operator imports the flake module, enables Unrolld, and rebuilds a configured NixOS host. | NixOS installs the exported package and its runtime dependencies, starts Unrolld, and the API responds. |
| US-0017-AC-02 | An operator configures Unrolld through the NixOS module. | All supported application settings are configurable, including the listener port, optional settings, and settings for external dependencies. The default deployment needs no manual environment variables. Each option documents its purpose, type, default, and required conditions. |
| US-0017-AC-03 | The operator enables Unrolld with or without a supplied signing key. | Unrolld uses the supplied file or generates a protected key on first setup. The generated key stays the same after a restart or rebuild. |
| US-0017-AC-04 | An operator enables Unrolld on a fresh host without changing the default database mode. | NixOS provisions the database and its application role. Unrolld applies its startup migrations and responds without manual database setup. |
| US-0017-AC-05 | An operator disables local provisioning and supplies an existing external PostgreSQL database. | Unrolld uses that database without provisioning a local database or role. |
| US-0017-AC-06 | An operator changes the declared configuration and rebuilds the host. | The service uses the new configuration without losing application data. Unrolld state stays under `/var/lib/unrolld` by default. The operator prepares custom upload directories before startup. A rebuild does not move uploads or change custom-directory ownership or permissions. |
| US-0017-AC-07 | An operator reads the deployment guide. | The guide gives a complete consuming-flake example and explains configuration, secret provisioning, and both database modes. |
| US-0017-AC-08 | The deployment checks run. | Flake checks verify the package build and module configuration. Runtime verification confirms that the configured service starts and responds. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source |
|---|---|
| Provision PostgreSQL on the Unrolld host by default without changing its data directory. Allow operators to disable provisioning. | The user's decisions on local PostgreSQL and its storage location. |
| Generate and retain a signing key under `/var/lib/unrolld` unless the operator supplies a key file. | The user's decisions on first-setup generation and state location. |
| Keep startup migrations and register the initial Admin before public access. | Explicit user bootstrap decision, 2026-12-29; [account access](0001-account-access.md). Supersedes only TECH-14 seed-password policy. |
| Keep uploads in a private, persistent local directory. | [File uploads](../sdd/0018-file-uploads.md#storage-and-writes). |
| Prepare the default upload directory automatically. Keep custom-directory preparation and data moves with the operator. | The user's approved deployment review decisions. |

## Open questions

None for the product scope. The SDD will define the NixOS module and its verification.
