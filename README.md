# Calcium 🍌

A calm, modern Windows 11/10 refinement, debloat, and maintenance utility built with **C# / WPF (.NET 10)** — inspired by Chris Titus WinUtil, with a clean *Chalk* design system and safety-first defaults.

## Features

### 1. Refine (Scan → Review → Apply)
- **50 curated tweaks, services & debloat items** across *Privacy*, *Performance*, *Services*, *Interface*, and *Apps & AI* — each with explicit `checkCommand`, `applyCommand`, and `revertCommand`.
- **Clean Score ring**, risk badges, admin indicators, **Select all / Clear** buttons, and live search/filtering.
- **Presets**: *Safe Essentials*, *Gaming Focus*, *Maximum Privacy*, and *Custom* (plus JSON profile Import/Export).
- Optional **System Restore Point**, **confirmation dialogs**, and **Export as standalone `.ps1` script**.

### 2. Apps & Startup
- **Install Catalog (`winget`)**: Batch install/uninstall 28 popular apps with **Select all** and one-click **Upgrade all apps**.
- **Startup Manager**: Native Registry scanner with *High / Medium / Low* boot impact tags and reversible `StartupApproved` toggles (Task Manager compatible).
- **Installed Apps Manager**: Scans installed desktop programs sorted by size (MB/GB) with search and 1-click uninstall.
- **Scheduled Tasks Manager**: Scans 14 well-known telemetry, CEIP, diagnostics, and feedback scheduled tasks with per-task toggles and **Disable all active**.

### 3. Updates, DNS & System Fixes
- **Windows Update Policy**: Switch between *Default*, *Security Only (Recommended)*, and *Disable Updates*.
- **DNS Switcher & UDP Speed Benchmark**: Measures real UDP port `53` resolution latency (not just ICMP ping) across Cloudflare, Quad9, Google, and AdGuard, with one-click **Apply fastest**.
- **System Fixes & Cleanup**: One-click `SFC`, `DISM`, Network/DNS Reset, Windows Update Cache Reset, Temp Cleanup, Winget Repair, Ultimate Performance Power Plan, and Restart File Explorer.

### 4. Update Drift Guard (One-of-a-Kind)
- Saves named snapshots to `%LocalAppData%\Calcium\snapshots.json` with an **Active Baseline**.
- Automatically detects when Windows Updates or apps silently revert your tweaks and lets you **Re-enforce baseline** in one click.

### 5. Setup XML (`autounattend.xml` Generator)
- Builds a valid Windows 11 `autounattend.xml` with live XML preview:
  - Hardware bypasses (TPM 2.0, Secure Boot, RAM, CPU)
  - Microsoft Account bypass (`BypassNRO`) & OOBE screen skipping
  - Local offline Administrator account creation & optional auto-logon
  - First-boot debloat & privacy tweaks

### 6. Persistent Rollback History
- Every live Apply session is saved to `%LocalAppData%\Calcium\history.json`, allowing 1-click **Rollback** from the *Activity & History* panel even after closing Calcium or restarting Windows.

## Build & Run

Requirements:
- Windows 10 / 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/)

```powershell
dotnet build Calcium.csproj
dotnet publish Calcium.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

## Safety Notes
- Calcium applies approved changes directly with confirmation dialogs, optional **System Restore Point**, and **Persistent Rollback History**.
- Calcium runs elevated as **Administrator** automatically (`requireAdministrator` manifest) so system tweaks, services, scheduled tasks, DNS, and Windows Update policies work cleanly.

## Verification (SHA-256)
You can verify the published `Calcium.exe` integrity using PowerShell:

```powershell
Get-FileHash -Path ".\Calcium.exe" -Algorithm SHA256
```

- **v1.0.0 (`publish/Calcium.exe`):** `203A755F3AD1170A04F84E39D0E1B2FD3B8D577EAB989FD12FB4B5736BBABCB5`

## License
Released under the [MIT License](LICENSE).
