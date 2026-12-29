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
* For the phone part: an Android phone or an iPhone with a **hotspot**. An iPhone needs iOS 16 or newer and Safari; its steps are different, see **[IPHONE.md](IPHONE.md)**.

## 2. Install
1. On the GitHub page, choose **Code → Download ZIP**. Unzip it (right-click the ZIP → **Extract All**).
2. Open the unzipped folder and double-click **`Install Velora.cmd`**.
   * If Windows says the file came from the internet, choose **Run** (or **More info → Run anyway**).
   * When Windows asks "Do you want to allow this app to make changes?", choose **Yes**.
3. A window shows each step ("Step 1 of 5", and so on). When it says **"Velora is installed."**, press **Enter** to close it. Velora starts by the clock and asks whether to set a master password (**Not now** is fine), then lets you protect your first folder. To open the Velora window, choose **Velora** in the Start menu.
   * Unpack the ZIP first. Double-clicked inside the ZIP, the file only tells you to do that.
   * If Velora is already on the PC, the same file updates it and keeps your folders and phones.

After the install:
* **Velora** is in the Start menu, and it starts by itself every time you sign in.
* You can delete the downloaded folder, or keep it to uninstall later.
* Nothing was downloaded. The installer uses only the files in the folder.
* If the install fails, everything it added is removed again and your PC stays as it was.
* The installer asks Windows where its Program Files folder is, whatever the drive or language, and picks ports nothing else is using or has claimed in Windows Firewall.
* The first time Velora opens it **offers once to set a master password** for Velora itself (see section 7). **Not now** is a complete answer; you can set it later in Settings → Security & backup.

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
* **One password per folder.** It opens the folder, and nothing else is asked: no PIN and no separate copy or paste passwords. Each folder has **its own** password; they may be the same or different.
* **The Velora master password (7.0, optional).** A separate password for **Velora itself**: it confirms unblocking a Wi-Fi network, protecting another folder, the panic key and auto-lock, and setting, changing or removing it. It is offered once at the first start (**Not now** is fine) and managed in Settings → Security & backup. A change to Velora is accepted with the master password **or the password of any one protected folder**, so forgetting one never locks you out (a forgotten master password is replaced by typing any folder's password). It can **never open a folder**, and a folder password is never the master password. Three wrong tries at these questions refuse Velora's own settings for an hour (no folder is locked by that).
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
| **Terra** (7.0.0) | A real 3D globe of your photos. Every person from your folders is her own patch of the globe, like a country. Photos facing you are flat and sharp; toward the edge they bend and fold away, and turning the globe unfolds new ones. Drag (or swipe) to turn, scroll or pinch to zoom, click a photo to open it, click a name for her page, **Turn to…** spins to one person. **Grand** (up to 120 photos, bigger) or **Compact** (up to 200, packed close): the globe holds that many random photos, never all of them, and uses what exists when there are fewer; **New set** deals other photos. It follows the same filters as every gallery page, and Contact Sheet photos never take part. The Terra page is **off by default** (Settings → Gallery). **Every person also has a Terra button on her own page, always there, with no switch**, showing only her photos (PC and phone). **Globe look** (round swatches on the Terra page, and in Settings → Gallery → Terra globe): what shows between the photos - **Theme colour** (follows your accent colour, the default), **Ocean** (deep blue water), **Earth** (blue seas with green and sandy land), **Night** (almost black) or **Sunset** (warm amber and rose). It only colours the ball; no photo is touched. With no usable graphics chip it uses a simpler tilted-tile version (the ball behind the photos is painted flat). |
| **Compare** | Two photos and one slider: pick the better one. |
| **Favourites** | The photos you hearted. |
| **Memory book** | A photo book that turns its pages, with random dates on its pages. On a muse page, that muse's own book. On a phone, one page at a time: swipe to turn. |

**The photo viewer:** click a photo to open it.
* Arrows (or swipe) go to the previous or next photo.
* **Heart** adds it to Favourites; **Save** saves a copy; **Info** shows the photo's details.
* **Looks** (keys 1–9) change how the photo is shown on screen; the file itself never changes.
* **Select several:** press and hold a photo (PC: Ctrl-click) to pick several at once.
* **Marks panel (6.6):** the stars, colours and tags sit in a side panel; the **Marks** button hides or shows it.
* **Sketch search (6.6):** paint colours to find a photo; a strictness setting decides how many of the painted colours a photo must match. **Beat reel (6.6):** choose its looks and pace, or leave them on Auto. **Compare (6.6):** both photos are shown at an equal size.

### Atelier: watch a photo being drawn (on the PC, and on a paired phone)

**Atelier** is in the side bar, below Gallery. It appears only on a PC with a graphics card of its own that has about 4 GB of memory (for example an RTX 2050). A built-in Intel or AMD chip is not enough on the PC. A paired phone paints with its own chip (below), whatever the PC has.

1. Open **Atelier** and, if asked, open your folder.
2. Choose a person, then one of their photos. The same photos show here as in the gallery.
3. A blank sheet the shape of the photo appears. It is drawn in pencil (rough lines, outline, shading), then painted stroke by stroke, the face last and finest. The photo itself is never laid on the sheet. Colours come from that photo, and before you see the drawing Velora checks its painting against the photo and touches up what came out wrong.
4. Choose the paint above the sheet:

| Paint | What you get |
|---|---|
| **Natural** | Fine brushwork, very close to the photo. |
| **Oil** | Thick paint and visible brush strokes on canvas. |
| **Watercolour** | Thin washes with white paper around the edges. |
| **Pastel** | Chalky strokes with the grain of the paper. |
| **Impressionist** | Short dabs of bright colour. |
| **Pencil only** | A graphite drawing, no colour. |

5. Below the sheet you can **Pause**, **Start again**, **Finish now**, or choose how long it takes: **Quick** (half a minute), **Normal**, **Slow** (three minutes).

**The picture reader.** Before drawing, Atelier looks at what is in the photo and says so under the sheet: one face, several, a crowd, or a scene with nobody in it. Faces get a fine brush wherever they are, and so does any fine detail (a glass, hands, leaves). It uses the face finder that is part of Windows, on this PC only: it finds where a face is, never whose it is, and keeps nothing. A face it misses (turned fully sideways, or very tiny) is still painted as part of the picture.

**It adapts by itself.** There is no colour system or palette to choose. Before drawing, the **Adapting agent** reads the picture: people or scenery, how much fine detail, day or night, warm or cool light, haze, vivid colour or none. It sets the brushes to suit (finer for a forest or a street, broad and calm for a sky), clears a little haze, leaves a black and white picture without colour, and says what it did in one line under the drawing. The **Colour agent** then mixes the colours the way paint mixes and keeps skin natural; the dots show the colours it chose.

**Settings → Atelier** (its own place, apart from the Gallery): the paint it starts with, drawing time, music, and the switches of its three agents.

**Music.** Atelier has its own music, made on this PC as you go: it is not from your songs or the gallery. Each paint has its own kind, and each photo its own tune.

| Paint | Music |
|---|---|
| Natural | Piano reverie |
| Oil | Chamber waltz |
| Watercolour | Water and glass |
| Pastel | Lo-fi afternoon |
| Impressionist | Harp and flute |
| Pencil only | Quiet guitar |

**♪ Music on / off** is for while you watch; a saved video always has the music.
6. **Save video** first asks where. **In a protected folder** it goes to **Atelier videos** there and locks with everything else; with more than one protected folder you say which (it has to be open). **In another folder** you paste a path or press **Browse**; a video there is not protected. The name says who and which paint. The video is an MP4 with sound, always at the Normal pace (about 75 seconds): there is no speed to choose for it. If you watched at another speed or pressed Finish now, it draws once more to make the video.

**On your phone (7.6).** Open the Velora app and tap **Atelier**, between Gallery and Beam. It shows the folders you chose for phones; the folder has to be open. Pick a person and a photo, and the phone paints it with its own chip: the laptop only sends the photo and finds the faces. On a weaker phone it paints a little smaller by itself.

* **Save video** asks: **On this phone** (Downloads; not protected) or **In a protected folder on the laptop**. A phone cannot name any other place on the PC. Sending a video to the phone follows the same rule as saving a photo there, and Activity notes it.
* The screen stays on while it paints. If you leave the app, painting waits, and Velora locks as usual.
* The queue works too; on a phone it waits only below 20 % battery.

**Several videos, one after another (the queue).** On a person's page press **Make several videos**, click the photos, choose the paint, then **Make the videos**. They are drawn one after another and **none is saved by itself**. When all are finished they are listed: watch them, tick the ones you want (or **Select all**) and press **Save** once. **Discard the rest** throws the others away. Videos you have not saved are lost when the folder their photos are in locks (also by itself, after no touching) or Velora closes.

* Nothing heavy runs until then: opening Velora only remembers the list, and entering Atelier only gets the engine ready.
* It works while you are in Atelier with the window on screen and the laptop plugged in. It waits on battery or when minimised. Leave Atelier and the rest of the list waits for you.
* If the folder locks (for example by auto-lock while you are away), the list is cleared.

**Which graphics chip?** A line under the buttons names the chip that is drawing. A laptop uses its graphics card while plugged in and the built-in chip on battery. Preparing the strokes is done by the processor.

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
Your phone can see your open folders straight from the PC, encrypted, over your own phone's hotspot - or, if you switch it on, over your **home Wi-Fi** (see *Home Wi-Fi way* below). Nothing is uploaded anywhere.

**Pair a phone (once):**
1. Turn on your **phone's hotspot** and connect the PC to it.
2. Windows must treat that network as **Private**. If it says Public, Velora → **Devices** offers **Make it Private** (and "always" for that hotspot).
3. Velora → **Devices** → switch on **Let paired phones connect**.
4. **Add a phone:** scan the QR code with the phone's camera and open the link.
5. Check that the **number on the phone matches** the one on the PC, then choose **Yes on the PC**. The phone is named after your hotspot; you can type another name instead.
6. Recommended: on the phone, follow the two one-time steps Velora shows. First **trust its certificate** (no more warnings), then **install it as an app**, so it opens from its own icon.
   * **On an iPhone** the card shows different steps (a profile, then *Settings → General → About → Certificate Trust Settings*), and Velora is used **in Safari** (a Home Screen icon cannot share the pairing). Everything about it, including what the certificate can and cannot do and how to remove it, is in **[IPHONE.md](IPHONE.md)**. iPhone support is new and has not yet been tested on a real iPhone.

**Choose what the phone shows:** on the PC, **Devices** has a **Show [folder] on phones** switch for each folder. Phones see nothing until you switch a folder on.

**Typing passwords on the phone:** by default, a folder is opened on the PC. On the PC, **Devices → Type folder passwords on [phone]** lets that one phone type a folder's password itself.
* The password goes only to your PC over the encrypted hotspot connection, and is never saved on the phone.
* The same 3-wrong-tries rule applies.
* The box on the phone moves above the keyboard, so the password field stays in view.

**Good to know:**
* A phone can only **view and open**. Adding or removing phones, changing settings and protection are done on the PC.
* If the hotspot gives the PC a new address, the PC shows a **Reconnect** code. Scan it once with the phone (the Velora Android app does not need this: see below).

### Laptop hotspot: when the router keeps the phone and PC apart (7.2.0)
Some home routers stop Wi-Fi devices from seeing each other. The phone then says it cannot reach the PC although both are on the same Wi-Fi. A PC with Wi-Fi can make a small Wi-Fi of its own for the phone, and stays on your home Wi-Fi at the same time.
1. On the PC: **Devices → Laptop hotspot → Turn on**.
2. On the phone: scan the first code with the camera to join that Wi-Fi (or type the name and password shown).
3. **Add a phone**, and scan that code as usual. A phone already paired only needs step 2.

* It shares **no internet**. The phone keeps using mobile data for everything else; if it asks, stay connected. Getting the app the first time with the phone's camera: switch mobile data off for that minute.
* It is offered only on a PC whose Wi-Fi can do it. A desktop PC without Wi-Fi does not show it (Velora looks again every time, so a USB Wi-Fi added later counts).
* It is off until you turn it on, stops when Velora stops, is never made while the PC is on a blocked or work network, and does not run while Windows' own **Mobile hotspot** is on.

### The Velora app for Android (7.2.0)
One app, on home Wi-Fi and on your phone's hotspot, with **no certificate in the phone's settings** (so banking apps are not bothered).
**On the laptop, Devices** shows: **Connect a phone** (is home Wi-Fi ready, is the hotspot ready, **Add a phone**), **Your phones** (each marked *Velora app* or *Browser*), **Folders on phones**, and **Checks and speed** (click to open: connection check, link speed, trusted hotspots).
1. On the laptop: **Devices → Add a phone**.
2. Scan the code with the phone's camera, open the link, tap **Get the Velora app**, and install the downloaded file (Android asks you to allow installing from the browser).
3. Open the app, tap **Scan the laptop's code**, point it at the same code (or a fresh one), then press **Yes** on the laptop if the numbers match.

After that the app finds the laptop by itself. If it cannot: is the laptop on and Velora running; at home, is the laptop on the same Wi-Fi with **Home Wi-Fi way** on; away, is your phone's hotspot on with the laptop connected to it? The app is Android only (10 or newer); an iPhone uses Safari as before. The app talks only to the laptop whose code you scanned, and to nothing on the internet. **Updates:** when the laptop has a newer app, a small bar in the app says so. Tap **Update**, and Android asks before installing (the first time it also asks you to allow Velora to install updates). Your pairing is kept. To ask yourself at any time: **Settings → This phone → App updates → Check for updates**.
**Stepping into another app** does not lock the folder at once: it stays open for the folder's auto-lock time (5 minutes if auto-lock is off) and then locks. **Lock** still locks it immediately. **Closing Velora** (swiping it away from the recent apps) locks it within about 10 seconds; if Velora had been in the background for a while, or your phone closes apps without telling them, it locks after the auto-lock time instead. The Back button only puts Velora aside, it does not close it.
**Floating window:** switch it on in the app (**Settings → This phone → Floating window**, off by default). Then pressing Home while a photo or the slideshow is open keeps it in a small window over your other apps. On **Android 17** the app first asks to reach your **local network** - say Allow, or it cannot find the laptop.
The app works on phones and tablets of any screen size (Android 10 or newer). Building it yourself: `tools\build-android.ps1` (raise `versionCode` in `android\AndroidManifest.xml` for every new version, and keep the signing key in `%USERPROFILE%\.velora-signing`).
* **Android and iPhone together, or two networks:** any mix of phones can be paired at once. If the PC is on two private networks at the same time (for example a Wi-Fi card on one phone's hotspot and a Wi-Fi dongle on another's), Devices shows **Phone is on [network]** next to *Add a phone*: choose the network the phone is on, then scan. Pair the phones one after the other. Windows must mark each network Private.
* **Phone keys (6.8.9):** *A copied cookie must not be enough to get into your phone's pages.* Every phone you pair now makes a key inside its own browser that cannot be copied out (the laptop keeps only the public half). From then on the phone needs that key **and** its cookie; it proves itself by itself, quietly, in the background, and keeps doing so every 20 minutes while Velora is open. A phone you paired earlier sets its key up the first time it opens Velora after the update - you do nothing. **If a phone loses its key** (Clear site data, a browser reset), it shows "New key needed": press the button, check the laptop shows the same 4-digit number, and say **Yes** on the laptop; a **No** (or no answer) leaves that phone locked out, which is what you want if it was not you. A phone whose browser cannot make keys keeps working as before. If you ever roll back to an older Velora, phones keep working (the older version simply ignores the key).
* **Wi-Fi rejector (6.8.6, Settings → Network, PC only):** *Never use Velora's phone door on a school, college, office or public network.* Under **Networks this PC is on now**, press **Block this network** next to the Wi-Fi you must not use; or type a part of its name (3 letters or more, for example your college's name) under **Block by a word in the name**, so its other Wi-Fi names are caught too. A blocked network gets **no phone door, no Beam and no gallery on the phone**, and Velora sends nothing on it; the phones already connected there are cut off. It works again by itself when the PC leaves that network. The list is kept on this PC only (never in the program folder, never on GitHub). **Unblock** opens a Velora window on the PC and asks for the **master password or the Open password of any folder you protect** (a page alone can never unblock). The installer's own list (and any ".edu" name) cannot be removed here. **Only my marked networks** (off by default): Velora then works only on phone hotspots you marked as trusted, and on no other network.
* **Home network (6.8.10, Settings → Network → Home network, PC only):** *Velora can tell you whether the network you are on could be your home, and remembers it.* The card lists every network this PC is on, with what Velora found (Wi-Fi or cable, how it is protected, the last digits of the router's address, the size of the network) and a plain verdict. Velora **never** calls a network home if it needs a work or school login, has no password, is on a very old protection, needs a sign-in page, is a work (domain) network, is bigger than a /22, or is on your block list or the installer's (the Wi-Fi rejector always wins). If Windows calls it **Public**, press **Make it Private** first. When it looks right, press **This is my home network**: a Velora window asks once, and only your Yes on this PC marks it. The mark is kept on this PC only, stays trusted for about **a year** without being seen (every time you are on it again the year starts over) and is asked about again only if the router really looks different ("Looks like your home network but the router is different. Still home?"). **Forget** removes it. Marked home networks also count for **Only my marked networks**. This only *judges*: it opens no door and sends nothing; the home door itself comes in a later step.
* **Engine slider (7.0.0, Settings → Network → Ways to connect, PC only):** a slider under *Which way to connect*: the phone-hotspot engine on the left, the Home Wi-Fi engine on the right. In **Automatic** the slider only shows which engine is in charge and moves **by itself** when Velora switches. You can move it by hand too, but never silently: a box says what it changes (for example *from Automatic to Home only*), that Velora then stops switching by itself until you press **Automatic**, and asks *Do you accept?* If you press Cancel the slider goes back and nothing changes. In **Both** the slider is switched off (both engines are on). It opens no door that the Home Wi-Fi way switch and the marked home network would not already allow.
* **Home Wi-Fi way (6.8.11, Settings → Network → Ways to connect, PC only):** *Phones can also reach this laptop through your home router, not only through a phone hotspot.* It is **off until you turn it on**. When it is on, Velora opens ONE encrypted door (TLS 1.3 only, its own port) on the network you marked as your home and nowhere else; on any other network, and whenever it is switched off, nothing listens. Anyone on your Wi-Fi who is not one of your paired phones, and does not hold your pairing code, gets no answer at all. **Which way to connect:** Automatic (one way at a time, home first; a switch waits about 20 seconds, and a running Beam transfer keeps going for up to 2 minutes), Home only, Hotspot only, or Both. Each way shows Active, Resting or Off and why. A phone paired on the hotspot is paired again once on the home Wi-Fi (scan the QR); in Devices it stays one phone. Beam starts gentle (10 MB/s) on the home Wi-Fi so the family's Wi-Fi is not slowed; you can choose Very gentle or Off. **Test the home Wi-Fi** (only when you press it) asks a paired phone to measure the link through the router and tells you in plain words if a guest Wi-Fi, client isolation, two routers or a phone VPN stops it. The Windows Firewall rule for it (this program, this port, your home range, Private networks only) is made by Velora's helper only while the door is open, so Windows never shows an Allow-access window. No internet is used.
* **"Not connected" screen, the code scanner and the places (6.8.12, on the phone):** when the phone cannot reach the laptop it no longer shows a bare logo. It says why in plain words, offers **Try again** and **Scan a Velora code**, and lists **the places this phone knows** (your phone's hotspot, your home Wi-Fi) with a **Try** button each - the laptop has a different address in each, and the phone remembers both after it has connected once. It tries again by itself slowly (after 5 seconds, then 15, then every minute) and not at all while the screen is off. **Scan a Velora code** opens a small camera box at the top: point it at the code the laptop shows in Devices → Add a phone. The camera only reads the code - there is no capture button, nothing is saved, shown back or sent - it switches off as soon as a code is read, when you close the box, when you leave the page and after one minute. Only a Velora link is accepted (the address is shown first: *Connect to 192.168.1.8?*, and you press Connect); any other code says *This is not a Velora code*. The laptop still asks Yes on its own screen and the numbers must match. On the laptop, Devices shows each phone once, with where it is known (hotspot, home Wi-Fi), how it is connected now and *Local link - uses no internet data*; to add a phone at home choose the home Wi-Fi in *Phone is on* and, for a phone you already paired on the hotspot, *the same phone as ...*, so it stays one entry.
* Velora never opens the phone connection on public networks (cafés, college Wi-Fi), even if Windows calls them Private. An administrator can also block networks by name: one word per line in `blocked-words.txt` in `C:\Program Files\SecureFolder`.
* **Battery rest:** on a laptop below 30 % battery that is not charging, Velora closes everything except the folders' protection (the phone connection closes; pairings are kept). Plugging in brings it back. Desktops are never affected.

## 12. Beam: send any file
**Beam** sends any file (a video, a song, a ZIP, a document) between your PC and a paired phone, in both directions, 10 GB and more, many files at once. It uses only your phone's hotspot: no internet, no cloud, nothing is stored anywhere except the folder you choose. It is a separate part of Velora: it never touches your protected folders or the gallery.

**Switch it on (PC, once):** open **Beam** in the side bar and press **Set up Beam**, or go to **Settings → Beam**. Choose an **Inbox** folder (where received files land; Velora refuses protected, Windows and network folders) and switch Beam on. It is **off** until you do, and while it is off phones are refused. You need a paired phone first (section 11).

**Phone → PC:** on the phone open **Beam**, press **Choose files to send to the laptop** and pick the files. The PC shows **one question** ("Allow these files?") for the whole batch (the names and sizes). Press **Yes, receive them** and the files arrive in your Inbox. Nothing is taken from the phone until you allow it.

**PC → phone:** on the PC open **Beam**, press **Choose files to send** (under "Send files to a phone") and pick the files in the window that opens. The phone shows **Accept**. Tap it and the phone's browser saves the files to **Downloads**. Nothing is sent until the phone accepts. You can also **drag files from Windows Explorer onto the Beam page** (the dashed "Drop files here" area; the page shows "Drop to send to your phone"): they are offered exactly as if you had chosen them. Dropping works in the Velora window.

So the receiving device always says yes.

**Where each file lands (7.3.0):** inside the Inbox, by kind. All videos (mp4, mkv, mov ...) share one video folder, and so on for every kind. A folder you already have (for example **Videos** or **Pictures**) is used; otherwise Velora makes one, and only when such a file arrives.

| Kind | Folder Velora makes |
|---|---|
| Videos | Beam_Video |
| Pictures | Beam_Images |
| Music and sound | Beam_Audio |
| PDF | Beam_PDF |
| Word documents | Beam_Word |
| Excel and CSV | Beam_Excel |
| PowerPoint | Beam_PowerPoint |
| Markdown (.md) | Beam_Markdown |
| Text and log files | Beam_Text |
| ZIP, RAR, 7z | Beam_ZIP |
| Android apps (.apk) | Beam_APK |
| E-books | Beam_Books |

A kind Velora does not know is saved straight in the Inbox. A protected folder or a shortcut to another place is never written into.

**While it runs:** you see "1,240 MB of 9,800 MB, 12.6 %" for every file and for the whole batch, the speed in MB/s, the time left and the Wi-Fi band (2.4 GHz is slow, 5 GHz is about four times faster). The phone's gallery and music **wait** while a transfer is running (a banner says so). Press **Pause transfer** on either device to free them at once, then **Continue** later.

**What keeps it safe:**
* Files are sent in parts of 8 MB. Each part and then the whole file are checked (SHA-256) before the file gets its real name. A damaged part is thrown away and sent again.
* A cut hotspot, a phone that falls asleep, a restart or a power cut: the transfer continues from the last good byte. **Cancel** deletes the leftovers.
* A file is **never overwritten**. If the same file is already there, the phone asks **Skip** or **Keep both** (the second becomes "name (2)").
* **Programs** (.exe, .bat, .ps1 and similar) are held aside in **Held by Velora** until you press **Release** (twice). Odd names (path tricks, Windows device names) are cleaned.
* **Where finished transfers go:** the moment a transfer is finished it leaves the live list. On the PC it appears at the top of the **History** ("Sent to…" / "Received from…", with the time). On the phone it moves to a short **Finished** list (press **Clear** to empty it). Only transfers that are still going, paused or need a look stay as cards.
* **One transfer at a time (6.8):** only ONE batch of files moves at any moment - across all your phones (two Androids, two iPhones, or a mix) and in both directions. A second batch is not refused: it **waits in line** and starts by itself when the first one ends. The order is the order you pressed **Yes** (a phone that sends to the PC) or the order the phones pressed **Accept** (PC to phone). The waiting card says "Waiting for your turn - after Pixel (3 files)" on the phone and "Waiting - starts after …" on the PC, where an **In line** strip shows who moves now and who is next. On the PC a waiting batch has **Run next** (moves it to the front, without stopping the one that moves) and **Cancel**. If the moving phone loses its connection, it is stopped, the next one starts, and the returning phone goes to the **back** of the line (the same for a phone that pauses and continues). A transfer that moves no byte for 2 minutes is stopped so it can never block the line, and a phone that is given its turn but does not start within a minute loses it. When a turn begins Velora checks the Inbox and the free space again. After a restart every unfinished transfer is "connection lost" and joins the line as its phone comes back. You can switch this off in **Settings → Beam → One transfer at a time** (then several may move together, as before 6.8) - not recommended: two big transfers together can overload the laptop.
* **Gentle mode** (Settings → Beam) limits the speed to keep the devices cool: Off, Gentle (10 MB/s) or Very gentle (4 MB/s).
* **Wi-Fi band per phone (6.8):** if the PC has two Wi-Fi adapters (two networks), each phone is shown the band, speed and signal of the adapter ITS link uses; on the PC all connected adapters are listed. A phone that is not on Wi-Fi (cable, or an adapter that shares a hotspot) shows no Wi-Fi label.
* Only your paired phones can use Beam. The activity log keeps counts only, never a file name; the list of names stays on the PC and can be cleared on the Beam page.
* **Devices → Link speed** measures the speed between the phone and the PC.

**Good to know:** files going to the phone are saved by the phone's own browser, so Velora cannot check them on the phone (it only counts that every byte was sent). Android may ask once whether to allow downloading several files.

## 13. Settings
Settings is split into **six groups** on the left - Appearance, Gallery, Music, Phone & network, Security, About. A group that has more than one topic shows them as **tabs** above its page (for example Gallery: Ways to look, Folders, People info). Each setting shows one short line; press **More** to read the rest. The table below lists every topic; the search box at the top finds any setting. A change is applied when you choose **Save changes**; if you leave with unsaved changes, Velora asks first. Theme and accent colour apply at once.

| Topic | What is in it |
|---|---|
| **Look** | **Theme:** Dark, Light or System. **Accent colour:** Veil, Jade, Red, Blue, Amber or Pink. Add-on looks: **Glacier** (frosted glass) and **Neon**. |
| **Gallery** (group: Ways to look, Folders, People info; the Terra globe shows **photos only** - a switch brings the names back; Sketch search has a **Whose photos** picker like the Spectrum) | Which gallery pages are shown (Moments, Swipe, Pulse, Orbit and the rest), plus **Keep the screen on** and **Music button steps aside** (phone). |
| **People info** (7.0.0, PC only) | A small spreadsheet about the people of the folder that is open in the Gallery. **One row for every person the gallery shows** (the rows follow the tick boxes of *Gallery folders*: leave a subfolder out and its row disappears; tick it again and everything you wrote for her is back). **Columns you make**: Birthday, Born place, Debut date, Group, Notes … (a new folder starts with Birthday, Born place and Notes; the Birthday column can be renamed - for a group, “Debut date” - but not removed). Ten types: **Text, Long text, Date, Number, Choice, Tags, Yes / No, Rating, Link, Colour**. A date can be a full day, a month or only a year, shown and typed **dd-mm-yyyy** (03-02-2001; a month is 02-2001, a birthday without a year 03-02; other writings such as 3 Feb 2001 also work, always read day first). **Type into a cell, or copy cells in Excel and press Ctrl+V on a cell** - the block fills from that cell on. **Paste a whole sheet** takes a sheet with its heading row: Velora matches the names (any case, with or without accents), joins headings you already have, makes new columns for new headings and **looks at the values to guess each type** (dates, numbers, yes/no, a short repeated list = a choice, words joined by commas = tags …); you see the plan before anything is written. New choices and tags you type or paste are learned. **Copy as text** gives the table back for Excel (if this window will not copy by itself, the text is shown so you can copy it). Under the buttons a line says in words what the last button did. An **On** box per row: untick it and she has no details card (nothing is deleted - handy for a folder such as Contact Sheet). What you write shows on **that person’s own page** (phones show it too but cannot change it). It is kept **inside the folder** and nothing is sent anywhere. The old **Set birthday** button is the Birthday column: one table, one answer. A link is only shown as text with a Copy button; Velora never opens it. |
| **Gallery folders** | Which protected folders and subfolders appear in the gallery, with picture counts and Tick all / Untick all (PC only). |
| **Music** | Music on or off, its kind and volume. |
| **My songs** | Your songs folders (add, take off) and the song analyser: progress, the tempo, key and feel found for each song (PC only). |
| **This window** | How Velora's window behaves on this PC, including **Graphics**: which graphics chip draws the window. The recommended choice is shown first. The chip is chosen **once, when the window opens** (the graphics card when there is one) and kept: since 6.3.1 Velora never switches chips when the power changes. Windows' own graphics settings are never changed. |
| **Beam** | The Beam switch, the Inbox folder, Gentle mode, One transfer at a time and this PC's Wi-Fi band (PC only). |
| **Network** | Three headings, opened one at a time by clicking: **Ways to connect** (home Wi-Fi and phone hotspot), **Home network** (mark your own Wi-Fi) and **Wi-Fi rejector** (networks Velora must never use) (PC only). |
| **Security & backup** | Panic key and auto-lock, and the **Velora master password** (7.0.0, optional). Every protected folder keeps **its own password**, the only key to that folder's files. The master password is a second, separate kind, for **Velora itself**: it confirms unblocking a Wi-Fi network, protecting another folder, the panic key and auto-lock, and changing or removing the master password. A change to Velora is accepted with **either the master password or the Open password of any one folder you protect** - so forgetting one never locks you out (a forgotten master password is replaced by typing any folder's password). It can never open a folder, a folder cannot use it as its password, and until you set it a folder's Open password is what is asked. Three wrong passwords at these questions refuse Velora's own settings for an hour (folders are not locked by that). Passwords are typed only in Velora's own windows. **Velora offers it once, the first time it starts** (right after a fresh install, before your first folder is protected; or the first start after an update from an older Velora): choose a master password now, or press **Not now** - it is then never asked again by itself, and you can set it any time here. |
| **Policy** | Velora's rules (security, privacy, graphics, battery, Beam), with **Download PDF** for the full policy document. |
| **About & updates** | The version and checking for updates. Below, folded until you click: **What protects you**, **What's new** and **Help**; then the speed report and Velora Doctor. |

On a phone, Settings shows only what applies to the phone.

### Agents: nine small helpers (on the PC)
An agent is a small part of Velora with one job. No AI and no internet. Each has its own switch in **Settings → Agents**. What they have to say appears on **Home** and as a small pop-up.

| Agent | What it does |
|---|---|
| **Backup** | Plug in a USB drive and it offers to copy what is new in your open folders into **Velora backup** on the drive. **The copies are not protected:** anyone holding the drive can open them. It never deletes anything from the drive. |
| **Phone connection** | When a paired phone cannot reach this PC, says why and offers the Network settings. |
| **Adapting agent** | Reads each picture before Atelier draws it and sets everything to suit it. |
| **Colour agent** | Picks and mixes each painting's colours while Atelier draws. |
| **Atelier queue** | Makes several Atelier videos one after another; you choose which to save (see Atelier above). |
| **Beam mover** | After photos or videos arrive by Beam, offers to move them into a protected folder (into its folder **From Beam**). Nothing is overwritten. |
| **Health check** | Checks Velora once a week and speaks only when something is wrong. |
| **Duplicate spotter** | Says when files you add are exactly the same as ones already in the folder. Deletes nothing. |
| **Birthdays** | Says that someone in your open folder has a birthday today (from **People info**). No name in the pop-up. |

Backup, Beam mover, Duplicate spotter and Birthdays can only look inside a folder **while it is open**. All of them rest when Velora rests.

## 14. Activity
**Activity** lists what happened to your folders: opened and locked, items added while a folder was open (pasted, dragged, saved or downloaded into it), items copied or cut from it, Beam transfers, wrong passwords (and where they were typed), protection changes, phones added or removed.

- Press **Show activity** on a folder and type its password. The filters (**Added**, **Copied / saved out**, **Beam** and more) and the search box narrow the list. Click a line for its details.
- The open list is **live** (7.3.0): a small watcher adds new activity by itself within a few seconds, for 10 minutes. After that, press **Start again**.
- Beam lines show how many files and how big, never their names.
- **Not seen:** dragging a copy out with the mouse, a program's own "Save as", and replacing a file with another of the same name.

The log is sealed, so an entry cannot be quietly changed.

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
* your ports, settings, master password and **paired phones are kept**, so the phone does not need to be paired again (a `ports.txt` from before 7.0 simply has no home Wi-Fi port and gets the default, 8767);
* Velora's helper is replaced by the new one, so the master password and the new commands exist; the **first start** after an update from before 7.0 offers the master password once;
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
| Phone and PC are on the same Wi-Fi but the phone cannot reach the PC | The router is probably keeping Wi-Fi devices apart ("AP isolation"). Turn that off in the router, or use **Devices → Laptop hotspot**. |
| The phone says the certificate is not trusted | Follow the one-time "trust its certificate" step Velora showed after pairing (or pair again). On an iPhone it has two parts: install the profile **and** switch it on in *Certificate Trust Settings* ([IPHONE.md](IPHONE.md)). |
| An iPhone's Home Screen icon says "not paired" | An iPhone keeps that icon apart from Safari. Use Velora in Safari. |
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
| `C:\ProgramData\SecureFolder` | The helper's settings (including only a salted check of the master password) and its error log. Removed by Uninstall. |
| `C:\ProgramData\VeloraRollback` | Update logs and the backups of earlier versions (the newest 5 are kept). |
| `%LOCALAPPDATA%\SecureFolder` | Your own settings, error log and `music-folders.txt`. The `phone` folder inside holds the phone certificate and the list of paired phones. Do not delete it, or every phone must be paired again. |
| `%LOCALAPPDATA%\Velora` | Your Wi-Fi rejector list (`rejector.txt`), the networks you marked as home (`home-networks.txt`) and the home Wi-Fi switch (`home-door.txt`). Kept on this PC only. |
| Inside each protected folder | A hidden vault folder that holds the locked files. Never move or delete it. The hidden `.velora` folder next to it holds the gallery's small helpers, including `people.txt` (your People info for that folder). |
| Task Scheduler → `\SecureFolder` | **Helper** (SYSTEM, at start-up) and **Agent** (you, at sign-in). |
