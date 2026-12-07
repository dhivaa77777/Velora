# Velora

Velora keeps chosen folders on your Windows PC **locked**, and shows your photos as a private gallery: on the PC, and on your own phone over your own hotspot. It is a desktop app for **Windows 10 and 11**. Everything stays on the PC. Velora makes no outgoing internet connection, has no accounts and no cloud, and collects no data (see [docs/PRIVACY.md](docs/PRIVACY.md)).

## What it does
* **Lock a folder:** its files move into a hidden vault that only Velora's SYSTEM helper can open, and only with the folder's password. File Explorer, search, other programs and other Windows accounts see nothing.
* **Encrypt while locked** (optional, for folders up to 2 GB / 20,000 files): AES-256, with a key protected by your password. This also protects against an administrator or someone who takes out the disk.
* **Gallery ("Muse")** for an open folder: days, moments, people, slideshows, music played on the device (no files, no streaming), and optionally your own songs from a music folder on the PC.
* **Phone:** pair your phone once (QR code, then Yes on the PC). After that the phone can view open folders over HTTPS. This works only on networks you marked **Private** (your phone's hotspot), never on public Wi-Fi.

## What you need
* Windows 10 or 11 (64-bit), with an administrator account for the install
* Windows PowerShell 5.1 and .NET Framework 4.x (both are part of Windows)
* Microsoft Edge WebView2 Runtime (part of Windows 11; on Windows 10 it comes with Microsoft Edge)

There is nothing to build. Velora's C# code (`core/`) is compiled in memory on each start by the compiler built into Windows, so it is not blocked as an unsigned program.

## Install
**The full step-by-step manual is [USER-GUIDE.md](USER-GUIDE.md).** In short:
1. Download this repository (**Code → Download ZIP**, then unzip).
2. Double-click **`Install Velora.cmd`**. Windows asks once for administrator approval: choose **Yes**.
3. Velora opens. It is also in the Start menu as **Velora**.

There is no `.exe`, on purpose. Windows (Smart App Control, SmartScreen) blocks unsigned programs, so Velora is plain source that Windows compiles itself; every line can be read. The three `.cmd` files only run the matching script in this folder: `install.ps1`, `update.ps1`, `uninstall.ps1`. From PowerShell you can also run:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
```

What the installer does:
* puts the program in `C:\Program Files\SecureFolder` and its settings in `C:\ProgramData\SecureFolder`;
* creates two scheduled tasks: `\SecureFolder\Helper`, which runs as SYSTEM at start-up and owns the vaults, and `\SecureFolder\Agent`, which runs as you at sign-in;
* **chooses two free local ports** and writes them to `ports.txt` in the program folder: one for the app (127.0.0.1 only) and one for the phone. It uses 8765 / 8766 when they are free, otherwise the next free ones. The ports never change after that, so a paired phone keeps working;
* adds a firewall rule for the phone port that applies to Private networks and devices on the same network only. The phone door stays off until you switch **Phones** on in Velora.

If anything fails during a new install, everything the installer added is removed again.

To try the installer without changing anything, run `.\install.ps1 -DryRun C:\some\empty\folder`.

## Update and uninstall
* **Update:** download the new version and double-click `Update Velora.cmd` (or run `update.ps1`). It keeps a checked backup of the installed copy and keeps your ports and paired phones. If an update is cut off (a crash or power cut), the next start puts the backup back.
* **Uninstall:** double-click `Uninstall Velora.cmd` (or run `uninstall.ps1`). It first puts every locked folder's files back, and removes nothing if any folder cannot be restored.

## Security model, in short
* A lock stops your everyday account, every program running as you, other Windows accounts and unpaired phones.
* A lock **without encryption** does not stop a Windows administrator who takes ownership of the files, or someone who reads the disk from another system. Use **Encrypt the files while locked** for that. Each folder page in Velora shows "Encrypted" or "Not encrypted".
* Velora never stores a password, only a salted check of it. If you forget the password and recovery is off, an encrypted folder cannot be opened again.
* Blocked networks: Velora never opens the phone door on a network whose name contains a blocked word (one per line in `blocked-words.txt` in the program folder, which only an administrator can change) or ends in `.edu`.

The details are in [docs/PRIVACY.md](docs/PRIVACY.md).

## For developers
See [docs/DEV.md](docs/DEV.md): core tests (`tools\test-core.ps1`), browser tests on a dev server with made-up folders (`tools\dev-server.ps1`, port 8790), and update dry runs (`tools\test-update.ps1`). Tests only use throwaway folders under `%TEMP%` and never touch a real protected folder.

`lib/webview2/` holds Microsoft's signed WebView2 files from the WebView2 SDK, redistributed as the SDK allows. The Roboto Flex font in `app/fonts/` is under the SIL Open Font License (`app/fonts/OFL.txt`).

## License
Velora is free and open source under the [MIT License](LICENSE): anyone may use, copy, change and share it, as long as the copyright and license note stay with it. It comes with no warranty. Microsoft's WebView2 files and the Roboto Flex font keep their own licenses (see above).

## Contributors
1. **[dhivaa77777](https://github.com/dhivaa77777)**: owner
2. **[dhivaa-2004](https://github.com/dhivaa-2004)**
3. **Claude** (Anthropic's AI model, through Claude Code): co-author of the code; marked as co-author on each commit
