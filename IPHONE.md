# Velora and your iPhone

> **Status (Velora 6.7): built from Apple's own documentation, not yet tested on a real iPhone.**
> Everything here follows how iOS is documented to work, and the parts that Velora controls are tested on a PC. The parts that only a real iPhone can show (the trust switch, Safari's downloads) are listed in [the test checklist](#6-the-test-checklist-for-a-friend-with-an-iphone) below. If something differs on your iPhone, please say so: it is a bug in this guide, not in you.

Velora itself runs **only on Windows** (10 or 11, 64-bit). The iPhone is the *phone side*: it opens Velora's pages in **Safari** over your hotspot, exactly like an Android phone opens them in Chrome. Nothing is installed on the iPhone, there is no App Store app, and nothing leaves your PC except straight to your own paired phone.

A Mac or Linux computer cannot run Velora. An **iPad** uses the same steps as an iPhone (untested).

## 1. What you need

* Velora installed on a Windows PC (see `README.md`).
* An iPhone with **iOS 16 or newer**, and **Safari**. Use Safari only: Chrome, Edge and the other iPhone browsers are not supported and were not studied.
* The iPhone's **Personal Hotspot** (or any private network both devices share), with the PC connected to it.
* **A phone that is yours.** A phone managed by work or school, or one in Lockdown Mode, may refuse the one step that needs your Settings (see [Security](#2-security-what-you-are-agreeing-to)). Velora cannot change that, and does not try.

## 2. Security: what you are agreeing to

An iPhone treats installing a certificate as a serious step, and it should. Here is exactly what Velora asks, in plain words.

**What the certificate is.** Velora makes its own small "certificate authority" on your PC the first time the phone door is used. The iPhone is asked to trust that one certificate, so that Safari can open `https://<your PC's address>` without a "Not Private" warning and the connection to your PC is encrypted.

**What it can and cannot vouch for.** The certificate is made with Apple-readable limits (*name constraints*, marked critical): it may only vouch for the **private address ranges** (10.x.x.x, 172.16-31.x.x, 192.168.x.x - what a hotspot or home network uses) and for no website name and no IPv6 address. A certificate with these limits cannot be used to impersonate your bank or any site on the internet. iOS checks name constraints when it trusts a certificate; this has not yet been confirmed on a real iPhone.

**Where the key lives.** Only the *public* certificate goes to the iPhone. The private key stays on your PC in a file protected by Windows (DPAPI, for your Windows account only). The iPhone never receives it, and Velora's profile contains no private key (this is tested).

**What the profile contains.** Velora offers the certificate as a small Apple *configuration profile* with **one** payload: a certificate. No VPN, no proxy, no Wi-Fi, no restrictions, no settings, no apps. It is **not signed** (Velora has no Apple signing key), so iOS shows "Not Signed" in red: that is expected and is not a sign of tampering. You can read every word of it in Settings before you install. (A test checks that the profile has only a certificate in it.)

**What Velora never does.** It never installs an app, never changes an iPhone setting, never asks for your Apple ID or passcode (iOS asks for your passcode itself, to confirm the install), and never tries to switch the trust on for you. The **two taps in Settings are yours**: install the profile, and turn on trust. That is Apple's design, and Velora keeps to it.

**How to remove everything:** Settings → General → VPN & Device Management → *Velora (this PC only)* → **Remove Profile**. The trust goes with it. Do this if you ever stop using Velora, or sell the iPhone. (The certificate lasts 10 years. If your PC ever makes a new one, Velora's card appears again and you repeat step B.)

**Other iPhone settings worth knowing:**

| Setting | What to know |
|---|---|
| **Safari → Downloads** | Files that Beam sends to the iPhone are saved by Safari. By default Safari may save them in **iCloud Drive**, which means they leave your hotspot for Apple's servers. Choose **On My iPhone** (Settings → Safari → Downloads, or Settings → Apps → Safari → Downloads) if you want them to stay on the phone. |
| **iCloud Safari sync** | Safari can share tabs and history between your Apple devices. Velora's page title is always just "Velora" and gallery addresses carry short codes, never a person's name, so what syncs says almost nothing. Close the tab when you are done if you prefer. |
| **Not opening Velora for a week** | Safari may forget a website's *saved settings* (such as which Look you like) after about 7 days without a visit. The pairing itself is kept by Safari as a normal long-lived cookie, so it should survive; if it ever does not, pair again with the laptop's code. |
| **Private Browsing** | Do **not** use a Private tab for Velora: Safari throws the pairing away when it closes. |
| **Private Relay / "Limit IP Address Tracking"** | Local addresses such as your hotspot are never sent through Private Relay. If the page does not load, turn off Private Relay for this Wi-Fi network (Settings → Wi-Fi → ⓘ). |
| **Screenshots and the app switcher** | As on Android, Velora blurs every photo the moment the page leaves the screen, so the app switcher never shows one. A screenshot you take yourself is yours. |
| **Local Network** | Safari does not ask for it on a page you open (only apps do). If an iOS version ever asks, allow it for Safari. |

## 3. Step by step

### A. Pair the iPhone (once)

1. On the iPhone turn on **Personal Hotspot** (Settings → Personal Hotspot → Allow Others to Join). Leave "Maximize Compatibility" **off** if you can: it forces the slow 2.4 GHz band.
2. Connect the PC to it, and make sure Windows marks the network **Private** (Velora → Devices has a *Make it Private* button).
3. On the PC: Velora → **Devices** → switch on **Let paired phones connect** → **Add a phone**.
4. Open the iPhone **Camera**, point it at the QR code and tap the link. Safari opens.
5. The first time, Safari may say **"This Connection Is Not Private"**. That is expected: it has not yet been told to trust Velora. Tap **Show Details** → **visit this website** → **Visit Website**. (It goes away after step B.)
6. Compare the **number** on the iPhone with the one on the PC and click **Yes** on the PC.

### B. Let the iPhone trust Velora (once)

Velora shows a card with these steps on the iPhone:

1. Tap **Get the Velora profile**. Safari asks *"This website is trying to download a configuration profile. Do you want to allow this?"* → **Allow** → **Close**.
2. Open **Settings → General → VPN & Device Management** (on older iOS: *Profile Downloaded* right under your name). Tap **Velora (this PC only)** → **Install** → enter your passcode → **Install** → **Install** → **Done**. "Not Signed" is expected.
3. Open **Settings → General → About → Certificate Trust Settings** (the last item). Under *Enable full trust for root certificates*, switch **SecureFolder Muse (this PC only)** **on** and tap **Continue**.
4. Close Safari fully (swipe it away) and open Velora again. The card on the iPhone turns to **"All set"** and goes away.

If the trust switch is missing (some iOS 18 versions hide it the first time): remove the profile (Settings → General → VPN & Device Management → Velora → Remove Profile), restart the iPhone, and install it again. If Safari will not install the profile, the card also offers the **plain certificate file** (same steps; if Safari says it is invalid, tap Share → Save to Files, then open it from the Files app).

### C. Use it

Open the link in **Safari** and use Velora there. Bookmark it, or use **Share → Add to Home Screen** for an icon.

**One iPhone difference:** an icon on the Home Screen is a separate little browser with its own memory. It does **not** know the pairing you did in Safari, and you cannot scan a code from it. So: **pair and use Velora in Safari.** If you add the icon anyway and it says "not paired", just open Velora in Safari again.

### D. Two questions iOS may ask (6.8.12)

* **“Allow to find devices on your local network?”** Choose **Allow**. It is how Safari reaches your laptop on your hotspot or home Wi-Fi. If you said Don't Allow: *Settings → Privacy & Security → Local Network → Safari → on*.
* **“Would like to use the camera”** appears only when you press **Scan a Velora code** on the *Not connected* screen (the camera box at the top). Allow it if you want to scan the laptop's code from inside Velora; or use the iPhone's own Camera app as before. The camera only **reads the code** while the box is open - nothing is saved, no picture is made, nothing is sent - and it switches itself off when a code is read, when you close the box, when you leave Safari and after one minute. Velora opens only a **Velora link** (it shows you the address first: *Connect to 192.168.1.8?*); any other code says *This is not a Velora code*.

On a home Wi-Fi the laptop has another address than on the hotspot. After one scan at home the iPhone keeps **both places** (*Places this iPhone knows* on the *Not connected* screen), so you press **Try** on the right one instead of scanning again.

## 4. Beam on an iPhone

* **Keep Safari open and the screen on while Beam moves files.** An iPhone pauses a page when the screen locks or you leave Safari. Beam is built for that: nothing is lost, and the transfer carries on from the last good byte when you come back. (Velora asks the iPhone to keep the screen awake while a transfer runs, where iOS allows it.)
* **Sending from the iPhone:** pick files with **Choose files**. From *Photos*, iOS may convert HEIC to JPEG unless you choose **Options → All Photos Data**. Files picked from the *Files* app are sent untouched.
* **Receiving on the iPhone:** Safari saves the file in its Downloads folder (see the table above). Safari may ask once whether to allow several downloads. Velora cannot check what the iPhone did with the file after the last byte was sent.
* Videos or files of many GB work, but the iPhone must stay awake for the whole transfer.

## 5. If something goes wrong

| What you see | What to do |
|---|---|
| "This Connection Is Not Private" every time | The trust steps are not finished: do **B** (profile **and** the Certificate Trust Settings switch). |
| "Get the Velora profile" does nothing | Allow the download when Safari asks. If you tapped Cancel, tap the button again. |
| The profile will not install, or *Install* is missing | A phone managed by work or school, or Lockdown Mode, may not allow it. Ask whoever manages the phone. Velora cannot (and should not) work around it. |
| The trust switch is not listed | See the iOS 18 note in step B. |
| The page does not load at all | Is the PC on the iPhone's hotspot with the network set to **Private**, and **Let paired phones connect** on? Is Private Relay off for this network? Is the iPhone's hotspot still on (it switches off when nothing is connected)? |
| "Not connected to your laptop" after the hotspot was off | The PC got a new address. On the PC open Velora → Devices: scan its **Reconnect** code with the Camera. |
| The Home Screen icon says "not paired" | Use Velora in Safari (see *C. Use it*). |
| A Beam transfer stopped | The screen locked. Open Safari again: it continues by itself, or tap **Continue**. |

## 6. The test checklist for a friend with an iPhone

Thank you. Please try this with your own iPhone and tell the owner what worked, what did not, and your **iOS version** (Settings → General → About). Nothing here changes anything on your PC except what Velora normally does.

1. [ ] Camera scan opens Safari, and the "Not Private" page can be passed (A5).
2. [ ] Pairing works and the numbers match (A6).
3. [ ] "Get the Velora profile" asks permission, and the profile shows in Settings (B1-B2). Does it say "Not Signed"? Does it show Velora's description?
4. [ ] The Certificate Trust Settings switch is listed and can be turned on (B3).
5. [ ] After closing Safari and reopening, no warning shows, and the card says "All set" (B4).
6. [ ] The gallery opens, photos show, swiping works, the corrected-date box can be typed in.
7. [ ] Text fields do not zoom the page when tapped; the bottom tab bar is not hidden by Safari's bar.
8. [ ] Beam: send one photo and one big file (over 1 GB if you can) both ways; lock the screen halfway and check it continues.
9. [ ] Beam to the iPhone: where did Safari save the file (Files → Downloads)? Did iCloud Drive get a copy?
10. [ ] Remove the profile (Settings → General → VPN & Device Management → Remove Profile): does Velora then warn again, as expected?
11. [ ] "Not connected" screen (switch the laptop's hotspot off): does **Scan a Velora code** open the camera box at the top, ask for the camera once, and show the picture? Point it at the laptop's code: does it say *Connect to ...?* and, after **Connect**, open the pairing page? Point it at any other code: does it say *This is not a Velora code*? Is the camera light off the moment a code was read?
12. [ ] On the home Wi-Fi: does Safari ask about the local network (D)? After allowing it, can the iPhone reach the laptop's home address?
13. [ ] (7.0) A person's page: does the **Terra** button open a globe that turns when you swipe it, and does a tap on a photo open it? Does the **About** card (People info) show on her page, with no Edit button?
14. [ ] (7.0) The laptop's **master password** is for the laptop only; the iPhone never asks for it and never sees it.

## 7. Why this way (for the curious)

* **Why not a real iPhone app?** An App Store (or TestFlight) app needs a Mac to build it and a paid Apple developer account. A web page needs neither, and keeps Velora's rule that nothing is installed on your phone.
* **Why not skip the certificate?** Without it Safari warns on every visit and will not let a page like this keep its offline copy. Apple also lets no web page switch the trust on itself, which is a good thing.
* **Why Safari and not the Home Screen icon?** iOS keeps a Home Screen web app's cookies and storage apart from Safari, so it cannot share the pairing, and an icon cannot scan the laptop's code.
* **What was studied:** Apple's published requirements for trusted certificates (valid at most 398/825 days, a name in the *Subject Alternative Name*, the *server authentication* purpose, RSA 2048 and SHA-256; Velora's phone certificates meet them: 390 days, IP address as name, 2048-bit RSA, SHA-256), the way Safari hands certificate and profile downloads to Settings, the *Certificate Trust Settings* switch for manually installed roots, iOS's separate storage for Home Screen web apps, and Safari's rules for downloads and screen wake.
