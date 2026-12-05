# IMP-16 — Metadata-only HTTP logging (superseded)

- Status: Closed (superseded).
- Type: implementation.
- Source: [SDD 0010](../sdd/0010-api-infrastructure.md#request-logging).
- Decisions: revised `TECH-11`; `DEC-04` remains in force.
- Depends on: None.

The Production console formatter masks named structured password, token, and email fields.
It does not change which data the request middleware logs.
The former metadata-only design and its acceptance checks no longer apply.

This closure does not establish password or recovery credential secrecy under [account access](../sdd/0002-account-access.md).
[SDD 0014](../sdd/0014-integration-test-policy.md#api-infrastructure) defines integration verification.
