# Velora policy (5.1): the rules the whole app follows

One place that says **what Velora always does and never does**, in plain words. Every rule has an id, the file that
**enforces** it in the code, and the test that **proves** it. `tests/core/PolicyTests.cs` reads this page: if a file named
here is gone, a test named here does not exist, an id is used twice, or a rule of the GPU policy is missing, the tests fail.
So the policy cannot quietly drift away from the code.

Before 5.1 Velora had three separate policies: the privacy policy (`docs/PRIVACY.md`, local only), the security headers
on every reply (`core/Http.cs`), and the Resource Manager's priority order (now part of this page).
They are all still in force and are gathered here, together with the new GPU policy (`core/GpuPolicy.cs`) and the
rules that were only written in the hand-over notes until now.

**How to read the tables.** "Proven by": a name is a C# test in `tests/core`; `ui:` is a browser test file in
`tests/ui`; `tool:` is a check script in `tools`; **-** means no automatic test yet (a gap, listed at the end).

## The exact numbers

Every figure the promises rest on, read from the constants the program really uses (this table is refreshed by `tools/make-policy-pdf.ps1`, and a test fails if it differs from the code).

<!-- facts:start -->
| Area | What | Exact value | Where in the code |
|---|---|---|---|
| Passwords | How a password is checked | PBKDF2-HMAC-SHA256, 600,000 rounds, a 16-byte random salt for each password; the password itself is never stored | `core/Crypto.cs` |
| Passwords | How a folder's files and keys are sealed | AES-256-CBC, then HMAC-SHA256 over the result (encrypt-then-MAC), a fresh random 16-byte IV every time; the check is made before anything is decrypted | `core/Crypto.cs` |
| Passwords | Where the settings file lives | the helper's own settings file config.dat in the SecureFolder folder under ProgramData, protected with Windows DPAPI (this machine), readable only by the helper (SYSTEM) and administrators | `core/Config.cs` |
| Passwords | A new password | at least 8 characters with letters and numbers; a folder password is never the master password | `core/Service.Kit.cs` |
| Wrong passwords | Wrong tries before a folder locks | 3, then no password works for 1 hour (and Windows locks, if you left that on) | `core/Config.cs` |
| Wrong passwords | Wrong tries at a question about Velora itself (master password or any folder's) | 3 in a row refuse Velora's own settings for 1 hour; counted apart from every folder and never locking one | `core/Service.Master.cs` |
| Doors | Velora's own window | 127.0.0.1 only, port 8765 (changeable in ports.txt); a request must carry the right Host, the same origin and Velora's own header before it can change anything | `core/Server.cs` |
| Doors | The phone-hotspot door | one address of the hotspot only, port 8766, encrypted with Velora's own certificate; at most 48 connections at once; only paired phones | `core/PhoneServer.cs` |
| Doors | The home Wi-Fi door | off until you switch it on; one address of your marked home network only, port 8767, TLS 1.3 only; at most 32 connections, 8 per address; 8 s to send a first request; 8192 bytes of header and 4096 bytes of body before it knows who you are; 8 silent closes pause an address | `core/HomeEngine.cs` |
| Doors | Pairing at home | 3 wrong pairing codes lock pairing for 5 minutes for every source; a pairing page stays open 10 minutes | `core/HomeEngine.cs` |
| Doors | A phone's device key | if a phone holds one it needs the key AND its cookie; a proof is valid 45 minutes | `core/Phone.Keys.cs` |
| Doors | Which way is open | Automatic waits 20 s before it switches, and a running Beam batch keeps going up to 2 minutes; choosing a way yourself is instant | `core/Conductor.cs` |
| Doors | A home network | trusted about 365 days without being seen; never a college, work, open or Public network | `core/HomeJudge.cs` |
| Beam | Beam transfer | parts of 8 MB, each part and the whole file checked with SHA-256; at most 2,000 files in one batch | `core/Beam.cs` |
| People info | The table about a folder's people | 10 column types, at most 40 columns and 200 choices in a list; kept inside the folder (.velora\people.txt), never sent anywhere; only this laptop changes it | `core/PeopleInfo.cs` |
| Gallery | Terra, the photo globe | Grand up to 120 photos, Compact up to 200, random; nothing is sent or kept but the size you chose | `app/js/lib/terramath.js` |
| Power | The laptop rests everything but the folders' security | below 30 % and not charging; it comes back at 33 % | `core/BatteryRest.cs` |
<!-- facts:end -->

## 0. When two rules meet (the order)

1. **Data safety** (D): no photo or file is ever lost.
2. **Security** (S): locks, passwords and sessions hold.
3. **Privacy** (P): nothing leaves this PC.
4. **The owner's own choice** (a setting he picked).
5. **Smoothness** (M): what is on screen and the music come before background work.
6. **Power** (the GPU policy, G): the battery is spared.
7. **Looks**: effects are the first thing to get lighter; **photo quality never drops** (Q1).

Example: on a low battery the effects get calmer (6 and 7), but a lock still happens at once (2) and photos are still
shown at full quality (Q1).

## D. Data safety

| Id | Rule | Enforced in | Proven by |
|---|---|---|---|
| D1 | Velora never deletes a file of yours. Removing protection gives every byte back. | `core/OneLock.cs`, `core/Holding.cs` | `Remover_NeverDeletesAUsersFile`, `OneLock_HeldItem_IsNeverDeleted`, `RemoveProtection_KeepsEveryByte` |
| D2 | A power cut at any moment of a lock or unlock never loses a file. | `core/Vault.Lock.cs` | `PowerCut_AtRandomMoments_NeverLosesAFile` |
| D3 | A wrong key never damages an encrypted folder. | `core/Vault.Crypto.cs` | `WrongKey_NeverDestroysData` |
| D4 | The gallery never changes a photo; it writes only inside its own `.velora` folder. | `core/Library.cs`, `core/MuseDoor.cs` | `GallerySession_ChangesNoPhoto_WritesOnlyInsideVelora`, `Store_WritesNowhereElse` |
| D5 | The music never reads a protected folder. | `core/Music.cs` | `Music_ProtectedFolder_NeverRead` |
| D6 | Locking and unlocking, again and again, never drifts: every byte comes back. | `core/Vault.cs`, `core/Vault.Lock.cs` | `LockUnlock_TenTimes_NoDrift`, `LockHidesEverything_UnlockRestoresEveryByte` |
| D7 | Tests and building never touch the owner's protected folder: every test runs on made-up photos under `%TEMP%`, and the test runner refuses any other path. | `tests/core/Runner.cs` | - |

## S. Security

| Id | Rule | Enforced in | Proven by |
|---|---|---|---|
| S1 | Passwords are never stored, only a salted check (PBKDF2-SHA256, 600,000 rounds); older checks are strengthened the next time the password is typed. | `core/Crypto.cs`, `core/Config.cs` | `Derive_CurrentStrength`, `Derive_DeterministicAndSalted`, `Legacy_StillOpens_AndIsStrengthened` |
| S2 | 3 wrong passwords lock the folder for 1 hour, and Windows is locked once. | `core/Config.cs`, `core/Agent.Folders.cs` | - |
| S3 | "Encrypt the files while locked": AES-256, a key protected by your password; tampered files are refused. | `core/Vault.Crypto.cs` | `EncryptedLock_FilesAreUnreadable_ThenRestoreEveryByte`, `Open_RejectsTampering`, `Open_RejectsWrongKey` |
| S4 | The approval PIN: 6-12 digits, not all the same, not a straight run. The recovery code is 128 random bits, shown once. | `core/Service.Kit.cs`, `core/Crypto.cs` | `Pin_Rules`, `RecoveryCode_Format_And_Strength` |
| S5 | The server answers this PC only (`127.0.0.1`), checks the Host header, and every change needs the same Origin plus `X-Velora`. | `core/Server.cs`, `core/Http.cs` | `WrongHost_IsRefused`, `Posts_NeedOriginAndHeader` |
| S6 | Sessions: the window's entry link works once; a browser needs a native "yes"; a browser away for 8 hours must ask again. | `core/Server.Sessions.cs` | `WindowEntry_WorksOnceAndGivesASession`, `BrowserSession_OnlyAfterANativeYes`, `BrowserSession_ExpiresAfter8HoursAway` |
| S7 | If the agent in your session stops answering, the helper locks every folder. | `core/Service.Watchdog.cs` | - |
| S8 | Locking (Lock all, the panic key) closes every open box and clears the screen at once. | `app/js/core/lock.js` | `ui:dashboard.mjs`, `ui:foundation.mjs` |
| S9 | Typing a password on a phone is off until switched on for that phone on the laptop; 3 wrong in a row pause that phone for 15 minutes; the password is never sent back or stored. | `core/Agent.PhoneOpen.cs` | `Typing_IsOffByDefault_AndOnlyTheLaptopSwitchesIt`, `Typing_ThreeWrongInARow_PausesThatPhone15Minutes`, `Typing_ThePasswordReachesTheAgentOnce_AndIsNeverSentBack` |
| S10 | Velora has an optional master password of its own, separate from every folder's. A change to Velora itself (unblocking a Wi-Fi network, protecting another folder, the panic key and auto-lock, changing or removing it) needs the master password OR the Open password of any one protected folder. It never opens a folder, and a folder password is never it. Wrong tries here are counted apart and never lock a folder. It is offered once at first start ("Not now" is allowed) and typed only in Velora's own windows. | `core/Service.Master.cs`, `core/Config.cs`, `core/AppAuth.cs` | `MasterPassword_IsKeptAsACheckOnly_AndSurvivesSaveAndLoad`, `MasterPassword_AppLevelWrongTries_AreSeparate`, `MasterPassword_NoPlaceAsksForTheFirstFoldersPassword_Any_More`, `MasterPassword_PagePasswordsAreTypedOnlyInVeloraWindows`, `MasterPassword_IsSeparate_EitherPasswordAuthorises_NeverOpensAFolder`, `MasterPassword_WrongTries_AreCountedAlone_NeverLockAFolder` |
| S11 | Every door listens on one named address only - this PC's own loopback for Velora's window, exactly one hotspot address for phones, exactly one marked home address for the home door - never on all addresses; every request is checked for the right Host and, before it can change anything, the same origin and Velora's own header; and no part of Velora opens a connection out to the internet. | `core/Server.cs`, `core/PhoneServer.cs`, `core/HomeEngine.cs`, `core/MuseDoor.cs` | `PolicyFacts_EveryListenerBindsOneNamedAddress_AndChecksHostAndOrigin` |

## P. Privacy: local only (details in `docs/PRIVACY.md`)

| Id | Rule | Enforced in | Proven by |
|---|---|---|---|
| P1 | Nothing leaves this PC, except straight to your own paired phone over your hotspot. The engine has no code that connects out. | `core/Http.cs`, `core/Server.cs` | `Engine_MakesNoOutgoingConnections` |
| P2 | Every reply tells the browser: this server only, no embedding, no referrer, no caching. One function writes every reply. | `core/Http.cs` | `EveryReply_TellsTheBrowser_SelfOnly` |
| P3 | The app loads nothing from anywhere else: no outside fonts, icons or scripts; every request is to Velora. | `app/index.html`, `app/js/core/api.js` | `WebApp_HasNoOutsideAddress`, `Fetches_AreSameOriginOnly` |
| P4 | Velora's window: private profile, no extensions, no Microsoft sign-in, no SmartScreen, crash reports stay here; anything not Velora is refused before it leaves. | `core/AppWindow.cs` | `Window_BackgroundServicesOff`, `FallbackWindow_HasNoExtensions` |
| P5 | A college or office network is never used, under any name. | `core/NetGuard.cs` | `CollegeNetwork_IsNeverUsed` |
| P6 | Phone page titles are always "Velora" and addresses carry codes, never a person's name. | `app/js/core/router.js` | `PhoneTitle_AndAddresses_CarryNoNames` |
| P7 | The moment Velora leaves the screen, every photo is blurred (the privacy veil). | `app/js/core/lifecycle.js` | `ui:gallery.mjs`, `ui:phone.mjs` |
| P8 | The music is made on the device: no file, no download, no streaming. Songs are sent by number, never by path. | `core/Music.cs` | `Music_IdsOnly_NeverAPath` |
| P9 | A network you block in Settings (the Wi-Fi rejector) gets no phone door and nothing is sent on it; only a password typed on this PC unblocks it. | `core/Rejector.cs` | `StrongBlock_NoDoorAndNoLiveConnectionOnARefusedNetwork` |
| P10 | People info - the table of birthdays, debut dates, born places and other details you write about the people of a folder (Settings > People info) - is kept inside that folder (its hidden .velora folder), never next to Velora's settings and never sent anywhere; only this laptop can change it (a phone can only read it); and a person the gallery does not show (a folder or subfolder you left out) is neither listed nor sent. | `core/PeopleInfo.cs`, `core/MuseDoor.People.cs`, `core/Library.People.cs` | `PeopleInfo_AllLaptopOnly_NothingIsSent_AndNoNameIsHardCoded`, `PeopleInfo_APersonTheGalleryStopsShowing_IsNotListedNorSent_ButComesBack`, `PeopleInfo_LivesOnlyInTheFoldersVeloraFolder_AndASecondCopyOnDiskIsTheSame` |
| P11 | No person's name is kept in the browser's own storage: what a page remembers uses codes, and an old list of birthdays kept there by an earlier Velora is emptied as soon as its birthdays are in the folder's People info. | `app/js/gallery/birthday.js`, `app/js/gallery/people.js` | `PolicyFacts_NoPersonNameInBrowserStorage`, `ui:settings.mjs` |

## Q. Photo quality and what is shown where

| Id | Rule | Enforced in | Proven by |
|---|---|---|---|
| Q1 | The viewer always gets the original file, byte for byte. Saving power or battery makes effects lighter, never photos worse. | `core/MuseDoor.Http.cs`, `app/js/core/resources.js` | `MountedGallery_ServesOriginalsByteForByte_AndStopsWhenLocked`, `ui:foundation.mjs` |
| Q2 | Contact Sheet photos appear only in the Muses section; every new feature leaves them out. | `app/js/core/images.js`, `app/js/gallery/book.js` | `ui:gallery.mjs` |
| Q3 | HEIC and TIFF photos are shown at full resolution. | `core/MuseDoor.Images.cs` | `Tiff_IsShownAtFullResolution` |
| Q4 | Only pictures come into the gallery, and only from folders and subfolders you chose (asked when a folder is protected; Settings > Gallery folders, PC only). Leaving one out never moves, changes or unlocks it; the choice is stored encrypted, as codes, never names. | `core/GalleryChoice.cs`, `core/MuseDoor.Library.cs`, `core/Server.cs` | `GalleryChoice_ScanLeavesOutUntickedSubfolder`, `GalleryChoice_FileIsEncrypted_NoNames`, `GalleryChoice_ServerRoute` |

## M. Smoothness and resources (the Resource Manager)

| Id | Rule | Enforced in | Proven by |
|---|---|---|---|
| M1 | The priority order: security and locking, then what you are doing, what is on screen, the music, what is next, background upkeep, warm-up last. Photos on screen come before the next few, which come before later ones. | `app/js/core/images.js`, `app/js/core/tasks.js` | `ui:images.mjs` |
| M2 | Effects (full, lite, calm) follow MEASURED frame times: down after about 3 s of slow frames, up only after about 10 s of smooth ones, so they never flicker. The Motion setting and the system's "reduce motion" give calm. | `app/js/core/resources.js` | `ui:foundation.mjs` |
| M3 | A page that is not on screen pauses its loops, prefetch and warm-up. | `app/js/core/resources.js`, `app/js/core/lifecycle.js` | `ui:foundation.mjs` |
| M4 | The PC's own work (photo copies, memory cache) follows its cores and memory, not its name. | `core/Machine.cs` | `Machine_WorkersFollowCoresAndMemory`, `Machine_CacheFollowsMemory` |
| M5 | Opening a very big folder never blocks anything else. | `core/Server.cs` | `BigOpen_DoesNotBlockOtherRequests` |
| M6 | On a phone: battery at 20 % or less and not charging, or Data Saver on, gives calm effects (Phone Assist, can be switched off). | `app/js/core/phone-assist.js` | `ui:foundation.mjs` |

## G. Graphics chip and power (the GPU policy: `core/GpuPolicy.cs`)

**6.3.1 (10 Dec 2026):** after a blue screen in the NVIDIA driver at the moment the power dropped, Velora no longer switches the chip when the
power changes (rule G9). Rules R6-R8 and G1-G4 below describe the old power switching; they are kept in the code and tested, but switched off
(`GpuEngine.PowerSwitching = false`).

The GPU support engine (`core/GpuEngine.cs`, `core/GpuEngine.Chips.cs`, page side `app/js/core/gpu.js`) follows these
rules. Their ids are the ones Settings shows (This window > Graphics > More about graphics).

| Id | Rule | Enforced in | Proven by |
|---|---|---|---|
| R1 | You chose "No graphics chip": the CPU draws. | `core/GpuEngine.Chips.cs` | `Graphics_OwnersChoice` |
| R2 | Windows could not list the chips: Windows decides (the CPU, if the installer found none). | `core/GpuEngine.Chips.cs` | `Graphics_OwnersChoice` |
| R3 | You chose "Let Windows decide": Windows' own graphics settings choose. | `core/GpuEngine.Chips.cs` | `Graphics_OwnersChoice` |
| R4 | A chip whose graphics part crashes twice in 10 minutes is set aside until Velora restarts (choosing it by name gives it one more try). | `core/GpuEngine.cs`, `core/AppWindow.cs` | `GpuPolicy_CrashedChipIsSetAside` |
| R5 | A desktop PC has no battery: no power rules. | `core/GpuEngine.Chips.cs` | `Graphics_ChargingRule` |
| R6 | A laptop uses a separate card only on mains power: plugged in, the battery NOT draining (charging, full, or held by a battery-care limit), and Windows not saving energy. | `core/GpuEngine.Chips.cs` | `GpuPolicy_MainsMeansNotDraining`, `Graphics_ChargingRule` |
| R7 | On battery, with a charger too weak to keep up, or with Energy saver: the built-in chip. | `core/GpuEngine.Chips.cs` | `GpuPolicy_MainsMeansNotDraining`, `Graphics_ChargingRule` |
| R8 | A laptop whose only chip is a separate card keeps it on battery too (better than the CPU). | `core/GpuEngine.Chips.cs` | `GpuPolicy_CrashedChipIsSetAside` |
| R9 | A built-in chip may always draw (it uses little power). | `core/GpuEngine.Chips.cs` | `GpuPolicy_MainsMeansNotDraining` |
| G1 | Power gone: the move to the built-in chip waits 4 s (a loose cable is not a switch). | `core/GpuPolicy.cs` | `GpuPolicy_PullTheChargerOut`, `GpuPolicy_LooseCableIsNotASwitch` |
| G2 | Power back: the move to the card waits until mains power has been steady for 20 s. | `core/GpuPolicy.cs` | `GpuPolicy_PlugBackInWaitsForSteadyPower` |
| G3 | At least 45 s between two moves up to the card. | `core/GpuPolicy.cs` | `GpuPolicy_CooldownBetweenSwitchesUp` |
| G4 | Flicker guard: after 3 switches in 10 minutes, the card waits until the power has been steady for 10 minutes. | `core/GpuPolicy.cs` | `GpuPolicy_FlickerGuard` |
| G5 | Your own choice, a chip removed (dock, external card, Remote Desktop) or a crashed chip: at once. | `core/GpuPolicy.cs`, `core/GpuEngine.cs` | `GpuPolicy_ImmediateCases` |
| G6 | If Windows cannot read the battery for a moment (after sleep, on a dock), Velora keeps the last good reading - a laptop never turns into a desktop PC. | `core/GpuEngine.Chips.cs` | `GpuPolicy_UnknownReadingKeepsTheLaptopOnBattery` |
| G7 | While Windows sleeps, wakes up (8 s) or is locked, no switch is made; the window never restarts behind a lock screen. | `core/GpuEngine.cs` | `GpuPolicy_NoSwitchWhileSettling` |
| G8 | A switch to a stronger chip never restarts the window while you are working: it waits until the page has been quiet for 30 s with no music, slideshow or open photo; a switch to save the battery waits for 3 s of quiet. | `core/AppWindow.cs`, `app/js/core/gpu.js` | - |
| E1 | A laptop on battery at 20 % or less gets lighter effects, at 10 % calm. | `core/GpuPolicy.cs`, `app/js/core/gpu.js` | `GpuPolicy_LowBatteryEffects` |
| G9 | 6.3.1: the chip is chosen once when the window opens; a change of power (charger out or in, Energy saver, sleep) never switches it while Velora runs, and Velora does not watch the battery or list the chips in the background. Rules R6-R8 and G1-G4 stay in the code but are switched off. | `core/GpuEngine.cs` | `Gpu_NoSwitchingOnPowerChanges` |
| N1 | Windows' settings are never changed, and nothing about the chips is sent anywhere. | `core/GpuEngine.Chips.cs` | `Window_BackgroundServicesOff` |
| W1 | A plugged-in battery that keeps going down counts as "draining" only after 15 s, and stops counting only after 60 s without (no flicker). | `core/GpuEngine.Chips.cs` | `GpuPolicy_WeakChargerIsSteady` |
| W2 | A switch of chip waits while photos are being saved or added, and while a box is open (up to a minute); the window comes back on the same page. | `app/js/core/gpu.js`, `core/AppWindow.cs` | - |

## B. Battery rest (laptops: `core/BatteryRest.cs`, `core/Agent.Rest.cs`)

Always on: it is part of the app, not a setting. A desktop PC has no battery and is never affected.

| Id | Rule | Enforced in | Proven by |
|---|---|---|---|
| B1 | A laptop below 30 % that is not charging rests: the window, the app server, the gallery, the music and the phone door close. The folders' security (the SYSTEM helper, locks, guards, auto-lock, panic key) never rests. | `core/BatteryRest.cs`, `core/Agent.Rest.cs` | `BatteryRest_RestsBelow30NotCharging` |
| B2 | Charging = never rests, whatever the level. | `core/BatteryRest.cs` | `BatteryRest_ChargingNeverRests` |
| B3 | A desktop PC (no battery), or a battery Windows cannot read, never rests. | `core/BatteryRest.cs` | `BatteryRest_DesktopAndUnknownNeverRest` |
| B4 | A warning comes first: Velora rests 60 s later; plugging in during the warning cancels it. | `core/BatteryRest.cs`, `core/Agent.Rest.cs` | `BatteryRest_WarnsThenRests_PlugInCancels` |
| B5 | Before resting, every open folder is locked. | `core/Agent.Rest.cs` | `BatteryRest_LocksFirstAndKeepsPhones` |
| B6 | Paired phones, their keys and the certificate are kept: only the phone door closes, and it opens again by itself. | `core/Agent.Rest.cs`, `core/Agent.Phone.cs` | `BatteryRest_LocksFirstAndKeepsPhones` |
| B7 | Charging steadily for 10 s (or the battery at 33 %) brings everything back by itself; a 29/30 % wobble never flips it. | `core/BatteryRest.cs` | `BatteryRest_WakeNeeds10sChargingOr33`, `BatteryRest_WobbleAt29And30NeverFlips` |
| B8 | Always on: no setting turns battery rest off; Settings only shows it. | `core/Agent.Helper.cs`, `app/js/views/settings/topics.js` | `BatteryRest_CannotBeSwitchedOff` |
| B9 | Recovery: every step is checked and retried until it holds (2, 5, 15, 30, then every 60 s, never giving up), a hung part is left behind after 20 s, the state is written down so a crash or restart finishes the job, and unknown readings never close or flip Velora. | `core/BatteryRest.cs`, `core/Agent.Rest.cs` | `BatteryRest_RetriesUntilItHolds`, `BatteryRest_CrashWhileRestingRestsAgain`, `BatteryRest_BadReadingsNeverCloseOrFlip` |

## H. The phone door

| Id | Rule | Enforced in | Proven by |
|---|---|---|---|
| H1 | The phone door listens only on networks marked Private (your hotspot), for paired phones only, at most 48 connections at once. | `core/PhoneServer.cs`, `core/NetProfiles.cs` | `NetPrivate_Refuses_Everything_Else`, `NetPrivate_RefusesWhatIsNotAConnectedPublicNetwork` |
| H2 | One-scan reconnect: a new laptop address is flagged until a phone reaches it; a removed phone forgets its addresses. | `core/Agent.Phone.cs` | `Reconnect_NewAddress_IsFlagged_UntilAPhoneReachesIt_AndItIsRemembered`, `Reconnect_RemovedPhone_ForgetsItsAddresses` |
| H3 | The ports stay as they are through an update, so paired phones keep working. | `core/Ports.cs`, `scripts/update.ps1` | `Ports_ScriptsKeepAndChoose` |
| H4 | An iPhone gets the same limited certificate as an Android phone, as a profile with one certificate payload (or the plain file): never a private key, never a VPN, proxy, Wi-Fi or restriction. | `core/Phone.cs`, `core/PhoneCerts.cs`, `core/MuseDoor.Phone.cs` | `IPhone_Profile_IsOnlyTheCertificate_AndNothingElse` |
| H5 | Velora never changes an iPhone's own security settings: the owner installs and trusts the certificate by Apple's own steps, and can remove it at any time. | `app/js/core/install.js`, `IPHONE.md` | - |
| H6 | One phone engine for every phone: Android, iPhone and any other phone share the same pairing, door, gallery and Beam; only the certificate wrapper and the set-up steps differ, each in one place. | `core/PhoneCerts.cs`, `app/js/core/platform.js` | `PhoneCerts_EveryKindOfPhoneHasItsOffer_AndAndroidIsUnchanged`, `Engine_AndroidAndIPhone_TogetherAndAtTheSameTime`, `Engine_TwoNetworks_EachPhoneIsPairedOnItsOwn`, `Engine_EachDoorHasItsOwnCertificate_FromTheSameAuthority`, `ui:tools.mjs` |
| H7 | A phone can hold a device key that never leaves it (not extractable): it then needs the key AND its cookie, so a copied cookie alone opens nothing, and a lost key is replaced only with your Yes on this PC. | `core/Phone.Keys.cs`, `app/js/core/devicekey.js` | `PairingWithAKey_CookieAloneIsNotEnough_ProofOpensTheDoor`, `ReplacingAKey_NeedsTheOwnersYes_AndTheOldKeyDies` |
| H8 | The home-network judge only judges: it reads what Windows knows about a network, never calls a work, school, college, open, sign-in, Public, very big or blocked network home, remembers a home network on this PC only (about a year) after your Yes in a Velora window on this PC, asks again when the router really looks different, and opens nothing and sends nothing. | `core/HomeJudge.cs`, `core/Agent.Home.cs`, `core/Server.Home.cs` | `Refusals_NoQuestionIsOffered`, `Rejector_AlwaysBeatsMarking_InstallerWordsOwnerListAndEdu`, `Fingerprint_TwoOfThree_DecidesIfItIsTheSameNetwork`, `YearOfTrust_RenewedBySeeingItAgain_AskedAgainAfterwards`, `TheJudgeOnlyJudges_NoDoorIsOpened_ByMarkingOrLooking`, `ActivityLog_NeverHoldsANetworkNameOrAHardwareAddress` |
| H9 | The home Wi-Fi way is off until you switch it on, then it opens ONE encrypted door (TLS 1.3 only, its own port) on your marked home network only, never on a blocked, college, work, open or unmarked network, answers nothing at all (not a page, not a word) to anyone who is not a paired phone or holds the open pairing code, is limited in connections and speed of asking, uses a Windows Firewall rule for this program, this port and this home range only while it is open, never touches the router or other devices, sends no broadcast and no UDP, sends nothing when idle, and its Wi-Fi test is started only by you and measured by your own phone. | `core/HomeEngine.cs`, `core/HomeDoor.cs`, `core/HomeFirewall.cs`, `core/HomeCheck.cs`, `core/Server.HomeDoor.cs`, `core/Agent.HomeDoor.cs`, `core/Phone.Home.cs` | `HomeAppears_DoorOpensOnTheHomeAddressOnly_OwnPort`, `NotMarked_Router_New_Refused_Blocked_NoListener`, `SwitchOff_IsTheDefault_NothingListens_WhateverTheJudgeSays`, `Tls13Only_OlderIsRefused_OrTheDoorStaysClosedAndSaysWhy`, `AStranger_GetsZeroBytes_NoPage_NoHeader_NoName`, `WrongPairingCodes_LockPairingForEverySource_AndTheOwnerIsToldOnTheLaptop`, `Caps_Timeouts_AndSmallRequests`, `NoUdp_NoMulticast_NoScan_NoOutgoing_ZeroBytesWhenIdle`, `FirewallRule_ThisProgram_ThisPort_ThisRange_PrivateOnly`, `SelfTest_OnlyOnTheOwnersButton_ThePhoneMeasures_AFewMegabytes`, `HostileClient_OddHeaders_Floods_ReplayedProof_StolenCookie` |
| H10 | The phone's code scanner uses the camera only to read a code: there is no capture button, no picture or video is saved, shown back or sent, the camera light is on only while its box is open and it goes off when a code is read, when you close it, when the page leaves the screen and after one minute, and it opens only a Velora pairing link (https, a private address, Velora's own path) after showing you the address; any other code is ignored with "This is not a Velora code". | `app/js/core/scanner.js`, `app/js/lib/qrread.js`, `app/js/lib/veloralink.js`, `app/js/core/places.js`, `app/js/views/connect.js` | `Scanner_TheCameraOnlyReadsCodes_NothingIsSavedShownBackOrSent`, `Scanner_OnlyAVeloraLinkIsOpened_AfterTheAddressWasShown`, `PhoneConnectScreen_PlacesStayOnThePhone_AndTriesAreSlowAndPolite`, `ui:tools.mjs` |

