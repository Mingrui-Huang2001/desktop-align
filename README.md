# Desktop Align (`desktop-align`)

**Zero-dependency Windows desktop icon layout manager built in pure C# (.NET Framework 4.x) — learns your manual layout, preserves left/right anchors and a centered top work row across monitor & DPI switches, and supports one-click undo.**

[English](README.md) | [简体中文](README.zh-CN.md)

---

## Why Desktop Align?

Switching between a laptop display (e.g., 200% / 175% DPI) and an external monitor (100% / 150% DPI) routinely scrambles Windows desktop icons. `desktop-align` solves this cleanly without background daemons, registry hacks, or third-party dependencies:

- **Learn from your real desktop**: Arrange icons manually once and click **Save Current Layout**. The tool records relative left/right grid anchors (including bottom-anchored entries) and your centered top work row.
- **DPI & resolution-aware reflow**: Reads the primary monitor's real work area, DPI, and Explorer icon grid spacing to place every icon cleanly without overlaps or spilling onto secondary displays.
- **Safe & reversible**: Every alignment writes an undo snapshot (`data/undo.json`) and history log (`data/history/`). Click **Undo Last Align** to restore previous positions; re-running on an already tidy desktop never overwrites your last valid undo.
- **Strict safety guards**: Refuses to mutate your desktop if the primary display cannot fit all icons, if the top work row overflows a single centered line, or if desktop items changed mid-operation.
- **Zero background footprint**: Single self-contained `align.exe` (~60 KB), no background service, no startup task, no network access.

---

## Quick Start (Build from Source)

No Visual Studio or NuGet required — compiles directly with the built-in Windows .NET Framework `csc.exe`:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This produces `align.exe` in the repository root.

### Optional: Regenerate Multi-Size Icon

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\make-icon.ps1
```

### Usage

1. Launch `align.exe` (or pin a desktop shortcut with **no arguments**).
2. Manually arrange your desktop icons into your preferred left/right groups and centered top work row.
3. Click **Save Current Layout** (`保存当前排列`) — writes your personal `rules.json` locally.
4. Whenever you switch monitors or DPI and Windows scrambles your icons, open `align.exe` and click **Align Primary Display** (`整理当前主屏`).
5. Need to revert? Click **Undo Last Align** (`撤销上次整理`).

---

## Project Structure

```text
desktop-align/
├── src/
│   ├── App.cs                  # WinForms UI panel & command orchestration
│   ├── DesktopShell.cs         # Shell COM / Explorer ListView interop & DPI metrics
│   ├── LayoutPlanner.cs        # Deterministic grid solver (left/right/top-work/temp)
│   ├── LayoutLearner.cs        # Manual layout learner & anchor extractor
│   ├── PlannerTests.cs         # 27 pure layout unit tests
│   ├── LayoutLearningTests.cs  # 18 layout-learning unit tests
│   └── align.manifest          # Per-Monitor V2 DPI awareness manifest
├── tools/
│   └── make-icon.ps1           # Generates 32bpp multi-size align.ico (16–256px)
├── build.ps1                   # One-command Windows .NET Framework compiler script
├── align.ico                   # Application icon
├── CITATION.cff
├── llms.txt
└── LICENSE
```

> Runtime files (`rules.json`, `data/`) are stored alongside `align.exe` and ignored by Git so your personal desktop filenames never leak into version control.

---

## License

[MIT](LICENSE)
