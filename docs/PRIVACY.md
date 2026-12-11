# Velora privacy policy: LOCAL ONLY

*Part of the Velora policy (docs/VELORA-POLICY.md, rules P1-P8; Settings > Policy shows them with the app's live checks).*

**Rule:** Velora never sends anything (photos, file names, folder names, passwords, PINs, recovery codes, activity, settings, usage numbers) off this laptop, except straight to *your own paired phone* over your phone's hotspot. It has no account, no cloud, no analytics, no updates and no "phone home". It works with the internet switched off.

This is enforced in the code and checked by tests (`tests/core/LocalOnlyTests.cs`, `tests/ui/gallery.mjs`), so a later change that breaks it fails the tests.

## Music
The music (4.5) is written and played on the device itself with the browser's Web Audio: no music file, no download, no streaming, no internet. Which songs play is never stored or sent anywhere; only the volume, mute and a hand-picked genre are kept in this browser.

## My songs and the song analyser (6.4)
The folders of your own songs are chosen on this PC only, in a Velora window; a phone and the page cannot change them, and a protected, Windows or network folder is refused. Velora only reads your songs: it never copies, changes or deletes one. The analyser keeps a few numbers per song (tempo, beats, key, feel) next to the list of folders, on this PC only, and forgets them when a song changes or is gone. No song, name or number is sent anywhere except to your own paired phone over your hotspot, which may read the numbers.

## Blocked networks (4.5.1): a college or office network is never touched
Velora sends nothing to any network and makes no outgoing connection at all (the engine only listens; the window cannot even look up a name: `--host-resolver-rules` maps every name except this PC to "not found", WebRTC and QUIC are off). The one thing that could reach a network is the phone door, and that is refused on a blocked network under ANY name: `core/NetGuard.cs` blocks a network whose Wi-Fi name, DNS suffix or adapter contains a blocked word or ends in ".edu", and remembers that network's gateway and DNS suffix (`%LOCALAPPDATA%\Velora\blocked-networks.txt`, editable: one word, suffix or gateway per line), so it stays blocked when it shows up with a different name, even if Windows marks it Private. Blocked words (5.0.5) are one per line in `blocked-words.txt` in the program folder (only an administrator can change it; the installer copies `private\blocked-words.txt` there if you keep one next to the source - that folder is never published). Use your phone's hotspot for the phone door. Also: the phone door takes at most 48 connections at once; replies say `object-src 'none'; frame-src 'none'`.

## What the code guarantees
| Where | How | Checked by |
|---|---|---|
| The laptop servers | Listen only on `127.0.0.1` (this PC). The engine contains no code that connects out: no web client, no HTTP client, no DNS lookups, no outgoing sockets. | `Engine_MakesNoOutgoingConnections` |
| The phone door | HTTPS on the phone port (8766, or the free port the installer chose: `ports.txt`), listening only on the laptop's address on networks you marked **Private** (your hotspot); paired phones only; firewall rule for Private networks only. | `Engine_MakesNoOutgoingConnections`, existing phone tests |
| Every page (laptop and phone) | Every reply tells the browser: load and contact **this server only** (`default-src 'self'`, `connect-src 'self'`), no embedding, no referrer, no caching. There is one place in the code that writes replies, so none can skip it. | `EveryReply_TellsTheBrowser_SelfOnly` |
| The web app | No outside address anywhere (no fonts, no CDN, no icons from the web); every request is a relative Velora address; no beacons, no web sockets, no share sheet. | `WebApp_HasNoOutsideAddress`, `Fetches_AreSameOriginOnly`, browser test "nothing loaded from anywhere else" |
| Velora's window (WebView2) | Private profile; no extensions; no Microsoft-account sign-in; no SmartScreen / reputation look-ups; crash reports stay on this PC; the engine's background services off (background networking, component updates, sync, reliability pings, phishing checks, metrics upload, crash upload); every request to anything but Velora is refused before it leaves; navigating away is refused. Checked live: example.com, google.com, a local network address and an outside image were all blocked. | `Window_BackgroundServicesOff` + live window check |
| Fallback window | Edge in app mode with Velora's own profile and the same switches. | `Window_BackgroundServicesOff` |
| Phone browser history | Page titles on the phone are always just "Velora", and gallery addresses carry short codes (`#/gallery/muse/m1a2b3c4`), never a person's name, so a browser that syncs its history online has nothing personal to sync. | `PhoneTitle_AndAddresses_CarryNoNames`, browser test |
| Snapshots of the screen | The moment Velora leaves the screen (app switcher, Alt-Tab, the phone's recent-apps snapshot, the phone losing focus) every photo is blurred; sharp again on return. | browser test "Privacy veil" |
| Forgotten windows | A browser window that has not been back for 8 hours must ask Velora again (open pages renew themselves). | `ServerTests.BrowserSession_ExpiresAfter8HoursAway` |
| Install check | `tools/folder-check.ps1` prints only counts and IDENTICAL / DIFFERENT, never a file name (unless you ask with `-ShowNames`). | - |

## What a lock stops, and what it cannot (5.0.3)
* **A lock stops:** your everyday Windows account, every program running as you, File Explorer, search, Recent files, other people's Windows accounts on this PC, and a phone that is not paired. A locked folder's items sit in a hidden vault closed to everyone; only Velora's SYSTEM helper opens it, and only with the folder's password.
* **A lock without encryption cannot stop** a Windows **administrator** who takes ownership of the files, or someone who takes the **disk** out or starts the PC from another system. They could read the photos. Only **"Encrypt the files while locked"** stops that: the contents are then AES-256 encrypted with a key protected by your password.
* Encryption is offered for folders up to **2 GB / 20,000 files**. Every folder page in Velora shows "Encrypted" or "Not encrypted", so you always know which one you have.
* Velora never stores a password, only a salted check of it. If you forget the password and recovery is off, an encrypted folder can never be opened again.

## What code cannot control (honest limits)
* **Windows itself** and **the phone's browser** have their own settings outside Velora. Velora's pages give them nothing personal to send and load nothing from outside, but for full peace of mind:
  * Windows: *Settings > Privacy & security > Diagnostics & feedback*: "Send optional diagnostic data" off.
  * Phone (Chrome or Edge): turn off "Help improve Chrome / Edge" (usage statistics), keep Safe Browsing on *Standard* (not Enhanced), and don't share your screen while Velora is open. Velora's photos are only ever shown in the page, never uploaded by it.
  * Keep the protected folder out of OneDrive and Google Photos backup (Velora already refuses to protect a OneDrive folder).
* **Claude (this build session):** whatever was shown to Claude while building Velora (code, test output, file and folder names that appeared on screen) travels to Anthropic as part of that chat; whether chats may be used for training is set in your Claude account (*Settings > Privacy*). Your photos were never opened or sent: every test used made-up photos in `%TEMP%`. **Velora itself contains no Claude or Anthropic code and never talks to Claude.**

## Typing a folder password on a paired phone (4.4, only if you switch it on)
Off by default. When you switch it on for one phone (on the laptop only), the password you type on that phone travels in one request over the encrypted hotspot door to the laptop, which checks it exactly like a password typed on the laptop. It is never put in an address, stored, logged or sent back; the phone page clears it as soon as it is sent. The folder's activity log records that it was opened from that phone.