## F. Beam (file transfer between your laptop and your paired phones: `core/Beam*.cs`, `core/Agent.Beam.cs`, `app/js/core/beam.js`)

Beam is a main section of Velora (side bar and phone tabs), separate from the vault and the gallery. Files travel only over your own
hotspot, only to or from your paired phones, and nothing is stored anywhere but the Inbox you chose.

| Id | Rule | Enforced in | Proven by |
|---|---|---|---|
| F1 | Beam is off until you switch it on in Settings > Beam and choose an Inbox; while it is off phones are refused and you are not even asked. | `core/Beam.cs`, `core/Beam.Http.cs` | `Switch_OffByDefault_NeedsAnInbox_AndOffMeansOff`, `Http_OffUnpairedAndForbidden` |
| F2 | The receiving device always says yes: the laptop asks you once per batch, in its own window, before it takes anything from a phone, and a phone must tap Accept before the laptop sends it a file. | `core/Beam.Http.cs`, `core/Beam.Send.cs` | `Http_UploadEndToEnd_ThenGalleryPausedWhileRunning`, `Offer_AcceptedByOnePhoneOnly_AndAFileThatChangedIsRefused` |
| F3 | Only your paired phones can use Beam; settings and the Inbox can be changed only from the laptop itself. | `core/Beam.Http.cs` | `Http_LaptopSettings_OnlyFromTheLaptop_WithItsSession`, `Http_OffUnpairedAndForbidden` |
| F4 | Every 8 MB part and the whole file are checked (SHA-256) before a file gets its real name; a damaged part is thrown away and sent again; a file is never overwritten (name (2)). | `core/Beam.Receive.cs`, `core/Beam.Store.cs` | `Receive_WholeFile_CheckedThenRenamed`, `Receive_DamagedChunk_IsThrownAway`, `NameClash_NeverOverwrites_AndAgainIsOffered` |
| F5 | A cut hotspot, sleep, restart or power cut continues from the last good byte; cancelling deletes the leftovers. | `core/Beam.Receive.cs`, `core/Beam.Store.cs` | `Receive_HotspotCut_KeepsWhatWasStored_AndResumes`, `Restart_PowerCut_TheTransferContinuesFromTheStateFile`, `Cancel_RemovesTheLeftovers_AndStopsChunks` |
| F6 | The Inbox is never a protected, Windows or network folder, and protected files and folders are never sent. | `core/Beam.cs`, `core/Beam.Send.cs` | `Inbox_NeverAProtectedOrSystemFolder`, `Offer_ProtectedFilesAndFoldersAreNeverSent` |
| F7 | Programs and scripts that arrive are held aside until you press Release (twice); names are cleaned (no path tricks, no Windows device names). | `core/Beam.Names.cs`, `core/Beam.Receive.cs` | `Programs_AreHeldAside_UntilTheOwnerSaysOk`, `Names_PathTricksAndLookAlikes` |
| F8 | While a transfer runs the phone gallery waits and a Pause transfer button, on the laptop and the phone, frees it at once. | `core/Beam.Http.cs`, `app/js/core/beam-banner.js` | `Pause_StopsChunks_AndFreesTheGallery_ResumeContinues` |
| F9 | The activity log keeps counts only, never a file name; the list of names stays on the laptop and can be cleared. | `core/Beam.cs`, `core/Agent.Beam.cs` | `Doctor_HistoryAndActivityNoteNeverHoldFileNames` |
| F10 | 6.5: files dropped on the Beam page are handed over only by Velora's own window (the real paths of the dropped files, never words from a page) and go through exactly the checks of Choose files: protected folders and folders are refused, and the phone still has to tap Accept. | `core/AppWindow.cs`, `core/Agent.Beam.cs`, `core/Beam.Send.cs` | `Offer_ProtectedFilesAndFoldersAreNeverSent`, `Offer_AcceptedByOnePhoneOnly_AndAFileThatChangedIsRefused` |

