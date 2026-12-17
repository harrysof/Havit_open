# Havit Open

**A clear, friendly companion for the Havit MS967 gaming mouse.** See what your mouse is set to, check whether its saved settings are healthy, and repair a dead-button configuration in a few clicks.

[<img src="docs/screenshots/device.png" width="820" alt="Havit Open showing a healthy Havit MS967: Everything checks out">](docs/screenshots/device.png)

Havit Open is a clean-room, open-source Windows desktop app for the Havit MS967 (SunplusIT 6662 platform, USB ID `1BCF:08B8`). It talks to the mouse's HID feature-report channel directly. It does not install drivers, load `SunplusIT_6662.dll`, or bundle any Havit files.

## What it does

- **My mouse** — scans automatically and tells you in plain language whether the mouse is healthy, needs a restore, was not found, or could not be checked. Shows polling rate, active DPI, DPI stages (with colors), lighting, and the four saved-setting checks plus the saved device name.
- **Mouse settings** — turns the saved configuration into a readable dashboard: performance, lighting mode/speed, 10-color palette, DPI stages, rapid-fire key settings, macro/patch status.
- **Factory restore** — for the dead-button problem this project was built around. It validates the factory template, asks for explicit confirmation, saves a backup of the current 2048-byte settings to `%LOCALAPPDATA%\HavitOpen\Backups`, writes the complete vendor factory template, commits/reloads it, and then re-reads the mouse and requires a **byte-for-byte match** before reporting success.
- **Help & details** — short answers to common problems, what the scan found, the raw technical findings, and buttons to save a backup (`.bin`), save a scan report (`.json`), or copy a summary for a support request.

It understands both the older legacy handshake reply (`41 5A ...`) and the newer framed reply observed on live hardware (`41 83 5A C0 08 ...`). The installed official tool only understands the legacy form, which is why it can loop on **Connect Error** on a perfectly present mouse.

## The story behind it

A Havit MS967 bought in July 2026 had all nine buttons (including the LED switch) stop working on October 5, 2026, while the sensor, wheel and lighting still worked. The official app looped on **Connect Error**, and the mouse failed the same way on two PCs and an Android phone. Havit support apologized repeatedly but, over more than six weeks, never connected the owner with an agent who could offer a repair, replacement, or refund.

The vendor driver was reverse-engineered with **OpenCode + DeepSeek V4.1 Flash 1214** (Ghidra/REA and Python), which uncovered two separate problems:

1. The live mouse uses a newer framed handshake reply that the installed `SunplusIT_6662.dll` rejects as "no device" (`*081`).
2. The mouse's stored 2048-byte configuration was damaged: the product-name field was partially overwritten and checksum block 0 failed (`*083`-class). That corrupted state left the mouse with working movement, wheel and lights but no button clicks.

Writing the complete vendor factory configuration back over HID and reloading it brought every button back immediately. Havit Open packages that recovery into a guarded, backup-first flow that non-technical users can run from a single EXE. The full evidence ledger is in [docs/RE_NOTES.md](docs/RE_NOTES.md).

## Download and run

1. Download **`HavitOpen.exe`** from the repository's **Releases** page (or build it below).
2. Double-click it. No installer and no .NET installation are required: the release EXE is self-contained for Windows 10/11 x64.
3. The app scans your mouse on launch. Close the official MS967 app if it is open and holding the HID interface.

> The EXE is not code-signed, so Windows SmartScreen may show “Windows protected your PC” the first time. Choose **More info → Run anyway**, or build the EXE yourself from the source below.

The app is offline: no telemetry, no network calls, no admin rights.

### Where the factory template comes from

Havit Open does **not** redistribute vendor files. Factory restore uses Havit's own `SPCP665x005AData_Cfg1.bin` template, which the official MS967 installation already places in `C:\Program Files (x86)\MS967 Gaming Mouse\`. Havit Open looks for it:

