<p align="center">
    <img src="External/logo.png" alt="Luna Multiplayer logo"/>
</p>

<p align="center">
    <a href="https://github.com/xiaochen4097/LunaMultiplayer-fix/releases"><img src="https://img.shields.io/github/v/release/xiaochen4097/LunaMultiplayer-fix?style=flat&logo=github&logoColor=white" alt="Latest release" /></a>
    <a href="https://github.com/xiaochen4097/LunaMultiplayer-fix/releases"><img src="https://img.shields.io/github/downloads/xiaochen4097/LunaMultiplayer-fix/total.svg?style=flat&logo=github&logoColor=white" alt="Total downloads" /></a>
    <a href="https://github.com/xiaochen4097/LunaMultiplayer-fix/commits/master"><img src="https://img.shields.io/github/last-commit/xiaochen4097/LunaMultiplayer-fix/master.svg?style=flat&logo=github&logoColor=white" alt="Last commit" /></a>
    <a href="https://github.com/xiaochen4097/LunaMultiplayer-fix/issues"><img src="https://img.shields.io/github/issues/xiaochen4097/LunaMultiplayer-fix.svg?style=flat&logo=github&logoColor=white" alt="Issues" /></a>
    <a href="./LICENSE"><img src="https://img.shields.io/badge/license-MIT%20%2B%20NO%20CLAUDE%20(MITNC--1.0)-blue.svg?style=flat" alt="License" /></a>
</p>

<p align="center">
    <a href="https://github.com/LunaMultiplayer/LunaMultiplayer"><img src="https://img.shields.io/badge/Upstream-LunaMultiplayer-4265f4.svg?style=flat&logo=github" alt="Upstream repository" /></a>
    <a href="https://forum.kerbalspaceprogram.com/index.php?/topic/168271-131-luna-multiplayer-lmp-alpha"><img src="https://img.shields.io/badge/KSP%20Forum-Post-4265f4.svg?style=flat" alt="KSP forum post"/></a>
    <a href="https://discord.gg/wKVMhWQ"><img src="https://img.shields.io/discord/378456662392045571.svg?style=flat&logo=discord&label=LMP%20Discord" alt="Chat on Discord"/></a>
</p>

---

<p align="center">
  <a href="https://github.com/xiaochen4097/LunaMultiplayer-fix/releases/latest"><img src="External/downloadIcon.png" alt="Download" height="85" width="300"/></a>
  <a href="https://github.com/LunaMultiplayer/LunaMultiplayer/wiki"><img src="External/documentationIcon.png" alt="Documentation" height="85" width="353"/></a>
</p>

---

# Luna Multiplayer Mod (LMP) — Fix Fork