## L. My songs (your own songs folders and the song analyser: `core/Music.cs`, `core/Agent.Music.cs`, `app/js/sound/analyser.js`)

The folders are chosen on the PC only. Velora reads your songs to play them and to find their beat; it never changes them.

| Id | Rule | Enforced in | Proven by |
|---|---|---|---|
| L1 | Only this PC chooses, adds or takes off a songs folder, in a Velora window; a phone can read what the analyser found, never change a folder or save a result. | `core/Server.Api.cs`, `core/Agent.Music.cs` | `Music_Server_FoldersAndAnalysis_PhoneReadsOnly` |
| L2 | A protected folder, a Windows folder or a network folder is refused as a songs folder, and music never reads inside a protected folder. | `core/Music.cs` | `Music_AddAndRemoveFolders_SafeAndKeepsTheFile`, `Music_ProtectedFolder_NeverRead` |
| L3 | Songs are reached by a private number, never by a path; only audio files of the chosen folders (two levels down, links skipped) are listed. | `core/Music.cs` | `Music_IdsOnly_NeverAPath`, `Music_ListsOnlySongs_WithArtistAndTitle` |
| L4 | Velora only reads your songs: it never copies, changes or deletes one. Taking a folder off only edits the list of folders. | `core/Music.cs`, `core/Agent.Music.cs` | `Music_AddAndRemoveFolders_SafeAndKeepsTheFile` |
| L5 | The song analyser keeps a few plain numbers per song (tempo, beats, key, feel), only for songs on the list, with the size written by the laptop; a song that changes is listened to again and a song that is gone takes its numbers with it. | `core/Music.cs`, `app/js/sound/analyser.js` | `Music_Analysis_OnlyForKnownSongs_PlainNumbersOnly` |