- next to the EXE or in a `templates\` folder beside it,
- in the standard `MS967 Gaming Mouse` folder under Program Files / Program Files (x86),
- in the install location recorded by the MS967 uninstall entry, if present.

If the template isn't found, open **Factory restore → Locate template file…** and pick `SPCP665x005AData_Cfg1.bin` from the official MS967 folder. A chosen file is accepted only if it is a 2048-byte image for `1BCF:08B8`, passes all four checksums, has a clean device name, and has valid DPI stages.

## Factory restore, step by step

[<img src="docs/screenshots/restore.png" width="820" alt="Havit Open Factory restore page showing before and after settings with the confirmation checked">](docs/screenshots/restore.png)

*Example using the original pre-repair configuration from the test unit. The Windows username in the backup path is replaced with `you`.*

1. Let the scan finish. Restore needs a **complete** read of the mouse; a read that fails only a checksum check still qualifies, so a damaged configuration can be repaired.
2. Open **Factory restore** and review **Before and after**. The factory column comes from the validated template.
3. Make sure **Factory template** says **Ready** (locate the file if it doesn't) and tick the confirmation box.
4. Select **Back up and restore**. Keep the mouse connected and keep the app open; it usually takes about five seconds.
5. Wait for **“Your mouse is back on factory settings.”** Test the buttons. If anything still feels off, unplug the mouse for 30 seconds and reconnect it.
6. Factory defaults are: 1,000 Hz polling, active 1,600 DPI, six stages `800 / 1,600 / 2,400 / 4,800 / 6,400 / 20,000`, Colorful Light with speed level 6, default colors, and device name `USB Gaming Mouse`. Custom DPI, lighting, colors and saved macros are replaced.

Safety rules built into the flow:

- Scanning only sends the handshake (`0x0D`) and read (`0x09`) commands. Nothing is changed by looking around.
- The backup is written **before** any write is sent. If the backup cannot be saved, the restore stops immediately.
- The restore button stays disabled until a valid template is loaded, a complete read exists, and the confirmation box is ticked.
- Navigation is disabled while a scan or restore is running, and the window refuses to close until the operation finishes.
- After writing, Havit Open opens a fresh connection, reads the full 2048 bytes again, and requires an exact match with the template and all four checksums valid. A mismatch is reported as a failure, never as success.
- If anything fails, the app shows the stage that failed, keeps any backup that was saved, and asks for a fresh scan before another attempt.

> **Do not unplug the mouse, switch it off, or close Havit Open while scanning or restoring.** An interrupted 293-chunk block read can wedge the configuration channel (Win32 `121 ERROR_SEM_TIMEOUT`) until the mouse is unplugged and replugged.

## More screenshots

| Mouse settings (live unit) | What the last scan found |
|---|---|
| [<img src="docs/screenshots/settings.png" width="410" alt="Mouse settings page">](docs/screenshots/settings.png) | [<img src="docs/screenshots/help.png" width="410" alt="Help and details page">](docs/screenshots/help.png) |

*Device and settings screenshots come from the Release app reading the live unit. The restore and help examples use the pre-repair configuration captured from that unit (shown through the Debug preview).*

## What the statuses mean

| Status | Meaning | What to do |
|---|---|---|
| **Everything checks out** | Handshake acknowledged, 2048 bytes read in 293 chunks, all four checksum blocks valid, saved name clean. | Nothing. If the official app still shows Connect Error, the framed-handshake note applies. |
| **Your mouse needs a fresh start** | A checksum block failed, the saved name contains unexpected bytes, or the saved DPI stage setup is out of range. | Use **Factory restore**. |
| **We couldn't find your mouse** | No present HID collection matches `1BCF:08B8`. | Connect directly with a USB cable/receiver, avoid unpowered hubs, close the official app, scan again. |
| **We couldn't finish the check** | The interface was found but could not be opened, did not finish the handshake, or the read was interrupted. | Close the official app, try another USB port, reconnect, scan again. |
| **Good to know: official MS967 app may show Connect Error** | The mouse answered with the framed reply `41 83 5A C0 08 ...`; the installed vendor DLL only accepts the legacy layout. | No action for Havit Open; this explains the official app's `*081` / Connect Error. |

The three official messages, briefly: **`*081`** = startup/connection failed (including a handshake the old DLL doesn't recognize); **`*082`** = the mouse vanished after being connected; **`*083`** = a 2048-byte settings read or write failed its validation. The scan details in **Help & details** show what really happened underneath.

## Live validation

Validated on a physical Havit MS967 (`1BCF:08B8`, "HID Gaming mouse", version `0x0100`, 5 HID interfaces, control collection `FF00:0001`):

- **Read:** handshake reply `41835AC008000000` (framed, I2C mode); all 293 chunks and 2048/2048 bytes read; repeated full reads identical.
- **Original fault and repair (December 17, 2026):** block 0 stored `0x9B`, calculated `0xDD`; product-name bytes were overwritten with control/trailing data. A single-byte repair left the buttons dead, while the complete block write (`0x07` header, 293 `0x41` chunks with `0xFF` padding, `0x0E` commit/reload) restored button operation; confirmed by the owner.
- **Havit Open v2.0:** the Release app scanned the live mouse successfully. `RestoreService` then backed up the live pre-write configuration (`SHA-256 4609B4F5…F6872`), wrote the vendor template with 4 ms chunk pacing, committed, and verified a read-back byte-for-byte identical to `SPCP665x005AData_Cfg1.bin` (`SHA-256 B4D3BCF5…876BE`), exit 0, all four checksums valid.
- **Emulator self-tests:** `17 passed, 0 failed, 0 skipped` — checksum rules, parser, product-name corruption detector, legacy + framed handshakes, simulated read/write failures with real Win32 codes, 293-chunk padded write + commit + read-back, template validation, and vendor-template decode.

Evidence and caveats: [docs/RE_NOTES.md](docs/RE_NOTES.md).

## Build from source

Requirements: Windows 10/11 and a .NET 8 (or newer) SDK with the Windows desktop components. There are **no NuGet package dependencies** and no vendor binaries in the build.

```powershell
# Build the app
dotnet build HavitOpen.slnx -c Release

