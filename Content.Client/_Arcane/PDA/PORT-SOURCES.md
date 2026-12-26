# PDA Overhaul, Medical Diagnostics & Messenger Ports

## 1. CRT PDA Overhaul (`AdventureTimeSS14/space_station_ADT#3752`)

- Upstream PR: `AdventureTimeSS14/space_station_ADT#3752` at pinned commit
  `2cec7856279ebd2c980d61718859fec700480f12` (MIT license), plus its companion
  `Content.Client/ADT/Medical/CrewMonitoring/CrtScanlineBackground.cs`.
- Adaptations:
  - Added `PdaAccentOverlay`, `PdaAccentAxis`, and `ApplySprite = false` support on
    `PdaSkinPrototype` / `PdaSkinSystem` so ADT, Trauma, Goobstation, and Arcane PDA
    themes live in `Resources/Prototypes/_Arcane/Entities/Objects/Devices/pda_skins.yml`.
  - Restyled `PdaWindow`, `PdaMenu`, navigation tabs, program grid, settings buttons,
    and built-in cartridge fragments (`CrewManifest`, `LogProbe`, `WantedList`,
    `Notekeeper`, `NanoTask`, `PdaMessengerUiFragment`), with cached
    `PdaInteriorThemeBoxes`, coalesced `ProgramView` child observation for dynamic
    inserts (compatible with `ArcaneSS14/arcane-new#227` `PanelInsetDark` / `negative`
    surfaces), and `UiMotionUIController` window-level stagger control aligned with
    `ArcaneSS14/arcane-new#102`.
  - Preserved Trauma `ShowJobListingsButton`, `SecurityStatus` variants, DeltaV
    `CurrentDate` / `LogProbe` hooks, and Arcane `CustomSpeciesName` /
    click-to-copy manifest support.
- Exclusions:
  - ADT virology, allergy, and addiction systems (`ADTDiseaseSystem`,
    `AllergicComponent`, `AddictionPrototype`), `MetabolizingReagents` server state,
    duplicate `VirologistPDA` / `ADT*PDA`, ADT texture paths, and
    `WantedListUiFragment` character portraits.

## 2. Single-Screen MedTek & Health Analyzer (`ArcaneSS14/arcane-new#218`)

- Upstream PR: `ArcaneSS14/arcane-new#218` at pinned commit
  `7a45010984bc449ef28d18922935178e5f1f6cd7` (author `cryals`, MIT/AGPL repository port).
- Adaptations:
  - Ported the responsive two-column `HealthAnalyzerControl` layout, body-doll part
    selection, blood-volume summary, pooled `DiagnosticLine` damage breakdown,
    and diffed internal organ list for the shared MedTek scanner control.
    The separate `HealthAnalyzerWindow` layout and print action remain owned by #218.
  - Reused `HealthAnalyzerControl` directly inside `PdaMenu`'s built-in `MedTek` view
    with CRT theme adaptation (`UsePdaInteriorTheme` / `IPdaThemeable`), removing the
    separate duplicate scan control.
- Exclusions:
  - Omitted report printing (`HealthAnalyzerPrintReportMessage`, `HealthAnalyzerSystem.Report.Arcane.cs`,
    print button, paper cooldown state, and report localization) and omitted `CryoPodWindow`
    / `SurgeryChart*` edits.

## 3. Arcane PDA Messenger (`space-wizards/space-station-14#46244`)

- Upstream PR: `space-wizards/space-station-14#46244` at pinned commit
  `0ae1caa21c60f24f52ecc233c065588378b11cfa` (author `BGASM`), including sprites
  `messenger.png` and `variant-messenger.png` under CC-BY-SA-3.0 in
  `Resources/Textures/_Arcane/PdaMessenger/`.
- Adaptations:
  - Re-owned all C# under `Content.Arcane.Shared/PdaMessenger`,
    `Content.Arcane.Server/PdaMessenger`, and `Content.Arcane.Client/PdaMessenger`.
  - Replaced upstream's stacked 3-screen `OutputPanel` UI with a CRT-themed split-pane
    messenger UI (left filterable conversations + online crew sidebar with unread pills
    and online/offline dots; right active chat thread with left/right message bubbles).
  - Replaced 2-second per-cartridge polling and full history broadcasts with event-driven
    synchronization (`MapInitEvent`, `BoundUIOpenedEvent`/`BoundUIClosedEvent`, card
    insert/eject, server power/connection transitions) backed by a 15-second keepalive,
    server `DirectoryVersion` caching, `KnownLatestIds` incremental history sync,
    active-window BUI guards, and active-thread-only message snapshots.
  - Retained stock `NanoChatCartridge` preinstallations so existing station maps keep
    working. The engineering crate supplies the opt-in Messenger server and two cartridges;
    the new client can use the PDA as soon as the server is deployed.

## 4. Arcane Kanban Redesign (`NanoTask`)

- Redesigned `NanoTask` (`NanoTaskUiFragment`, `NanoTaskItemControl`, `NanoTaskItemPopup`,
  `NanoTaskUi`, `NanoTaskUiState`, `NanoTaskCartridgeSystem`) into an Arcane 3-column
  CRT Kanban board (`To Do`, `In Progress`, `Done`) with priority filtering, inline stage
  transfers, stage editing, a 50-task cap, and active-program UI update guards.