A maintained bug-fix fork of [LunaMultiplayer (LMP)](https://github.com/LunaMultiplayer/LunaMultiplayer) for **[Kerbal Space Program (KSP 1.12.5)](https://kerbalspaceprogram.com)**, based on upstream `0.30.0`.

This fork focuses on fixing long-standing multiplayer reliability issues across the KSP client, dedicated server, and Docker deployment, including orbital docking physics, server restart persistence, career contract synchronization, and cross-platform server stability.

---

## Key Fixes & Improvements in This Fork

### Mod & RSS/RO Compatibility
- **`PartModule` sync engine & IL transpiler reliability**:
  - Replaces `Assembly.GetTypes()` with `GetLoadableTypes()` in `PartModuleRunner` / `FieldModuleStore` so a missing optional dependency in any mod no longer silently aborts all PartModule patching.
  - Runs Harmony patching sequentially (avoiding Harmony 2 concurrent-patch races), fixes multi-level subclass inheritance (e.g. `ModuleEnginesRF`, `ModuleROSolar`, `FissionReactor`), auto-discovers mod-shipped `GameData/*/LmpPartSync/*.xml`, and fixes IL transpiler bugs for `string`, 64-bit `enum`, custom `struct`, and large methods.
- **Multi-instance PartModules, flight UI sync & built-in mod definitions**:
  - Extends `VesselPartSync*` messages with `ushort ModuleIndex` (0-based per-module-name index) so multiple instances of `ModuleB9PartSwitch`, `ModuleAnimateGeneric`, or converters on the same part sync independently.
  - Expands `VesselPartSyncUiField` to fix its `OnDisabled` event leak, subscribe across vessel switches/modifications, and sync `UI_Toggle`, `UI_FloatRange`, `UI_FloatEdit`, `UI_Cycle`, and `UI_ChooseOption` (including subclasses such as B9 `UI_SubtypeSelector` and `String` values) for persistent flight UI fields on all PartModules.
  - Dispatches `VesselPartSyncCall` via KSP `BaseEvent` first (supporting `[KSPEvent(name = "...")]` aliases like `ProceduralFairingDecoupler`'s `Jettison`) with parameterless reflection fallback, and ships 13 source-verified PartSync configs in `PartSync/Mods/` (`RealFuels`, `ROLib`, `ProceduralFairings`, `RealChute`, `FAR`, `RemoteTech`, `B9PartSwitch`, `StationPartsExpansionRedux`, `NearFutureElectrical`, `NearFutureSolar`, `NearFuturePropulsion`).
- **RSS / RO / FAR / Kopernicus / KSCSwitcher / RealFuels runtime fixes**:
  - Dynamically patches `ModularFlightIntegrator.FixedUpdate`/`Update` (FAR, Kopernicus, RealHeat, DeadlyReentry) with immortal remote-vessel protection and force/torque clearing.
  - Preserves per-part runtime tolerances (`gTolerance`, `maxPressure`, `crashTolerance`) across immortal toggles (`ProceduralParts`, `ROTanks`, `ROHeatshields`, `TweakScale`, `B9PartSwitch`).
  - Resolves vessel positions and remaps `ProtoVessel` `ORBIT.REF` by celestial body name (`BodyName` / `IDENT`) so Kopernicus / RSS planet packs with differing body load orders stay aligned.
  - Refreshes `SafetyBubbleSystem` on `FlightReady` with `PSystemSetup.NonStockLaunchSites` and live `SpaceCenter.Instance` coordinates (`KSCSwitcher` / Kerbal Konstructs) and prevents `KeyNotFoundException` on non-stock homeworlds.
  - Guards `UIPlanetariumDateTime.SetTime` and `StatusTexts` against `ArgumentOutOfRangeException` thrown by `RSSDateTimeFormatter` on extreme UTs, and null-checks `CommNetParams` for `RemoteTech`.
  - Reads live `Part.Resources` on loaded vessels (`RealFuels` / `CryoTanks` / `ROTanks`), fixes server `VesselResourceDataUpdater` pooled-array `ResourcesCount` bounds, and dynamically expands the vessel serialization buffer beyond 10 MB for large stations.
- **Lossless server persistence, `IgnoredScenarios`, ModControl & ModApi**:
  - Preserves unknown mod `ExtraNodes` on server `Vessel` and `Part` round-trips, and stores third-party mod Scenarios via lossless raw text passthrough so JSON/script `{`/`}` values are never corrupted.
  - Adds server-configurable `GeneralSettings.xml` → `IgnoredScenarios` (defaults to `LastKSC` so RSS `KSCSwitcher` players can choose independent launch sites without overwriting each other), synced to clients via `SettingsReplyMsgData`.
  - Fixes `ModSystem` / `ModFileHandler` (`000_Harmony` exclusion, relative path resolution, Windows `\` normalization, case-insensitive SHA comparison, null expansion guard, O(1) `HashSet` part/resource checks, missing-resource message, and `ModWindow` scrolling) and isolates `ModApi` server/client callbacks outside locks.

### Multiplayer Orbital Docking Physics
- **Fixed spurious angular momentum during cross-player orbital docking**:
  - Clears buffered `FlightIntegrator` force/torque lists (including `RigidBodyPart`) on disabled/immortal remote vessels so accumulated forces cannot discharge in a single tick on coupling or lock takeover.
  - Fixes `VesselExtension.SetImmortal` early-return when `rootPart` already matches the target state so absorbed immortal parts are properly restored to mortal state.
  - Zeroes `part.rb` / `servoRb` angular velocity and clears accumulated forces/torques each tick in `VesselPositioner` and when skipping immortal vessels in `FlightIntegrator.FixedUpdate`.
  - Adds a `ModuleDockingNode.SetupFSM` Harmony postfix to suppress one-sided docking magnet forces/torques from an immortal remote weak vessel onto the local dominant vessel during `st_acquire`.
  - Aligns weak-vessel rigidbody poses (`Physics.SyncTransforms()`) and linear/angular velocity fields to the dominant vessel during cross-player `Part.Couple`, and immediately removes the coupled weak vessel from `VesselPositionSystem` and `VesselFlightStateSystem`.

### Server Restart Persistence & Lifecycle
- **Graceful shutdown on Windows and Linux/Docker**: handles `SIGTERM`/`SIGINT`, drains pending vessel/scenario/backup queues before exiting, writes files atomically, and uses `exec`-form `CMD ["./Server"]` in `Dockerfile_Server`.
- **Reliable initial & idle persistence**: persists `StartTime.txt` and `Subspace.txt` immediately on creation, and ensures dirty state backups run even when `PlayerCount == 0`.
- **Concurrency & serialization**: per-vessel and per-scenario locking with lock-free snapshot serialization (`#509`), plus fixes for vessel/part `ConfigNode` updates, pooled `VesselProtoMsgData` reset, and `/restartserver` argument propagation.

### Server, Common, Updater & Docker
- **Cross-platform screenshots**: replaces `System.Drawing.Common` with pure-managed `StbImageSharp` + `StbImageWriteSharp` for Linux/Docker compatibility and zero `CA1416` warnings (`#678`, `#733`, `#746`).
- **Scalable networking**: replaces per-client `LongRunning` OS threads with a `ThreadPool` + `SemaphoreSlim` send loop (`#736`).
- **Better LAN interface selection**: prioritizes physical RFC 1918 LAN interfaces over VPN/virtual adapters (`#653`).
- **Modern HTTP client**: migrates `WebClient` to `HttpClient` in `LmpUpdater` and `.NET 10` `LmpCommon` while keeping the `net472` KSP Mono build free of `System.Net.Http` (`#732`).
- **Custom waypoints toggle**: adds configurable `SyncCustomWaypoints` setting (default `true`) across Server, Common, and Client (`#456`).
- **Security & correctness**: fixes `LockQuery` kerbal lock ownership, `TimeoutDictionary` isolation, NTP packet parsing, `ServerGeneralSettings.AutoNuke` typo, and path traversal validation.

### KSP 1.12.5 Client
- **MIA kerbal respawn fix**: prevents MIA kerbals from respawning immediately on reconnect by fixing `OnVesselTerminated`, initializing the respawn timer, adding a `ProtoCrewMember.SetTimeForRespawn` postfix, and unsubscribing `onKerbalLevelUp` on disable (`#703`).
- **Career contract synchronization**: syncs `HighLogic.CurrentGame.launchID` across contracts and vessels so "Build a new probe/station/base" contracts work reliably (`#651`).
- **Contract-spawned vessels**: uploads pre-built repair/construction vessels spawned by contracts and prevents duplicate spawns on remote clients (`#458`).
- **Warp mode enforcement**: blocks map "Warp Here" / automatic warp via `TimeWarp.WarpTo` when the server is configured with `WarpMode.None` (`#752`).
- **Startup & UI fixes**: prevents `Start`/`OnGUI`/`OnExit` NREs when KSP version/install checks fail (`#751`), allows downloading your own crafts in Craft Library (`#748`), and fixes IPv6 LAN comparison, `MinCraftLibraryRequestIntervalMs`, and `-lmp lmp://host:port` CLI parsing.

---

## Installation

Download the latest release archive from **[Releases](https://github.com/xiaochen4097/LunaMultiplayer-fix/releases/latest)**.

### Client (KSP 1.12.5)
1. Extract the client archive into your KSP installation directory so that both `LunaMultiplayer` (including `PartSync/Mods/`) and `000_Harmony` are placed inside `<KSP>/GameData/`.
2. **Do not** place `LMPServer` inside your KSP `GameData` folder, and remove `DarkMultiPlayer` if previously installed.
3. **Matching Server & Client required**: Starting with `v0.30.0-fix.2`, this fork extends the wire protocol for multi-instance `PartModule` sync (`ModuleIndex`), `String` UI field sync, and server-synced `IgnoredScenarios`; deploy the matching Server and Client archives from the same release together.

### Server (.NET 10 / Docker)
- **Standalone**: Extract `LMPServer` to any directory outside your KSP folder. Requires the [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (unless using a self-contained build).
- **Docker**: Build and run directly with the included `Dockerfile_Server` or `docker-compose.yml`:
  ```bash
  docker build --file Dockerfile_Server -t lmpsrv:latest .
  docker run -td -p 8800:8800/udp -p 8900:8900 --name lmpsrv lmpsrv:latest
  ```
  Or with Docker Compose:
  ```bash
  docker compose up -d --build
  ```

For full setup and configuration guides, see the upstream [LunaMultiplayer Wiki](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki) ([Install](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/How-to-install-LMP), [How to Play](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/How-to-play-with-LMP), [Server Configuration](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki)).

---

## Building & Testing from Source

### Server, MasterServer & Common (.NET 10 SDK)
```bash
dotnet build Server -c Release
dotnet test ServerTest -c Release
dotnet test LmpCommonTest -c Release
dotnet test LmpMasterServerTest -c Release
```

### Client (`LmpClient`, .NET Framework 4.7.2)
Building `LmpClient` requires the managed DLLs from a KSP 1.12.5 installation. Follow the [upstream build instructions](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/How-to-build-LMP) to place the required KSP assemblies and build `LunaMultiPlayer.sln`.

---

## Core LMP Features

- Multi-threaded, task-based architecture organized into clean systems and windows.
- [NTP](https://en.wikipedia.org/wiki/Network_Time_Protocol) time synchronization between clients and server.
- Reliable [UDP](https://en.wikipedia.org/wiki/User_Datagram_Protocol) networking built on [Lidgren](https://github.com/lidgren/lidgren-network-gen3) with cached network messages and cached [QuickLZ](http://www.quicklz.com) compression to minimize GC spikes.
- [Entity interpolation](http://www.gabrielgambetta.com/entity-interpolation.html) for smooth remote vessel movement under poor network conditions.
- [NAT punchthrough](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Master-server), [UPnP](https://en.wikipedia.org/wiki/Universal_Plug_and_Play), and [IPv6](https://en.wikipedia.org/wiki/IPv6) support with an in-game server browser.
- Supports Sandbox, Science, and Career modes (shared funds, science, strategies, contracts, etc.), multilanguage UI, and XML settings.

---

## Troubleshooting & Bug Reports

- For common LMP setup and gameplay questions, check the [Troubleshooting wiki page](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Troubleshooting).
- For issues specific to this fork, please open an issue in [LunaMultiplayer-fix Issues](https://github.com/xiaochen4097/LunaMultiplayer-fix/issues).

---

## Contributing

Please write code as if you were going to leave it, return after a year, and still need to understand what you wrote. Keep changes clean, well-documented, and covered by unit tests in `ServerTest`, `LmpCommonTest`, or `LmpMasterServerTest` where applicable.

---

## Credits & License

This project is a fork of **[LunaMultiplayer](https://github.com/LunaMultiplayer/LunaMultiplayer)** created by Dagger and the LunaMultiplayer contributors.

Licensed under the **[MIT + NO CLAUDE License (MITNC-1.0)](./LICENSE)**.
