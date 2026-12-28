# Velora - developing

Nothing here installs or changes the installed SecureFolder, and nothing ever touches a real protected folder.

| Task | Command |
|---|---|
| Core tests (C#: crypto, vault no-data-loss, server, brand, activity) | `powershell -File tools\test-core.ps1` (`-Filter Server` for some) |
| Try the app with sample folders | `powershell -File tools\dev-server.ps1` -> open the link in `tools\.dev-entry.txt` (port 8790) |
| Browser tests in real Edge (dev server running) | `node --experimental-websocket tests\ui\run.mjs` |
| Rebuild every logo file | `python tools\brand.py` |
| Every update case as dry runs (made-up folders, power cuts included) | `powershell -File tools\test-update.ps1` (`-Only "power cut"` for some) |
| The REAL helper on its own test pipe and settings under %TEMP% (the installed helper is never touched): password, master-password and folder-lock behaviour | `powershell -File tools\test-helper.ps1` |
| Only some browser tests (a regular expression on the test name; the setup steps always run). Run on a FRESH dev server | `$env:VELORA_ONLY='7.0.0 Terra'; node --experimental-websocket tests\ui\run.mjs` |
| The pure maths of the page (QR reader, Terra, People info, dates, types), the web guard | `node tests\ui\tools.mjs` |
| The policy PDF and its "exact numbers" (the table is read from the code and written into the policy document that stays on the owner's PC; a test fails if they differ) | `powershell -File tools\make-policy-pdf.ps1` |
| Connections made by the dev server and the test browsers (nothing should leave) | `powershell -File tools\check-outbound.ps1` |
| Speed baseline: record and compare (dev server running; `-Stress` adds 10,200 photos) | `powershell -File tools\baseline.ps1` -> `docs\PERFORMANCE-BASELINE.md` |

* Before an update: the full core run (`tools\test-core.ps1`, all classes; read only the FAIL and summary lines), the helper tests, `tools\test-update.ps1 -Only normal`, and the targeted browser groups for what changed. (The owner's notes - the policy text, the checklists, the plans - are not published: only the code is.)
* Tests run only on throwaway folders under `%TEMP%\velora-tests`; the runner refuses any other place.
* `core\` is compiled in memory by the built-in C# 5 compiler (Smart App Control blocks unsigned exe/dll files).
* `lib\webview2\` holds Microsoft-signed WebView2 files (from the WebView2 SDK shipped with Visual Studio).
* `legacy\muse-app\` (the old Muse page, kept for the gallery rebuild) was moved to the Recycle Bin on 5 Dec 2026 (5.0.3 review clean-up): nothing used it.
* Anything deleted while building goes to the Recycle Bin, after asking (policy T3).
