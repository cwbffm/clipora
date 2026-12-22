## Visão geral do código

Clipora é um gerenciador de área de transferência para Windows 10/11, com captura de tela, anotação e OCR. Os dados ficam em `%APPDATA%\Clipora`.

**Stack:** C# 5 / .NET Framework 4.8 compilado por `build.ps1` (`csc.exe`), testado com `Clipora-Development.exe --selftest` (build com `-Development`).

**Estrutura:** `src/` (App, Store, PopupForm, QuickMenu, SettingsForm, Snip…).

Veja também `AGENTS.md` (build e convenções). A arquitetura detalhada está em [docs/CODEBASE_MAP.md](docs/CODEBASE_MAP.md).
