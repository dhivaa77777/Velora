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

## New in 7.6
* **Atelier on your phone.** The Velora app (and a paired phone's browser) can now paint a photo from the laptop, using the phone's own graphics chip. Save the video to the phone, or into a protected folder on the laptop. Update Velora on the laptop.
* **Painted faces, steady photos, a hotspot that stays (7.6.2).** Atelier paints a face with the same brush and colour as the rest of the picture, and leaves no white patches in the background. A person’s photos no longer jump while you scroll. The laptop hotspot no longer drops the phone after two minutes, and has a switch in Settings → Network.
* **Files keep their names (7.6.1).** The Android app saved everything received from the laptop as `get.bin`; app 1.5 uses the real name. Tap **Update** in the app once.
* **Connects without "Try again" (7.6.1).** The app keeps looking for the laptop by itself and starts over when the Wi-Fi changes; the laptop moves to the phone's hotspot in seconds. A video says "Saved" only when the phone kept it, a small file sent to the phone is no longer lost, discarding videos asks first, and the phone keeps its own layout sideways.

## New in 7.5
* **Atelier (PC).** Pick a photo and watch it being drawn, pencil first, then paint: Natural, Oil, Watercolour, Pastel, Impressionist or Pencil only, with its own music, and save it as a video if you want. It needs a separate graphics card. It has its own place in Settings.
* **It adapts to every picture.** An Adapting agent reads each photo (faces, scenery, detail, light, haze, colour) and a Colour agent mixes the colours as paint does. There is nothing to choose.
* **Agents (PC).** Small helpers with one job each, each with its own switch: backup to a USB drive, phone connection, video queue, Beam mover, weekly health check, duplicate spotter, birthdays.
* **Also:** Beam sorts received files into folders by kind, Activity updates by itself, and a **laptop hotspot** for routers that keep the phone and the PC apart.

## New in 7.2
* **A Velora app for Android.** The laptop hands it to your phone (Devices > Add a phone, then "Get the Velora app"). One app for home Wi-Fi and the phone's hotspot, no certificate to install, and it finds the laptop by itself. See [HOW-TO-USE.md](HOW-TO-USE.md). iPhone users keep using Safari.

## New in 7.1
* **Settings in six groups**, dates written dd-mm-yyyy in People info, **Terra shows photos only** (names are a switch) and **Sketch search** can look in one person's photos.

## New in 7.0
* **Home Wi-Fi way.** Your paired phones can also reach the laptop through your **home router**, not only through a phone hotspot. It is **off until you switch it on**; it then opens one encrypted door (TLS 1.3 only) on a network you marked as your home, and nowhere else. A **conductor** picks the right way by itself (Automatic), and **Settings → Network** has a slider to move between the hotspot and the home Wi-Fi by hand.
* **A master password for Velora itself.** Every folder keeps its **own** password; Velora also offers an optional **master password**, offered once at the first start (**Not now** is fine). It confirms changes to Velora itself - unblocking a Wi-Fi network, protecting another folder, the panic key - and it can **never open a folder**. The master password **or the password of any one folder** works, so forgetting one never locks you out.
* **Wi-Fi rejector.** Block networks (a college, an office) by name or by a word in the name; Velora then opens no door and sends nothing on them.
* **Terra.** A real 3D globe of your photos: every person is her own patch of the globe. Every person's page has a Terra button; the everyone-globe is a switch in Settings → Gallery. Five looks: Theme colour, Ocean, Earth, Night, Sunset.
* **People info.** A small spreadsheet in Settings about the people of a folder (birthday, debut date, born place, group ...): ten column types, paste from Excel, shown on each person's page, kept inside the folder.
* **On the phone:** a **Not connected** screen that says why and retries, a **code scanner** to reconnect, and the places the phone knows.
* **A policy you can check:** [app/docs/velora-policy.pdf](app/docs/velora-policy.pdf) (also in Settings → Policy) lists every promise Velora keeps, now with **the exact numbers** (rounds, limits, ports, timeouts) read from the code that uses them, and the tests keep the two in step.

## What Velora does
* **Locks a folder.** Its files move into a hidden vault that only Velora's helper (running as SYSTEM) can open, and only with the folder's password. File Explorer, search, other programs and other Windows accounts see nothing.
* **Encrypts while locked (optional).** AES-256 encryption, with the key protected by your password. This keeps the files safe even from a Windows administrator, or from someone who takes out the disk.
* **Shows a private gallery.** Open folders become a photo gallery with many ways to browse: Moments, Swipe, Timeline, Wall, Canvas, Memory book and more. Music is made on the device, or you can play your own songs.
* **Works on your phone.** Pair the phone once with a QR code. It can then view your open folders over your own phone's hotspot, or - if you switch it on - over your home Wi-Fi, encrypted. This works only on Private networks (and, at home, only on a network you marked as home), never on public Wi-Fi. **Android and iPhone** are both supported (the iPhone steps are new in 6.7 and not yet tested on a real iPhone: see [`IPHONE.md`](IPHONE.md)).
* **Sends any file with Beam.** Move any file (videos, songs, ZIPs, 10 GB and more, many at once) between the PC and a paired phone, both ways, over the phone's hotspot. No internet and no cloud. The receiving device always says yes, every file is checked byte by byte, and a cut connection continues where it stopped. It is off until you switch it on in Settings. Finished transfers go straight to a History, and files can be dragged onto the Beam page on the PC. Only one transfer moves at a time (all phones, both directions): the others wait in line in the order you said Yes, and start by themselves. A Wi-Fi rejector in Settings lets you block any network (a college, an office) so Velora never uses it.
* **Plays your own songs and listens to them.** Choose your songs folders in Settings → My songs (on the PC only); Velora only reads them. The song analyser finds each song's tempo, beats, key and feel so the Beat reel cuts exactly on the real beat.
* **Photo Shoot.** A glass-and-light shooting game on the PC and the phone: each bird, plane, bottle or orb hides one of your photos.
* **Terra and People info.** A 3D globe of your photos, and a small table of details about each person (see *New in 7.0*).
* **Looks the way you like.** Dark, Light or System theme, six accent colours, and the Glacier and Neon looks.

## What you need
* Windows 10 or 11 (64-bit), and an account that can approve administrator changes
* Nothing else to download. Windows PowerShell 5.1, .NET Framework 4.x and the Microsoft Edge WebView2 Runtime are already part of Windows (on Windows 10, WebView2 comes with Edge)
* For the phone: an Android phone (Chrome) or an iPhone (Safari, iOS 16 or newer) with a hotspot, or on your home Wi-Fi once you switch the home way on. iPhone steps and security notes: [`IPHONE.md`](IPHONE.md)
* Velora runs on **Windows only**. The phone can be Android or iPhone; a Mac or Linux computer cannot run Velora yet

## Install in 3 steps
1. Choose **Code → Download ZIP** on this page and unzip it (right-click → **Extract All**).
2. Double-click **`Install Velora.cmd`**. When Windows asks for administrator approval, choose **Yes**.
3. Velora starts and **offers once to set a master password** (choose one, or **Not now**), then lets you protect your first folder. Open its window any time with **Velora** in the Start menu; it starts when you sign in.

Then read **[HOW-TO-USE.md](HOW-TO-USE.md)** to protect your first folder.

<details>
<summary>What the installer does, exactly</summary>

* puts the program in `C:\Program Files\SecureFolder` and its settings in `C:\ProgramData\SecureFolder` (Velora keeps the older SecureFolder name for its folders and tasks, so an older install updates in place);
* creates two scheduled tasks: `\SecureFolder\Helper` (SYSTEM, at start-up; it owns the vaults) and `\SecureFolder\Agent` (you, at sign-in; the window and tray icon);
* chooses **three free local ports** and saves them in `ports.txt`: one for the app (127.0.0.1 only), one for the phone hotspot door and one for the home Wi-Fi door. It uses 8765 / 8766 / 8767 when they are free. The ports never change afterwards, so paired phones keep working;
* adds a firewall rule for the phone port, limited to **Private networks and the same network**. The phone connection stays off until you switch it on in Velora. The **home Wi-Fi** door has no rule at install: if you ever switch it on, Velora's helper makes one rule (this program, this port, your home range, Private networks only) while the door is open and removes it when it closes;
* if anything fails, removes everything it added.

To try the installer without changing anything: `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\install.ps1 -DryRun C:\some\empty\folder`
</details>

**Why there is no `.exe`:** Windows (Smart App Control and SmartScreen) blocks unsigned programs. So Velora is plain source code that Windows compiles in memory each time it starts, and anyone can read every line. The three `.cmd` files just run the matching script in the `scripts` folder.

## Update and uninstall
* **Update:** download the new version, unzip it and double-click **`Update Velora.cmd`**. Your folders stay locked, a checked backup of the old version is made, and your ports, settings, master password and paired phones are kept. The first start after an update from before 7.0 offers the master password once. If the PC loses power during the update, the backup is put back by itself.
* **Uninstall:** double-click **`Uninstall Velora.cmd`**. Every protected folder's files are put back **first**, and if any folder cannot be put back, nothing is removed.

## Security in short
* A lock stops your everyday account, every program running as you, other Windows accounts and unpaired phones.
* A lock **without encryption** does not stop a Windows administrator who takes ownership of the files, or someone who reads the disk from another system. Turn on **Encryption** for that. Each folder's page says plainly whether it is encrypted.
* Velora never stores a password, only a salted check of it (PBKDF2-SHA256, 600,000 rounds). 3 wrong passwords in a row lock the folder for an hour.
* Each folder has its own password. The optional **master password** is separate: it confirms changes to Velora itself and never opens a folder; either it or any one folder's password is accepted for those changes, and wrong tries there are counted apart and never lock a folder.
* If you forget the password of an encrypted folder and have no recovery code, nobody can open it, not even Velora.
* The phone connection never opens on public networks, or on networks whose name contains a blocked word. The home Wi-Fi door is off until you switch it on, answers nothing to anyone who is not a paired phone, and opens only on a network you marked as home.
* Beam files go only to or from your paired phones, are never written over an existing file, and programs that arrive are held aside until you release them. The Beam folder is never a protected folder.
* Your songs folders are chosen on the PC only; a protected, Windows or network folder is refused, and Velora never copies, changes or deletes a song. The analyser keeps only a few numbers per song, on this PC.
* The graphics chip is chosen once when the window opens; a change of power never switches it.

Full details: [docs/PRIVACY.md](docs/PRIVACY.md).

## What is where
| Item | What it is |
|---|---|
| `Install Velora.cmd`, `Update Velora.cmd`, `Uninstall Velora.cmd` | Double-click these. |
| `HOW-TO-USE.md` | The full guide to using Velora. |
| `IPHONE.md` | Using Velora with an iPhone: steps, what the certificate can and cannot do, how to remove it, and a test checklist. |
| `scripts\` | The PowerShell scripts the `.cmd` files run (`install.ps1`, `update.ps1`, `uninstall.ps1`, `rollback.ps1`, `go-back.ps1`, `restore-data.ps1`, `gpu-check.ps1`) and the launcher (`Velora.ps1`, `SecureFolder.ps1`). |
| `core\` | The C# engine: vault, helper, local server and the Windows windows. |
| `app\` | The web interface, for the PC window and the phone. |
| `assets\` | Logo and icons. |
| `lib\` | Microsoft WebView2 (the window's browser engine). |
| `tests\`, `tools\` | Tests and developer scripts. |
| `docs\` | Privacy and developer notes (the policy is the PDF in `app\docs`). |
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