## U. Installing, updating and publishing

| Id | Rule | Enforced in | Proven by |
|---|---|---|---|
| U1 | Nothing is installed, updated or reinstalled unless the owner types "update"; each "update" covers one install. | `scripts/update.ps1` | - |
| U2 | Every update backs up the installed Velora first, checks the backup file by file (SHA-256), keeps the paired phones and the certificate, and puts the backup back if anything fails. | `scripts/update.ps1`, `scripts/rollback.ps1` | `tool:test-update.ps1` |
| U3 | The code goes to GitHub only when the owner says so, and only for a major version (5 to 6), asked first. Never photos, keys or private lists. | `.gitignore` | - |
| U4 | An update never loses a setting: a settings file written by an older Velora loads unchanged, a settings file with no master password is exactly the older format (so a rollback reads it), and everything new is added beside the old, never instead of it. | `core/Config.cs`, `core/Phone.cs`, `core/Ports.cs`, `app/sw.js` | `Upgrade_ASettingsFileFromBefore7_LoadsUnchanged_AndStaysTheSameFile`, `Upgrade_AFolderPreparedByAnOlderVelora_StartsWithPlainDefaults_AndKeepsItsMarks`, `Upgrade_PairedPhones_KeepTheirOldListShape`, `Upgrade_TheBrowserSide_KeepsOlderChoices`, `ui:tools.mjs`, `ui:settings.mjs` |

