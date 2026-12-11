# Velora

**Lock folders on your Windows PC, and see their photos as a private gallery on the PC and on your own phone.**

Velora is a free, open-source app for **Windows 10 and 11**. Everything stays on your PC: there are no accounts and no cloud, nothing is collected, and the app never connects to the internet.

---

## Start here
| I want to… | Go to |
|---|---|
| Install Velora | [Install in 3 steps](#install-in-3-steps) |
| Learn how to use every part of it | **[HOW-TO-USE.md](HOW-TO-USE.md)**, the full guide |
| Know what it protects against | [Security in short](#security-in-short) and [docs/PRIVACY.md](docs/PRIVACY.md) |
| Update or remove it | [Update and uninstall](#update-and-uninstall) |
| Know what I may do with the code | [License](#license) |

## What Velora does
* **Locks a folder.** Its files move into a hidden vault that only Velora's helper (running as SYSTEM) can open, and only with the folder's password. File Explorer, search, other programs and other Windows accounts see nothing.
* **Encrypts while locked (optional).** AES-256 encryption, with the key protected by your password. This keeps the files safe even from a Windows administrator, or from someone who takes out the disk.
* **Shows a private gallery.** Open folders become a photo gallery with many ways to browse: Moments, Swipe, Timeline, Wall, Canvas, Memory book and more. Music is made on the device, or you can play your own songs.
* **Works on your phone.** Pair the phone once with a QR code. It can then view your open folders over your own phone's hotspot, encrypted. This works only on Private networks, never on public Wi-Fi.
* **Sends any file with Beam.** Move any file (videos, songs, ZIPs, 10 GB and more, many at once) between the PC and a paired phone, both ways, over the phone's hotspot. No internet and no cloud. The receiving device always says yes, every file is checked byte by byte, and a cut connection continues where it stopped. It is off until you switch it on in Settings.
* **Plays your own songs and listens to them.** Choose your songs folders in Settings → My songs (on the PC only); Velora only reads them. The song analyser finds each song's tempo, beats, key and feel so the Beat reel cuts exactly on the real beat.
* **Photo Shoot.** A glass-and-light shooting game on the PC and the phone: each bird, plane, bottle or orb hides one of your photos.
* **Looks the way you like.** Dark, Light or System theme, six accent colours, and the Glacier and Neon looks.

## What you need
* Windows 10 or 11 (64-bit), and an account that can approve administrator changes
* Nothing else to download. Windows PowerShell 5.1, .NET Framework 4.x and the Microsoft Edge WebView2 Runtime are already part of Windows (on Windows 10, WebView2 comes with Edge)
* For the phone: any phone with a hotspot and a modern browser

## Install in 3 steps
1. Choose **Code → Download ZIP** on this page and unzip it (right-click → **Extract All**).
2. Double-click **`Install Velora.cmd`**. When Windows asks for administrator approval, choose **Yes**.
3. Velora opens. From now on it is in the Start menu as **Velora** and starts when you sign in.

Then read **[HOW-TO-USE.md](HOW-TO-USE.md)** to protect your first folder.

<details>
<summary>What the installer does, exactly</summary>

* puts the program in `C:\Program Files\SecureFolder` and its settings in `C:\ProgramData\SecureFolder` (Velora keeps the older SecureFolder name for its folders and tasks, so an older install updates in place);
* creates two scheduled tasks: `\SecureFolder\Helper` (SYSTEM, at start-up; it owns the vaults) and `\SecureFolder\Agent` (you, at sign-in; the window and tray icon);
* chooses **two free local ports** and saves them in `ports.txt`: one for the app (127.0.0.1 only) and one for the phone. It uses 8765 / 8766 when they are free. The ports never change afterwards, so paired phones keep working;
* adds a firewall rule for the phone port, limited to **Private networks and the same network**. The phone connection stays off until you switch it on in Velora;
* if anything fails, removes everything it added.

To try the installer without changing anything: `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\install.ps1 -DryRun C:\some\empty\folder`
</details>

**Why there is no `.exe`:** Windows (Smart App Control and SmartScreen) blocks unsigned programs. So Velora is plain source code that Windows compiles in memory each time it starts, and anyone can read every line. The three `.cmd` files just run the matching script in the `scripts` folder.

## Update and uninstall
* **Update:** download the new version, unzip it and double-click **`Update Velora.cmd`**. Your folders stay locked, a checked backup of the old version is made, and your ports and paired phones are kept. If the PC loses power during the update, the backup is put back by itself.
* **Uninstall:** double-click **`Uninstall Velora.cmd`**. Every protected folder's files are put back **first**, and if any folder cannot be put back, nothing is removed.

## Security in short
* A lock stops your everyday account, every program running as you, other Windows accounts and unpaired phones.
* A lock **without encryption** does not stop a Windows administrator who takes ownership of the files, or someone who reads the disk from another system. Turn on **Encryption** for that. Each folder's page says plainly whether it is encrypted.
* Velora never stores a password, only a salted check of it. 3 wrong passwords in a row lock the folder for an hour.
* If you forget the password of an encrypted folder and have no recovery code, nobody can open it, not even Velora.
* The phone connection never opens on public networks, or on networks whose name contains a blocked word.
* Beam files go only to or from your paired phones, are never written over an existing file, and programs that arrive are held aside until you release them. The Beam folder is never a protected folder.
* Your songs folders are chosen on the PC only; a protected, Windows or network folder is refused, and Velora never copies, changes or deletes a song. The analyser keeps only a few numbers per song, on this PC.
* The graphics chip is chosen once when the window opens; a change of power never switches it.

Full details: [docs/PRIVACY.md](docs/PRIVACY.md).

## What is where
| Item | What it is |
|---|---|
| `Install Velora.cmd`, `Update Velora.cmd`, `Uninstall Velora.cmd` | Double-click these. |
| `HOW-TO-USE.md` | The full guide to using Velora. |
| `scripts\` | The PowerShell scripts the `.cmd` files run (`install.ps1`, `update.ps1`, `uninstall.ps1`, `rollback.ps1`, `gpu-check.ps1`) and the launcher (`Velora.ps1`, `SecureFolder.ps1`). |
| `core\` | The C# engine: vault, helper, local server and the Windows windows. |
| `app\` | The web interface, for the PC window and the phone. |
| `assets\` | Logo and icons. |
| `lib\` | Microsoft WebView2 (the window's browser engine). |
| `tests\`, `tools\` | Tests and developer scripts. |
| `docs\` | Privacy and developer notes. |
| `LICENSE`, `USING-THE-CODE.md` | The MIT License, and what it means in plain words. |

## For developers
See [docs/DEV.md](docs/DEV.md):
* core tests: `tools\test-core.ps1`
* browser tests on a dev server with made-up folders: `tools\dev-server.ps1`, port 8790
* update dry runs: `tools\test-update.ps1`

Tests only use throwaway folders under `%TEMP%` and never touch a real protected folder.

## License
Velora is free and open source under the **[MIT License](LICENSE)**. You may use, copy, change and share it, including commercially, as long as the copyright and license note stay with it. It comes with no warranty. Plain-language details and the third-party parts (Microsoft WebView2, the Roboto Flex font) are in **[USING-THE-CODE.md](USING-THE-CODE.md)**.

## Contributors
* **[dhivaa77777](https://github.com/dhivaa77777)**: owner
