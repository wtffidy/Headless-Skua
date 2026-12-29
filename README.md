# Headless Skua

**A browser-free .NET host for the VibeSkua engine and existing AQW scripts.**

Headless Skua reuses the VibeSkua **2.1.7** core and script engine, but replaces the desktop Flash client with a native SmartFoxServer protocol session. It does not launch ActiveX, Flash, Ruffle, Chromium, Playwright, or Node.js.

> **Status: Experimental pure-protocol runtime.** The host, script engine, protocol state adapter, CLI, and remote panel are implemented. Live-game compatibility still needs broader validation; the smoke tests do not establish complete parity with the regular VibeSkua client.

## What it contains

- **Native AQW networking:** .NET TCP sockets and SmartFoxServer message framing.
- **VibeSkua core reuse:** the existing script manager, script interfaces, account-options-aware starts, CoreBots-compatible API surface, and ButlerV5 plugin.
- **2.1.7 compiler isolation:** scripts compile in a short-lived helper process using the same self-contained Headless Skua executable.
- **Account script profiles:** the host reads VibeSkua's shared per-account profile selections without loading Avalonia.
- **Protocol-backed game state:** inbound AQW packets update a local state model exposed through a headless implementation of `IFlashUtil`.
- **CLI and unattended startup:** account/server selection, script-on-start, quiet logging, and Butler controls.
- **Optional remote panel:** start/stop scripts, view status, and inspect logs from a browser on another device.

The protocol adapter follows the VibeSkua `IFlashUtil` contract. It also implements the 2.1.7 list-snapshot and multi-object read paths (`getListIfChanged` and `getGameObjects`) without needing a SWF.

## Build and run

Requirements: Git and the .NET 10 SDK on Windows x64.

On Windows, run:

```bat
Build.bat
```

The build script updates the repository and its VibeSkua submodule, restores and builds the solution, publishes a self-contained single-file Windows x64 executable, runs diagnostics, and launches Headless Skua.

The output is intentionally small:

```text
Build\\
├── HeadlessSkua.exe
├── plugins\\
│   └── ButlerV5.dll
└── panel\\
    └── index.html
```

You can also run the published executable directly:

```bat
Build\\HeadlessSkua.exe run
```

## Command-line use

Select a saved VibeSkua Manager account and server:

```bat
Build\\HeadlessSkua.exe run --account 3 --server Twilly
Build\\HeadlessSkua.exe run --account "MyAccount" --server Artix
```

Run an existing Skua C# script at startup:

```bat
Build\\HeadlessSkua.exe run --script "Dailies/0AllDailies.cs"
Build\\HeadlessSkua.exe run --script "C:\\path\\to\\YourScript.cs"
```

Combine the options for unattended startup:

```bat
Build\\HeadlessSkua.exe run --account 1 --server Twilly --script "Dailies/0AllDailies.cs" --quiet
```

Run ButlerV5:

```bat
Build\\HeadlessSkua.exe -butler PlayerName
Build\\HeadlessSkua.exe -butler PlayerName 30m
Build\\HeadlessSkua.exe -butler PlayerName 02:00:00
Build\\HeadlessSkua.exe -butler stop
```

An omitted Butler duration means follow indefinitely until stopped. Duration formats accept seconds, minutes, hours, days, or `HH:MM:SS`.

The terminal supports Midnight, Ember, and Neon themes:

```bat
Build\\HeadlessSkua.exe run --theme neon
Build\\HeadlessSkua.exe run --theme ember
Build\\HeadlessSkua.exe run --theme midnight
Build\\HeadlessSkua.exe run --no-color
```

## Protocol runtime

The login flow obtains the AQW authentication details, then connects to the selected SmartFoxServer endpoint over TCP. The session handles the SmartFox handshake, reads null-delimited messages, decompresses supported server payloads, and routes game packets into `ProtocolGameState`.

`VirtualFlashUtil` presents that state to Skua's normal services and scripts through the existing `IFlashUtil` API. Game actions are translated into protocol packets.

This is not a hidden copy of the AQW client: it does not execute the game's SWF. Protocol coverage and state fidelity must be verified against live AQW behavior. In particular, a successful build or script-engine smoke test is not proof that every login edge case, item action, quest flow, map transition, or combat mechanic behaves identically to the desktop client.

## Remote panel

The host starts a control panel on port **8788**, bound to localhost by default:

```text
http://127.0.0.1:8788
```

To expose it to devices on a trusted LAN or private VPN:

```bat
Build\\HeadlessSkua.exe run --remote
```

You can change the port with `--panel-port 8790` or disable the panel with `--no-panel`.

The panel provides character/session status, installed-script browsing, script start/stop, Butler start/stop, and recent Script, Debug, and Flash logs. Script paths refer to files on the Headless Skua host, not the device displaying the panel.

**Security:** the panel has no authentication in this version. `--remote` binds to all interfaces. Use it only on a trusted LAN/private VPN, keep the port closed to the public internet, and do not configure router port forwarding. Anyone who can reach it can use its controls.

## Plugins

Plugins are discovered from the normal VibeSkua plugin directory (`%APPDATA%\\VibeSkua\\plugins`) and the local `plugins` folder. Plugins that require Avalonia or another desktop UI cannot display windows in headless mode; background functionality may still work when its dependencies are available.

ButlerV5 is bundled in `Build\\plugins`.

## Build validation

The Windows GitHub Actions workflow currently checks:

- Restore, build, and self-contained publish against the pinned VibeSkua 2.1.7 source.
- Host diagnostics.
- The 2.1.7 protocol adapter contract for changed-list snapshots and multi-path reads.
- Remote panel API startup and the unauthenticated status response.
- Script-engine startup and a minimal script execution smoke test.

The automated checks do **not** perform a live AQW login or prove full gameplay compatibility. That needs a separate test against a real account and server.

## Development

Initialize the pinned VibeSkua submodule and build:

```bat
git submodule update --init --recursive
dotnet build HeadlessSkua.sln --configuration Release
```

The host targets .NET 10 and currently publishes for Windows x64.