## T. How Velora is built and tested

| Id | Rule | Enforced in | Proven by |
|---|---|---|---|
| T1 | Only the tests for what changed are run (owner rule); the browser test runner takes a pattern. | `tests/ui/run.mjs`, `tools/test-core.ps1` | - |
| T2 | Browser tests run muted, and every headless Edge is closed afterwards; never two browser test runs at once. | `tests/ui/cdp.mjs` | - |
| T3 | Anything deleted while building goes to the Recycle Bin, after asking. | `docs/DEV.md` | - |
| T4 | This policy and the code agree (every file and test named here exists; the GPU policy is complete here). | `tests/core/PolicyTests.cs` | `Policy_MatchesTheCode` |

## Gaps (rules with no automatic test yet)

D7 (the runner's own refusal), S2 (the 1-hour lock-out), S7 (the watchdog), W2 (a switch waits for saving), U1, U3, T1-T3
(owner rules about how work is done). They are enforced in the files named, but only checked by hand. Adding a test for
any of them means writing its name in the table instead of **-**.

## Changing this policy

Add or change a row here **and** the code it names, in the same change. Then run `.\tools\test-core.ps1 -Filter Policy`.
Then make the policy PDF again (Settings > Policy > Download PDF): `.\tools\make-policy-pdf.ps1` - `Policy_PdfIsUpToDate` fails until you do.
A rule of the GPU policy is added in `core/GpuPolicy.cs` (its `Rules` list, which Settings shows) and here.
