# Velora (native) - a separate, real Windows window, milestone 1

A brand-new, native Windows app for Velora's laptop screens, built beside the existing web-based Velora
(`core/`, `app/`, `android/`) without changing one byte of it. This is the first small piece only: see your
protected folders, open one with its Open password, and see that folder's photos - as real Windows controls,
not a browser page.

## Where this lives, and why

Inside the same Velora repository, in this new `native/` folder, rather than a separate repo on the side. Reasons:
- One history, one set of rules (`docs/VELORA-POLICY.md`), one "say Update before anything installs" habit -
  not two projects that can quietly drift apart.
- It is reviewed and tested the same way the rest of Velora is, with its own clearly separate pieces
  (`native/src`, `native/tests`) that never touch `core/`, `app/`, `android/`, `tests/`, or `scripts/`.

## How it is built - on purpose, the same way Velora already builds itself

Velora has no Visual Studio project file at all: `scripts/Velora.ps1` and `tools/test-core.ps1` compile
`core/*.cs` straight into memory with the C# compiler that already comes with Windows, through PowerShell's
`Add-Type`. Nothing is written to disk for an antivirus to flag, and nobody needs to install anything.

This native app follows the exact same approach: `native/run-native.ps1` compiles `native/src/*.cs` the same
way and opens the window. No `.sln`, no `.csproj`, no SDK install. The window itself is built in plain C# code
(no separate `.xaml` files), because a `.xaml` file normally needs an extra build step that Add-Type alone
cannot do.

    .\native\run-native.ps1            opens the window
    .\native\run-native.ps1 -Check      only checks it compiles, no window
    .\native\tests\run-native-tests.ps1 runs this app's own tests

## WPF, not WinUI 3

The task asked for a recommendation. WPF is used here because: it is mature and extremely well documented;
Velora's own code already references WPF's imaging pieces (`core/MuseDoor.Http.cs` uses
`System.Windows.Media.Imaging` for JPEG encoding) so the assemblies are already a known quantity on this
machine; and, importantly, WPF can be built the dependency-free way above - WinUI 3 is a modern,
packaging-and-SDK-heavy framework that would force this project to finally need Visual Studio or the .NET
SDK installed, breaking the "nothing to install" habit the whole rest of Velora follows.

## How it talks to Velora - nothing new on the backend side

This app is only a new client of Velora's existing local server (`http://127.0.0.1:<port>/api/v1/...`,
`core/Server*.cs`), the exact interface the web page and the phones already use - see `VeloraClient.cs`:

1. **Getting in.** Exactly like a browser tab: it asks `POST /api/v1/prompts?kind=session`, which makes
   Velora show its own existing native "Allow this window?" question on the laptop (`Agent.Velora.cs`,
   `AskAllowWindow`). A "Yes" there hands back a one-time link; following it sets the same session cookie a
   browser gets. No core file was touched to allow this - the ability was already built for "an installed app"
   (the dialog's own wording), and this app simply is that installed app.
2. **Opening a folder.** It asks `POST /api/v1/prompts?kind=open&folder=ID`. Velora opens the **same existing
   native Open-password window** it always has. The owner types the password there, on the laptop, exactly as
   policy S6/S9 require ("the password is still typed here, never in the page") - never inside this new app.
   This app only waits for the answer.
3. **The photos.** Once open, the same gallery routes the web page reads (`GET /api/library`, and
   `GET /g/<key>` etc. for the image bytes) are read here too, and drawn with ordinary WPF `Image` controls.

So: no helper-pipe code, no password box, and no gallery logic was reinvented. Every one of those already
exists, is already tested, and is already audited against `docs/VELORA-POLICY.md` - this app is simply a
second, native front door to the exact same house.

## What was checked, and what it took to get there

Tried for real on the owner's own laptop, with the real, already-running Velora (version 7.6.2): the native
"Allow this window?" question appeared and was answered; a real folder ("Personal_new") was opened with its
real Open password, typed into Velora's real password window; its real photos appeared in the grid, natively.

Three real bugs turned up along the way and were fixed, each confirmed working afterwards:
- A status message was being set from a background thread instead of the window's own thread (WPF refuses
  that) - crashed the very first try. Fixed by not forcing those calls off the window's thread.
- Opening a folder was read as "still waiting" the instant it started, instead of actually waiting for the
  password window's answer - so it always failed immediately. Fixed by reading Velora's reply correctly.
