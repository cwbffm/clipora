# AGENTS.md

## Project snapshot
- Clipora is a Windows 10/11 clipboard manager + screenshot/annotation/OCR tool. Stack: C# WinForms on .NET Framework 4.8, no NuGet/packages/`.csproj`/`.sln`.
- Source lives in `src/` (~50 C# files). Root contains build/install assets and embedded resources: `app.ico`, `emoji_atlas.png`, `emoji_pt.tsv`, `symbol_catalog.tsv`, `CHANGELOG.txt`, `Clipora.iss`.
- `Clipora.exe` and `Output/Clipora-*-Setup.exe` are local build artifacts (gitignored, not versioned); avoid touching them unless the task explicitly involves release/build outputs.

## Build / verify
- Build: `powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Development` (from repo root; release builds use `-UpdatePublicKey .\scripts\update-public.xml`). Uses `csc.exe` from `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319` or Framework v4.0.30319; compiles `src\*.cs` into `Clipora-Development.exe` (`Clipora.exe` for release builds).
- Internal tests: `.\Clipora-Development.exe --selftest`. This is the main verification path; it covers transforms, clipboard/type/secret detection, Store/history/DPAPI/quarantine/migration, templates, themes/i18n, quick menu smoke, and OCR when Windows OCR is available.
- Installer: `Clipora.iss` is Inno Setup 6. `gerar-instalador.cmd` builds then runs ISCC if installed; its final log message may lag the actual version, so trust `Clipora.iss`/assembly version.
- No lint/format/typecheck pipeline is configured in-repo.

## Architecture cues
- Entry/lifecycle: `src/Program.cs` (`Main`, `--preview`, `--selftest`, `--apply-update`, single-instance mutex) -> `src/App.cs` (tray, global hotkeys, clipboard listener, timers, save/sync/update/startup, capture/quick menu orchestration).
- Data/persistence: `src/Store.cs` owns settings INI, DPAPI-protected history, per-image history files in `imagens/*.img`, template binary format, sync XML, backup `.clipora`, migration/quarantine. `ClclDat.cs` imports legacy CLCL DAT.
- UI is mostly owner-drawn WinForms: popup window `PopupForm*.cs`, quick menu `QuickMenu*.cs`, settings `SettingsForm.cs`, dialogs/controls/theme/visual helpers in `Dialogs.cs`, `Controls*.cs`, `Theme.cs`, `Visual.cs`.
- Capture/OCR: `Snip.cs`/`SnipShared.cs`/`Ocr.cs`. Clipboard classification/transforms: `ClipTypes.cs`, `Transforms.cs`. Emojis/symbols: `Emoji*.cs`, `Symbols.cs` plus TSV/atlas resources. Updates: `Updater.cs` + `AutomaticUpdate.cs`.

## Working conventions / gotchas
- Windows-specific by design: Win32 PInvoke (`Native.cs`), Registry startup/Print Screen behavior, DPAPI, clipboard format listener, Windows OCR. Don't assume cross-platform behavior.
- Keep changes compatible with .NET Framework 4.8/C# 5-era compiler used by `build.ps1`; avoid adding modern SDK-only dependencies/build assumptions.
- When changing persisted formats or settings keys, check migration/compat paths in `Store.cs` and relevant selftests in `Program.cs`.
- History save is sensitive: images are stored separately, encrypted files use DPAPI/magic headers, failed reads can quarantine old history; preserve these safety behaviors.
- `.gitattributes` enforces CRLF for source/text config; preserve existing line endings/encoding expectations. User-facing content is primarily pt-BR, with i18n in `I18n.cs`.

## Codebase map
- For module-by-module architecture, data flows, gotchas and "where to change X", see [docs/CODEBASE_MAP.md](docs/CODEBASE_MAP.md).