# Run the protocol/emulator/parser tests (no mouse needed)
dotnet run --project tests\HavitMs967.SelfTest\HavitMs967.SelfTest.csproj -c Release

# Publish a self-contained single-file EXE into dist\HavitOpen.exe and run the tests
powershell -ExecutionPolicy Bypass -File scripts\build-release.ps1
```

The release script publishes `win-x64`, self-contained, single-file, and writes `SHA256SUMS.txt` next to the EXE in `dist/`. `dist/` is ignored by git; attach `HavitOpen.exe` to a GitHub Release rather than committing it.

Debug builds include a `--dev-preview <config.bin>` fixture switch used to preview healthy/damaged states from saved 2048-byte dumps without touching hardware. Release builds do not compile that code.

## Repository layout

```text
src/
  HavitMs967.Core/
    Hid/            SetupAPI/HID P/Invoke, enumeration, feature-report handle
    Protocol/       SunplusIT 6662 handshake, read, write/commit, checksums
    Config/         2048-byte configuration parser and field models
    Diagnostics/    Inspector, vendor error codex, diagnostic findings
    Restoration/    Factory-template locator/validator and guarded RestoreService
  HavitOpen/        WPF desktop app (views, view models, theme, assets)
tests/
  HavitMs967.SelfTest/  Dependency-free emulator and protocol test runner
docs/
  PROTOCOL.md       Wire protocol, config map, write/commit sequence, function map
  ERRORS.md         *081/*082/*083, hidden HRESULTs, Win32 codes, decision tree
  RE_NOTES.md       Evidence ledger, live validation, unknowns, screenshot notes
  screenshots/      UI captures used in this README
scripts/
  build-release.ps1 Self-contained single-file publish + self-tests
```

## Credits

- Protocol research, live repair, and the initial app were developed with **OpenCode + DeepSeek V4.1 Flash 1214**.
- Built with .NET 8 and WPF; no third-party libraries.
- Not affiliated with or endorsed by Havit. Havit and MS967 are trademarks of their respective owner. Use at your own risk; see [LICENSE](LICENSE) (MIT).