- An error in a button click, with nothing catching it, let WPF silently kill the whole window - "Allow" was
  answered but nothing happened next, with no message at all. Fixed by giving the app a proper safety net
  (`Program.cs`): any such error is now logged to a plain text file and shown in the window, and the app stays
  open instead of vanishing.
- A photo list read a moment too early came back "0 photos", because Velora was still scanning the folder's
  files. Fixed by waiting for that scan the same way the web page's own code does.

Still only tried with one folder, on one PC, in one short session - not yet with a wrong password, a very
large folder, Beam, Atelier, or the rest of Settings (see below).

A fourth bug turned up once more pages were added: the folder list's row held its display text in a plain
public field, and WPF's `DisplayMemberPath` binds through reflection to real CLR properties only, never plain
fields - so the name never actually drew even though the row still worked well enough to select and open.
Fixed by changing the field to a property.

## What else is built now (Activity, Devices, Agents, some of Settings)

Four more pages, each a new client of an existing route, nothing changed on the backend:
- **Activity** - a folder's sealed activity log: kind filter, search, the integrity badge, 10-minute live
  updates, and a text-file export. Same as `app/js/views/activity.js`.
- **Devices** - phone access on/off, the paired-phones list (typing toggle, remove, sign out all), which
  folders show on phones, marking a Windows network Private, and starting a phone pairing. Same as
  `app/js/views/devices.js`, **minus its QR code**: drawing one needs a correct QR encoder (version/format
  info, Reed-Solomon error correction, mask selection) written from scratch, with no way to check it actually
  scans until a real phone tries it - too easy to get subtly wrong unseen. For now the pairing link and number
  are shown as plain text to type into the phone's browser or send another way. A QR picture is a separate,
  later step, once it can be tried live with a real phone - noted here next to the GPU question below.
- **Agents** - the agents, each with its own on/off switch, and anything one currently wants to say with its
  own buttons. Same as `app/js/core/agents.js` and `app/js/views/settings/agents.js`.
- **Settings** - a start, not the whole six groups: the master password (set/change/remove), Velora Doctor,
  the Home network judge, and the Wi-Fi rejector. Same as `settings/master.js`, `settings/safety.js`'s
  `doctorCard()`, and `settings/network.js`. Not yet built: Appearance, Gallery, Music, About, "Ways to
  connect", and the speed/graphics test cards (those last two touch the same GPU question below, so they wait
  with it).
- **Beam** - send and receive files between this laptop and a paired phone over the hotspot: switch Beam on
  (choosing the Inbox folder in Velora's own window), send files to a phone or open the Inbox (also Velora's
  own windows), and watch, pause, resume, cancel, or clear each transfer, plus release or delete a program file
  Beam held aside. The laptop here never reads a file's bytes for Beam itself - even "send files to a phone" is
  Velora's own native file-choosing window (`kind=beam-pick`), exactly as `core/Beam*.cs` already built it for
  "an installed app"; the actual chunking and SHA-256 hashing (`core/beam.js`'s `drive()`) is the phone
  browser's own job, since a phone has no other way to read its files. Same status and action calls as
  `app/js/views/beam.js`'s laptop code paths, including its History list (GET /api/v1/beam/history, newest
  first, with "Clear history") and the link speed check (a throwaway download and upload, timed, nothing saved
  on either end - same as `core/beam.js`'s `speedCheck()`).

This round was built and tested (compiles, 31/31 of the app's own tests pass) while the owner was away from
the laptop; the live click-through parts - the real "Allow this window?" and password prompts these pages can
trigger - are intentionally left for the owner to try directly, rather than clicking through their own
security dialogs unattended.

## Open question, not decided here

Velora's web page has a whole system (`core/GpuEngine*.cs`, `app/js/core/gpu.js`) for choosing which graphics
chip draws the browser window, built around how a browser engine makes that choice. A WPF window does not pick
its graphics chip the same way at all (it goes through Windows' own "Graphics preference" settings instead).
This native app does not yet do anything about that - it is left as an open question for later, not quietly
answered here.

## What is next (not started)

A phone-pairing QR code, the rest of Settings (Appearance, Gallery, Music, About, "Ways to connect"), and
Atelier - each as its own small step, each shown working before the next one starts, the same one-item-at-a-
time way the rest of Velora has always been built.
