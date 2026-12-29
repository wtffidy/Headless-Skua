# Architecture

## Goal

Run the existing VibeSkua script engine and scripts without the desktop application or a rendered AQW client. The host owns process lifetime, authentication, protocol networking, state projection, and headless infrastructure. It should reuse Skua services rather than reimplement script-facing game operations unnecessarily.

## Runtime layout

```text
HeadlessSkua.Host
  ├── CLI / settings / logging / shutdown
  ├── Login flow
  │     └── AQW authentication client
  ├── Game session
  │     ├── SFS TCP client
  │     ├── SmartFox protocol session
  │     ├── ProtocolGameState
  │     └── VirtualFlashUtil (IFlashUtil adapter)
  ├── Headless dependency-injection composition root
  │     ├── VibeSkua 2.1.7 Skua.Core
  │     ├── ScriptManager / ScriptInterface
  │     ├── existing script helpers and services
  │     └── plugin manager / ButlerV5
  └── Optional localhost/LAN control panel
```

There is no AQW SWF execution in this architecture: no ActiveX, Flash, Ruffle, Chromium, Playwright, or Node.js dependency.

## Protocol boundary

- `AqwAuthClient` obtains the authentication data used to enter the game.
- `SfsClient` owns the TCP connection, null-delimited message framing, send serialization, and receive loop.
- `AqwProtocolSession` performs the SmartFox handshake, connects the authenticated account, and dispatches inbound packets.
- `ProtocolGameState` projects received packets into player, map, inventory, bank, quest, monster, and combat state.
- `VirtualFlashUtil` exposes the protocol state to Skua through `IFlashUtil` and translates script-facing calls into game packets.

The state model is a projection of packets the host has observed. It must not invent success when the server has not confirmed an action. When packet coverage is missing, return an explicit unsupported/failure result where the API allows it, and log the gap.

## VibeSkua 2.1.7 compatibility

The host pins `wtffidy/VibeSkua` as a submodule and records the exact expected revision in CI. The host's `InformationalVersion` is kept aligned with the vendored core version so scripts see the matching client version.

The 2.1.7 core introduced changed-list reads for inventory/bank/quest data through `getListIfChanged`, added `IFlashUtil.GetGameObjects` for ordered multi-path reads, and moved script compilation into a short-lived helper process. The host handles the `--compile-worker` mode before console initialization, points `CompilerWorker.ExecutablePath` at its own executable, and uses `StartScriptWithAccountOptions` for CLI and panel starts so account-specific options are respected when a resolver is available. The protocol adapter implements both read contracts:
- `getListIfChanged` returns a stable SHA-256 stamp plus the current JSON, or `=` when the snapshot is unchanged.
- `getGameObjects` returns a JSON array with one value per requested path, preserving order and nulls.

The stamp is calculated from the current protocol-state snapshot. This avoids dependence on ActionScript or a browser UI thread while keeping the core's cache contract intact. The headless host also implements `IScriptOptionProfileResolver` as a read-only adapter over VibeSkua's shared `script_option_profiles.json`; it uses the current game account, the same hashed selection keys, and the Manager's script-key/storage rules.

VibeSkua continues to evolve. Every submodule update must be followed by a build, host diagnostics, protocol contract tests, panel smoke tests, and the script-engine smoke test. Interface changes should be adapted at this boundary rather than by rewriting existing scripts.

## Dependency injection

The headless composition root registers the reusable Skua core and replaces desktop-only infrastructure. It must not register Avalonia application windows or services.

For each UI dependency, choose one of:
- A headless implementation with equivalent useful behavior.
- A no-op only when the operation is genuinely optional.
- An explicit unsupported-operation result when a script requests an inherently interactive operation.

Avoid silent no-op behavior for game actions. In particular, screenshots cannot be captured from a nonexistent desktop surface, and plugins requiring UI cannot show their windows.

## Session isolation and lifecycle

The current host runs one account/session per process. Each session owns its protocol connection, game state, IFlashUtil adapter, cancellation lifetime, logs, and script runtime.

Multi-account support should use isolated service scopes. Do not share mutable game-facing singleton services between accounts.

Shutdown must cancel login, stop scripts, close the TCP socket, detach event handlers, dispose services, and leave no background receive task running.

## Security and operations

- Never log passwords, authentication tokens, or raw credential payloads.
- Keep account secrets outside source control and restrict access to local configuration files.
- Keep the control panel bound to loopback by default.
- Treat `--remote` as trusted-network-only until authentication and authorization are implemented.
- Keep per-session logs separate when multi-session support is added.
