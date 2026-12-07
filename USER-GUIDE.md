# Velora user guide

Velora locks folders on your Windows PC and shows their photos as a private gallery, on the PC and on your own phone. Everything stays on your PC.

**Contents:** 1. Install · 2. Starting Velora · 3. Protect a folder · 4. Open and lock · 5. Passwords, PIN and recovery · 6. The gallery and music · 7. Your phone · 8. Settings · 9. Update and uninstall · 10. If something goes wrong

---

## 1. Install
You need Windows 10 or 11 and an account that can approve administrator changes.

1. On the GitHub page choose **Code → Download ZIP**, then unzip it (right-click → *Extract All*).
2. Open the unzipped folder and double-click **`Install Velora.cmd`**.
   * If Windows warns that the file came from the internet, choose **Run** (or *More info → Run anyway*).
   * Windows asks "Do you want to allow this app to make changes?": choose **Yes**.
3. A window shows each step. When it says **"Velora is installed."**, Velora starts by itself.

Velora is now in the **Start menu** and starts by itself whenever you sign in. You can delete the downloaded folder afterwards, or keep it for uninstalling.

> Nothing is downloaded during the install. It uses only what is in the folder and what Windows already has.

## 2. Starting Velora
* **Start menu → Velora** opens the Velora window.
* The **Velora icon by the clock** (system tray) is always there while you are signed in. Its menu has:
  * **Open Velora**
  * each folder, with **Open in the gallery**, **Open in File Explorer**, **Lock now** and **Folder page…**
  * **Lock all now** and **Settings**

The **Home** page shows your folders, whether all are locked, the phone status and anything that needs you.

## 3. Protect a folder
Velora → **Protect a folder**. You go through four short steps:
1. **Choose a folder:** any folder on this PC. Its files stay exactly as they are; nothing is moved off the PC.
2. **Choose how strongly:**
   * **Basic** or **hardened** lock.
   * **Encrypt the files while locked** (AES-256, for folders up to 2 GB / 20,000 files). Choose this if a Windows administrator or someone with the disk must not see the photos either.
   * **Hide when locked**, if the folder should not even show up.
3. **Set its password:** the folder's **Open password**. The first time, you also choose an **approval PIN** (see section 5).
4. **Save the recovery code.** It is shown **once**: write it down or store it somewhere safe.

The folder locks at once.

## 4. Open and lock
**To open a folder:**
* in Velora, choose the folder → **Open**, then type its password;
* or, from the tray icon, choose **Open in File Explorer** or **Open in the gallery**.

**To lock it again:**
* **Lock now** on the folder, or **Lock all now** for every folder;
* or **auto-lock**, which locks it by itself (set on the folder page);
* or the **panic key**, a key combination that locks everything at once (*Settings → Security & backup → Panic key & auto-lock*).

**Wrong passwords:** three wrong passwords in a row lock the folder for an hour. Every attempt is listed in **Activity**.

## 5. Passwords, PIN and recovery
* **Open password:** opens one folder.
* **Approval PIN:** 6–12 digits, different from the Open password. It approves the riskier actions: copying files out of a protected folder, pasting files in, and saving changes.
* **Recovery code:** resets a forgotten Open password. On the folder page, **Recovery code → Make a code** makes a new one.
* **Backup kit** (Home → *Save or restore*): saves Velora's settings so they can be restored later.

Velora never stores your passwords, only a salted check of them.

> If you forget the password of an **encrypted** folder and have no recovery code, nobody can open it again, not even Velora. Keep the recovery code safe.

## 6. The gallery and music
* **Open the gallery** (Home) shows an open folder's photos: days, moments, slideshows and the other gallery pages. The photos are never changed.
* **Music:** Velora writes its own music on the device; nothing is downloaded or streamed.
  * Press **M** or open the music panel to choose the kind of music.
  * Turn it off in *Settings → Music*.
* **My songs** (optional): to play your own songs, list your music folders in
  `%LOCALAPPDATA%\SecureFolder\music-folders.txt`, one folder per line, for example `D:\Music`.
  * Only audio files are played (mp3, m4a, aac, wav, ogg, opus, flac).
  * A folder that is protected, or inside a protected folder, is never read.

## 7. Your phone
The phone sees open folders straight from the PC, encrypted, over your own network. Nothing is uploaded anywhere.

1. Turn on your **phone's hotspot** and connect the PC to it.
2. Windows must call that network **Private**. If it says Public, Velora → **Devices** offers **Make it Private** (and "always" for that hotspot).
3. Velora → **Devices** → switch on **Let paired phones connect**.
4. **Add a phone:** scan the code with the phone's camera and open the link.
5. Check that the **number on the phone matches** the one on the PC, then choose **Yes on the PC**.
6. Optional: on the phone, **Make Velora an app** on its Home. Trust the certificate once, then Install.

**Good to know:**
* A phone can only **open** folders. Adding or removing phones, settings and locking everything are done on the PC.
* By default, passwords are typed on the PC. *Devices → Type folder passwords on this phone* allows typing them on that phone.
* Velora never opens the phone door on public networks (cafés, college Wi-Fi), even if Windows marks them Private. You can also block networks by name: one word per line in `blocked-words.txt` in `C:\Program Files\SecureFolder` (administrator only).
* If the hotspot gives the PC a new address, the PC shows a **Reconnect** code. Scan it once.

## 8. Settings
*Settings* has these topics:
* **Look:** Dark, Light or System, plus the Glacier and Neon add-ons
* **Gallery**
* **Music**
* **This window**
* **Security & backup:** panic key, auto-lock, backup kit
* **About & updates**

## 9. Update and uninstall
* **Update:** download the new version (ZIP), unzip it and double-click **`Update Velora.cmd`**.
  * Your folders stay locked. Your ports and paired phones are kept.
  * A checked backup of the old version is kept. If the PC loses power during the update, Velora puts the backup back on the next start.
* **Uninstall:** double-click **`Uninstall Velora.cmd`** (from the download, or in `C:\Program Files\SecureFolder` run `uninstall.ps1`).
  * Every protected folder's files are put back **first**.
  * If any folder cannot be put back, nothing is removed, so you can try again.

## 10. If something goes wrong
| What you see | What to do |
|---|---|
| "The helper is not running" | Restart the PC. The helper starts with Windows. |
| The Velora window does not open | Start menu → Velora. If nothing happens, sign out and in again. |
| The phone cannot find the PC | Is the PC on the phone's hotspot, with the network set to Private, and **Let paired phones connect** on? If the PC shows a Reconnect code, scan it. |
| The installer says "Nothing was changed" | It stopped before changing anything. Read the reason on screen. The log is in `C:\ProgramData\VeloraRollback`. |
| A port is in use | The ports Velora uses are in `C:\Program Files\SecureFolder\ports.txt`. Installing on a new PC picks free ones. |

**Error logs:** `%LOCALAPPDATA%\SecureFolder\error.log` (your part) and `C:\ProgramData\SecureFolder\error.log` (the helper).

**Please do not:**
* delete or move the hidden vault folder inside a protected folder;
* keep a protected folder in OneDrive or Google Photos backup (Velora refuses OneDrive folders).

More on privacy and what a lock can and cannot stop: [docs/PRIVACY.md](docs/PRIVACY.md).
