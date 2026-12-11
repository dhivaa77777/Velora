# How to use Velora

This guide covers everything in Velora, from installing it to removing it again. Read it from the top the first time, or jump to a section from the list below.

Velora locks chosen folders on your Windows PC and shows their photos as a private gallery, on the PC and on your own phone. Everything stays on your PC. Velora has no accounts and no cloud, and it never connects to the internet.

## Contents
1. [What you need](#1-what-you-need)
2. [Install](#2-install)
3. [Starting Velora](#3-starting-velora)
4. [The Velora window](#4-the-velora-window)
5. [Protect a folder](#5-protect-a-folder)
6. [Open and lock a folder](#6-open-and-lock-a-folder)
7. [Passwords and the recovery code](#7-passwords-and-the-recovery-code)
8. [The folder page](#8-the-folder-page)
9. [The gallery](#9-the-gallery)
10. [Music](#10-music)
11. [Your phone](#11-your-phone)
12. [Beam: send any file](#12-beam-send-any-file)
13. [Settings](#13-settings)
14. [Activity](#14-activity)
15. [Keyboard shortcuts](#15-keyboard-shortcuts)
16. [Update](#16-update)
17. [Uninstall](#17-uninstall)
18. [If something goes wrong](#18-if-something-goes-wrong)
19. [What Velora can and cannot protect against](#19-what-velora-can-and-cannot-protect-against)
20. [Where Velora keeps its files](#20-where-velora-keeps-its-files)

---

## 1. What you need
* A PC with **Windows 10 or 11** (64-bit).
* An account that can approve administrator changes. Windows asks once when you install, update or uninstall.
* Nothing else to download. Velora uses Windows PowerShell, .NET Framework and Microsoft Edge WebView2, which are already part of Windows. On Windows 10, WebView2 comes with Microsoft Edge.
* For the phone part: an Android phone or iPhone with a **hotspot**.

## 2. Install
1. On the GitHub page, choose **Code → Download ZIP**. Unzip it (right-click the ZIP → **Extract All**).
2. Open the unzipped folder and double-click **`Install Velora.cmd`**.
   * If Windows says the file came from the internet, choose **Run** (or **More info → Run anyway**).
   * When Windows asks "Do you want to allow this app to make changes?", choose **Yes**.
3. A window shows each step. When it says **"Velora is installed."**, Velora opens by itself.

After the install:
* **Velora** is in the Start menu, and it starts by itself every time you sign in.
* You can delete the downloaded folder, or keep it to uninstall later.
* Nothing was downloaded. The installer uses only the files in the folder.
* If the install fails, everything it added is removed again and your PC stays as it was.

**Why there is no `.exe`:** Windows blocks unsigned programs, so Velora is shipped as plain source code that Windows compiles itself each time it starts. Anyone can read every line.

## 3. Starting Velora
* **Start menu → Velora** opens the Velora window.
* The **Velora icon by the clock** (system tray) is there whenever you are signed in. Right-click it for:
  * **Open Velora**
  * each folder: **Open in the gallery**, **Open in File Explorer**, **Lock now**, **Folder page…**
  * **Lock all now**
  * **Settings**
* Velora runs in two parts, both started by Windows:
  * the **helper**, which runs at start-up as SYSTEM and is the only part that can open the locked vaults;
  * the **agent**, which runs as you after you sign in and shows the window and the tray icon.

## 4. The Velora window
On the left (at the bottom on a phone) are the sections:

| Section | What it shows |
|---|---|
| **Home** | Whether everything is locked, how many folders are protected, the phone status, and a **Needs you** list (for example wrong passwords since a folder was last opened). Buttons: **Protect a folder** and **Open the gallery**. |
| **Gallery** | The photos of your open folders (section 9). |
| **Vault** | Every protected folder, with its state (locked or open). Click a folder for its page (section 8). |
| **Beam** | Send any file between your PC and a paired phone (section 12). |
| **Activity** | Everything that happened to your folders (section 14). |
| **Devices** | Your paired phones (section 11). |
| **Settings** | Section 13. |

The line along the bottom of the window shows whether the helper is running, whether all folders are locked, and how many phones are connected.

## 5. Protect a folder
Choose **Protect a folder** (Home, or the tray menu). The window has four steps; the list on the left shows where you are, and you can click back to any step you have already done.

1. **Folder:** choose the folder to lock, using **Browse…** or by typing its path.
   * Its files stay exactly as they are and nothing leaves this PC.
   * Some folders are refused, and the window says why: Windows and program folders, a whole drive, a folder inside OneDrive, or a folder that is already protected.
2. **Password:** type the folder's password, then type it again.
   * The bar under the first field shows how strong it is: **Too weak**, **Weak**, **Fair**, **Good** or **Strong**.
   * **Both match** turns green when the two are the same.
   * The **eye button** in each field shows or hides what you typed.
   * A line warns you if **Caps Lock** is on.
3. **Gallery:** choose **Yes, show its pictures** (the photos appear in Velora's gallery while the folder is open) or **No, only protect it**.
4. **Recovery:** keep **Make a recovery code** ticked (recommended). The summary card shows what will happen. Press **Protect folder**.

The folder locks at once. If you made a recovery code, it is shown **once**. Write it down or keep it somewhere safe, away from the PC.

**Lock strength, encryption and hiding** are set on the folder page afterwards (section 8):
* **Basic** or **Hardened** lock: hardened also closes every item inside the vault to everyone.
* **Encryption:** AES-256 encryption of the files while locked, for folders up to about 2 GB / 20,000 files. Turn it on if a Windows administrator, or someone who takes the disk out, must not see the files either.
* **Hide when locked:** the folder itself disappears while it is locked.

## 6. Open and lock a folder
**To open a folder:**
* In Velora: **Vault** → the folder → **Open**, then type its password.
* Or double-click the locked folder in File Explorer. Velora asks for its password.
* Or right-click the tray icon → the folder → **Open in File Explorer** or **Open in the gallery**.

The password window has an eye button and a Caps Lock warning. A thin coloured bar moves while the password is checked. A big folder can take a few seconds to open.

While a folder is open, you use it like any normal folder: open, copy, paste, edit and save.

**To lock it again:**
* **Lock now** on the folder page or in the tray menu, or **Lock all now** for every folder.
* **Auto-lock:** the folder locks by itself after a set time without use (folder page → **Change protection & auto-lock**).
* **Panic key:** one key combination locks everything at once and closes every Velora window (Settings → Security & backup).
* Locking also closes any open Velora box and clears whatever was typed in it.

**Wrong passwords:** after 3 wrong passwords in a row, Windows locks the screen and that folder cannot be opened for 1 hour. This applies wherever the passwords were typed, on the PC or on a phone. Every try is listed in **Activity**.

## 7. Passwords and the recovery code
* **One password per folder.** It opens the folder, and nothing else is asked: no PIN and no separate copy or paste passwords.
* **Velora never stores your password.** It keeps only a salted check of it, strengthened with 600,000 rounds.
* **Recovery code:** 128 random bits, shown once. It can reset a forgotten password. To make a new one: folder page → **Recovery code → Make a code**. The old code then stops working.
* **Change the password:** folder page → **Change the password**.
* **Backup kit** (folder page → **Backup kit**): an encrypted file that restores the passwords and settings on another PC or after reinstalling Windows. Make a fresh one after changing a password.

> **Important:** if you forget the password of an **encrypted** folder and have no recovery code, nobody can open it again, not even Velora. Keep the recovery code safe.

## 8. The folder page
Open it from **Vault** → the folder, or from the tray menu → **Folder page…**. It shows:
* **Facts:** the folder's path and whether it is locked or open.
* **Protection:** lock strength, encryption, hide when locked and auto-lock, with **Change protection & auto-lock**.
* **Password & recovery:** **Change the password**; the recovery code (**Make a code**); the **Backup kit**.
* **What happened:** this folder's sealed activity log.
* **Stop protecting this folder:** puts every file back as a normal folder, exactly as it was.

On a phone, the folder page only shows information. Protection, the password and removal are always changed on the PC.

## 9. The gallery
**Gallery** shows the photos of every **open** folder that you chose to show. The original photos are never changed, moved or uploaded, and the viewer always shows the original file at full quality.

**Choosing what is shown:** Settings → **Gallery folders** (on the PC). For each protected folder you can show or hide it, and pick which of its subfolders (for example, one per person) appear. Each subfolder shows how many pictures it holds, and there are **Tick all** and **Untick all** buttons.

**The gallery's pages** (open them from the gallery's home; some can be switched on or off in Settings → Gallery):

| Page | What it does |
|---|---|
| **Muses** | One page per subfolder (for example, one per person), with all of its photos. |
| **Moments** | A fresh set of photos every day, with a reason for each. |
| **Swipe** | Swipe through photos like cards. |
| **Feed** | A tall scrolling feed. |
| **Pulse** | Photos cut to the beat of the music. |
| **Tunnel** | Fly through your photos. |
| **Bubbles** | Pop floating photo bubbles. |
| **Sky** | Each muse is a cluster of stars. |
| **Timeline** | Photos by the date they were taken. |
| **Wall** | A wall of photos to shuffle. |
| **Canvas** | An endless board of photo islands (PC only). |
| **Spectrum** | Drag along the rainbow and photos of that colour gather round. |
| **Shoot** (Photo Shoot) | Glass birds, paper planes, bottles and orbs fly across a night sky, each hiding one of your photos. On a PC aim with the mouse and click or press Space; on a phone tap. Esc pauses. It is the **Shoot** tab at the top of the Gallery (switch it in Settings → Gallery). |
| **Orbit** | A 3D sphere of photos (off by default; switch it on in Settings). |
| **Compare** | Two photos and one slider: pick the better one. |
| **Favourites** | The photos you hearted. |
| **Memory book** | A photo book that turns its pages, with random dates on its pages. On a muse page, that muse's own book. On a phone, one page at a time: swipe to turn. |

**The photo viewer:** click a photo to open it.
* Arrows (or swipe) go to the previous or next photo.
* **Heart** adds it to Favourites; **Save** saves a copy; **Info** shows the photo's details.
* **Looks** (keys 1–9) change how the photo is shown on screen; the file itself never changes.
* **Select several:** press and hold a photo (PC: Ctrl-click) to pick several at once.

## 10. Music
* Velora makes its own music on the device while you browse. Nothing is downloaded or streamed.
* Press **M**, or use the round music button, to turn it on or off and choose the kind of music. Settings → **Music** has more options, and can turn it off completely.
* **My songs** (optional, chosen on the PC only): open Settings → **My songs**, press **Add a songs folder** and choose the folder in the Velora window that opens (for example `D:\Music`). Take a folder off the same way. (The folders are stored in `%LOCALAPPDATA%\SecureFolder\music-folders.txt`; you can still edit that file by hand.)
  * The music Velora writes itself stays; your songs are an addition. A phone plays them over your hotspot but cannot change the folders.
  * **The song analyser:** Velora listens to each of your songs once (press **Listen to my songs**, or it starts by itself after you add a folder) and keeps a few numbers: the tempo, every beat, the loud and quiet parts, the key and how the song feels (tender, steady or driving). The **Beat reel** then cuts exactly on the real beats, can start at the loudest part, and picks its pace from the song. Turn this off with **Use what was heard**.
  * A song shorter than 8 seconds or bigger than 40 MB is not listened to.
  * Only audio files are played: mp3, m4a, aac, wav, ogg, opus and flac.
  * A folder that is protected, or inside a protected folder, is never read.
  * Your songs are played from where they are. They are never copied anywhere, and the phone plays them over your own hotspot.

## 11. Your phone
Your phone can see your open folders straight from the PC, encrypted, over your own phone's hotspot. Nothing is uploaded anywhere.

**Pair a phone (once):**
1. Turn on your **phone's hotspot** and connect the PC to it.
2. Windows must treat that network as **Private**. If it says Public, Velora → **Devices** offers **Make it Private** (and "always" for that hotspot).
3. Velora → **Devices** → switch on **Let paired phones connect**.
4. **Add a phone:** scan the QR code with the phone's camera and open the link.
5. Check that the **number on the phone matches** the one on the PC, then choose **Yes on the PC**. The phone is named after your hotspot; you can type another name instead.
6. Recommended: on the phone, follow the two one-time steps Velora shows. First **trust its certificate** (no more warnings), then **install it as an app**, so it opens from its own icon.

**Choose what the phone shows:** on the PC, **Devices** has a **Show [folder] on phones** switch for each folder. Phones see nothing until you switch a folder on.

**Typing passwords on the phone:** by default, a folder is opened on the PC. On the PC, **Devices → Type folder passwords on [phone]** lets that one phone type a folder's password itself.
* The password goes only to your PC over the encrypted hotspot connection, and is never saved on the phone.
* The same 3-wrong-tries rule applies.
* The box on the phone moves above the keyboard, so the password field stays in view.

**Good to know:**
* A phone can only **view and open**. Adding or removing phones, changing settings and protection are done on the PC.
* If the hotspot gives the PC a new address, the PC shows a **Reconnect** code. Scan it once with the phone.
* Velora never opens the phone connection on public networks (cafés, college Wi-Fi), even if Windows calls them Private. An administrator can also block networks by name: one word per line in `blocked-words.txt` in `C:\Program Files\SecureFolder`.
* **Battery rest:** on a laptop below 30 % battery that is not charging, Velora closes everything except the folders' protection (the phone connection closes; pairings are kept). Plugging in brings it back. Desktops are never affected.

## 12. Beam: send any file
**Beam** sends any file (a video, a song, a ZIP, a document) between your PC and a paired phone, in both directions, 10 GB and more, many files at once. It uses only your phone's hotspot: no internet, no cloud, nothing is stored anywhere except the folder you choose. It is a separate part of Velora: it never touches your protected folders or the gallery.

**Switch it on (PC, once):** open **Beam** in the side bar and press **Set up Beam**, or go to **Settings → Beam**. Choose an **Inbox** folder (where received files land; Velora refuses protected, Windows and network folders) and switch Beam on. It is **off** until you do, and while it is off phones are refused. You need a paired phone first (section 11).

**Phone → PC:** on the phone open **Beam**, press **Choose files to send to the laptop** and pick the files. The PC shows **one question** ("Allow these files?") for the whole batch (the names and sizes). Press **Yes, receive them** and the files arrive in your Inbox. Nothing is taken from the phone until you allow it.

**PC → phone:** on the PC open **Beam**, press **Choose files to send** (under "Send files to a phone") and pick the files in the window that opens. The phone shows **Accept**. Tap it and the phone's browser saves the files to **Downloads**. Nothing is sent until the phone accepts.

So the receiving device always says yes.

**While it runs:** you see "1,240 MB of 9,800 MB, 12.6 %" for every file and for the whole batch, the speed in MB/s, the time left and the Wi-Fi band (2.4 GHz is slow, 5 GHz is about four times faster). The phone's gallery and music **wait** while a transfer is running (a banner says so). Press **Pause transfer** on either device to free them at once, then **Continue** later.

**What keeps it safe:**
* Files are sent in parts of 8 MB. Each part and then the whole file are checked (SHA-256) before the file gets its real name. A damaged part is thrown away and sent again.
* A cut hotspot, a phone that falls asleep, a restart or a power cut: the transfer continues from the last good byte. **Cancel** deletes the leftovers.
* A file is **never overwritten**. If the same file is already there, the phone asks **Skip** or **Keep both** (the second becomes "name (2)").
* **Programs** (.exe, .bat, .ps1 and similar) are held aside in **Held by Velora** until you press **Release** (twice). Odd names (path tricks, Windows device names) are cleaned.
* **Gentle mode** (Settings → Beam) limits the speed to keep the devices cool: Off, Gentle (10 MB/s) or Very gentle (4 MB/s).
* Only your paired phones can use Beam. The activity log keeps counts only, never a file name; the list of names stays on the PC and can be cleared on the Beam page.
* **Devices → Link speed** measures the speed between the phone and the PC.

**Good to know:** files going to the phone are saved by the phone's own browser, so Velora cannot check them on the phone (it only counts that every byte was sent). Android may ask once whether to allow downloading several files.

## 13. Settings
Settings is split into topics. A change is applied when you choose **Save changes**; if you leave with unsaved changes, Velora asks first. Theme and accent colour apply at once.

| Topic | What is in it |
|---|---|
| **Look** | **Theme:** Dark, Light or System. **Accent colour:** Veil, Jade, Red, Blue, Amber or Pink. Add-on looks: **Glacier** (frosted glass) and **Neon**. |
| **Gallery** | Which gallery pages are shown (Moments, Swipe, Pulse, Orbit and the rest), plus **Keep the screen on** and **Music button steps aside** (phone). |
| **Gallery folders** | Which protected folders and subfolders appear in the gallery, with picture counts and Tick all / Untick all (PC only). |
| **Music** | Music on or off, its kind and volume. |
| **My songs** | Your songs folders (add, take off) and the song analyser: progress, the tempo, key and feel found for each song (PC only). |
| **This window** | How Velora's window behaves on this PC, including **Graphics**: which graphics chip draws the window. The recommended choice is shown first. The chip is chosen **once, when the window opens** (the graphics card when there is one) and kept: since 6.3.1 Velora never switches chips when the power changes. Windows' own graphics settings are never changed. |
| **Beam** | The Beam switch, the Inbox folder, Gentle mode and this PC's Wi-Fi band (PC only). |
| **Security & backup** | Panic key and auto-lock. |
| **Policy** | Velora's rules (security, privacy, graphics, battery, Beam), with **Download PDF** for the full policy document. |
| **About & updates** | The version, recent changes, and checking for an update in a downloaded folder. |

On a phone, Settings shows only what applies to the phone.

## 14. Activity
**Activity** lists everything that happened to your folders: opened, locked, wrong passwords (and where they were typed), protection changed, phones added or removed. You can **filter** and **search** it, and open any entry for its details. Activity asks for a folder's password before it shows that folder's entries. The log is sealed, so an entry cannot be quietly changed.

## 15. Keyboard shortcuts
Press **?** in Velora for this list.

| Key | What it does |
|---|---|
| **?** | This list of keys |
| **[** | Hide or show the side bar |
| **F11** | Full screen |
| **H** | Gallery home |
| **W** | The Wall |
| **C** | The Canvas (Windows) |
| **O** | Orbit (when switched on in Settings) |
| **T** | Timeline |
| **V** | Favourites |
| **S** | Surprise: a random muse |
| **R** | Shuffle: deal a new random order |
| **P** | Play the reel (on a muse page) |
| **B** | Memory book (that muse's own book on a muse page) |
| **← →** | Previous / next photo |
| **Space** | Play / pause (viewer, reel) |
| **1–9** | Looks in the viewer |
| **L** | Favourite the photo (heart) |
| **M** | Music on / off (everywhere) |
| **D** | Save the photo |
| **I** | Photo info |
| **F** | Viewer full screen |
| **Esc** | Close |

## 16. Update
1. Download the new version (**Code → Download ZIP**) and unzip it.
2. Double-click **`Update Velora.cmd`** and choose **Yes** when Windows asks.

During the update:
* every folder is locked first, and stays locked;
* a **checked backup** of the installed version is made (each file is compared);
* your ports, settings and **paired phones are kept**, so the phone does not need to be paired again;
* if the PC loses power or crashes mid-update, Velora puts the backup back by itself on the next start.

The phone app updates itself the next time it connects. The log of each update is in `C:\ProgramData\VeloraRollback`.

## 17. Uninstall
Double-click **`Uninstall Velora.cmd`** (from the download), or run `uninstall.ps1` in `C:\Program Files\SecureFolder` as administrator.
* Every protected folder's files are **put back first**, exactly as they were.
* If any folder cannot be put back, **nothing is removed**, so you can fix it and try again.
* Small hidden `.velora` folders may stay behind; they are harmless.

## 18. If something goes wrong
| What you see | What to do |
|---|---|
| "The helper is not running" | Restart the PC. The helper starts with Windows. |
| The Velora window does not open | Start menu → Velora. If nothing happens, sign out and in again. |
| The phone cannot find the PC | Is the PC on the phone's hotspot, with the network set to **Private**, and **Let paired phones connect** on? If the PC shows a **Reconnect** code, scan it. On a laptop, check that it is not in battery rest (below 30 % and unplugged). |
| The phone says the certificate is not trusted | Follow the one-time "trust its certificate" step Velora showed after pairing (or pair again). |
| "Locked out" after wrong passwords | Wait the hour shown, then try again. If the password is forgotten, use the recovery code (folder page). |
| The installer says "Nothing was changed" | It stopped before changing anything. Read the reason on screen. The log is in `C:\ProgramData\VeloraRollback`. |
| A port is already in use | Velora's ports are in `C:\Program Files\SecureFolder\ports.txt`. A new install chooses free ones by itself. |
| A folder is refused when protecting it | The window says why (a system folder, a whole drive, OneDrive, or already protected). Choose another folder. |

**Error logs:** `%LOCALAPPDATA%\SecureFolder\error.log` (your part) and `C:\ProgramData\SecureFolder\error.log` (the helper).

**Please do not:**
* delete or move the hidden vault folder inside a protected folder;
* keep a protected folder in OneDrive, Google Photos or another cloud backup (Velora refuses OneDrive folders);
* stop the Velora tasks in Task Scheduler.

## 19. What Velora can and cannot protect against
**A lock stops:** your everyday account, every program running as you, other Windows accounts, search and thumbnails, and phones that are not paired.

**A lock without encryption does not stop:** a Windows administrator who takes ownership of the files, or someone who reads the disk from another system. Turn on **Encryption** on the folder page for that. Each folder page says plainly whether the folder is encrypted.

**Privacy:** Velora is local only. It makes no outgoing connections and has no analytics, no accounts and no cloud. The only thing that ever leaves the PC is what your own paired phone asks for over your own hotspot, encrypted. Windows' and your phone browser's own settings (diagnostics, "help improve", history sync) are outside Velora; you may want to turn them off. Full details: [docs/PRIVACY.md](docs/PRIVACY.md).

## 20. Where Velora keeps its files
| Place | What is there |
|---|---|
| `C:\Program Files\SecureFolder` | The program (Velora keeps the older SecureFolder name for its folders and tasks, so an older install updates in place). |
| `C:\ProgramData\SecureFolder` | The helper's settings and its error log. |
| `C:\ProgramData\VeloraRollback` | Update logs and the backups of earlier versions (the newest 5 are kept). |
| `%LOCALAPPDATA%\SecureFolder` | Your own settings, error log and `music-folders.txt`. The `phone` folder inside holds the phone certificate and the list of paired phones. Do not delete it, or every phone must be paired again. |
| Inside each protected folder | A hidden vault folder that holds the locked files. Never move or delete it. |
| Task Scheduler → `\SecureFolder` | **Helper** (SYSTEM, at start-up) and **Agent** (you, at sign-in). |
