# Roadmap

## Current baseline

- [x] Separate .NET 10 host and solution.
- [x] Native SmartFox TCP client and null-delimited framing.
- [x] AQW authentication flow and SmartFox login handshake.
- [x] Protocol packet routing and in-memory player/map/inventory/quest state.
- [x] `IFlashUtil` compatibility adapter with script-facing game calls.
- [x] Headless dependency-injection composition root and script manager.
- [x] ButlerV5 plugin discovery and bundled plugin packaging.
- [x] CLI startup, script-on-start, diagnostics, and optional remote panel.
- [x] Pin VibeSkua 2.1.7 source and align the host's informational version.
- [x] Implement and smoke-test the 2.1.7 changed-list and multi-path read contracts.
- [x] Resolve 2.1.7 per-account script-option profiles from the shared VibeSkua profile store.

## Next: prove live-game behavior

- [ ] Run a real account login against a live AQW server and verify the complete login/world-ready sequence.
- [ ] Compare protocol state with the desktop client for level, currencies, HP/MP, map/cell, player identity, and connection state.
- [ ] Validate map changes, room changes, cell movement, reconnect, and disconnect handling.
- [ ] Validate inventory, bank, house inventory, equip, sell, drops, and item quantity updates.
- [ ] Validate quest loading, accepting, progress, completion, and turn-in.
- [ ] Validate monster targeting, auto attack, skills, combat state, death, and respawn.
- [ ] Run representative existing CoreBots scripts without changing their source.
- [ ] Add captured-packet fixtures and deterministic parser tests for every supported packet family.

## Keep current with VibeSkua

- [ ] Review every upstream release and update the submodule intentionally.
- [ ] Adapt new `IFlashUtil`, script-interface, model, and service contracts at the host boundary.
- [ ] Recheck headless service registrations whenever `Skua.Core.AppStartup.Services` or script constructors change.
- [ ] Test ButlerV5 against the updated core and confirm unsupported UI dependencies fail clearly.

## Reliability and operations

- [ ] Add explicit reconnect/backoff and clean session restart behavior.
- [ ] Add protocol timeouts, malformed-packet handling, and bounded receive buffers.
- [ ] Redact secrets from diagnostics and improve structured per-session logs.
- [ ] Add panel authentication before supporting remote access outside a trusted private network.
- [ ] Add account-scoped configuration and secure credential storage.
- [ ] Add isolated multi-session support only after one session is stable.
- [ ] Evaluate Windows service/container hosting after lifecycle and multi-session behavior are proven.

## Non-goals

- Rebuilding the Avalonia desktop UI.
- Running a hidden copy of the AQW SWF.
- Rewriting CoreBots or the public Skua script API without a demonstrated compatibility need.
- Claiming complete AQW compatibility based only on compilation or synthetic smoke tests.
