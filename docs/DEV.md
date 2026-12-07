# Velora - developing

Nothing here installs or changes the installed SecureFolder, and nothing ever touches a real protected folder.

| Task | Command |
|---|---|
| Core tests (C#: crypto, vault no-data-loss, server, brand, activity) | `powershell -File tools\test-core.ps1` (`-Filter Server` for some) |
| Try the app with sample folders | `powershell -File tools\dev-server.ps1` -> open the link in `tools\.dev-entry.txt` (port 8790) |
| Browser tests in real Edge (dev server running) | `node --experimental-websocket tests\ui\run.mjs` |
| Rebuild every logo file | `python tools\brand.py` |
| Every update case as dry runs (made-up folders, power cuts included) | `powershell -File tools\test-update.ps1` (`-Only "power cut"` for some) |
| Speed baseline: record and compare (dev server running; `-Stress` adds 10,200 photos) | `powershell -File tools\baseline.ps1` -> `docs\PERFORMANCE-BASELINE.md` |

* Tests run only on throwaway folders under `%TEMP%\velora-tests`; the runner refuses any other place.
* `core\` is compiled in memory by the built-in C# 5 compiler (Smart App Control blocks unsigned exe/dll files).
* `lib\webview2\` holds Microsoft-signed WebView2 files (from the WebView2 SDK shipped with Visual Studio).
* `legacy\muse-app\` (the old Muse page, kept for the gallery rebuild) was moved to the Recycle Bin on 5 Dec 2026 (5.0.3 review clean-up): nothing used it.
