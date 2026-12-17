# What the vendor connection errors actually mean

The official tool (`MS967 Gaming Mouse.exe`) ships only three generic error strings in `Res\Skin\Languages\English.xml`:

| ID | English text | Where it is used |
|---|---|---|
| `*081` | **No device detected, please check the device status** | Initialization/connection failures, **and** every handshake the vendor DLL does not recognize. Literal `*081` is referenced directly by the executable (for example `FUN_0040153A`, `FUN_004155D5`, `FUN_0040270A`). Live hardware showed `*081` can occur even when the mouse is present because the firmware uses a framed handshake reply (`41 83 5A C0 08 ...`) that the installed DLL rejects. |
| `*082` | **The device is disconnected, please check the device status** | Present in the language packs for a device lost during use. The literal does not appear in the x86 executable's string table (messages may be selected dynamically), so the "lost after startup" usage is **inferred** from the text and the driver's API split. |
| `*083` | **The Device Reads And Writes Abnormally, Please Check** | Configuration read/write validation failure. Literal `*083` is referenced directly by the executable (for example `FUN_0040153A`, `FUN_0040270A`). |

The 6662 connection handler (`FUN_0041BDCE`) checks a result flag. On success it opens `device_Mouse_6662_page`; otherwise it shows the localized **"Connect Error"** message selected through a UI message table. The other device handlers (for example 6653 at `FUN_004155D5`) directly load `*081` for the same failure condition. That is why `*081` is the normal vendor message for failed startup, even when the mouse is present and readable.

## 1. The failure funnel

`SunplusIT_6662.dll` loses almost all diagnostic information before the UI sees it:

```text
InitMCUDevice_6662 (export 0x10003990)
  -> FUN_10005140
       -> FUN_10004EB0: find HID interface (VID+PID+feature len 8) and CreateFileW
            failure -> returns 0 -> E_FAIL (0x80004005) -> export wrapper returns -1
       -> FUN_100069D0: handshake command 0x0D
            SetFeature fails         -> E_FAIL (0x80004005) -> -1
            GetFeature fails         -> E_FAIL + zero buffer -> status != 0x5A -> -1
            reply[1] != 0x5A         -> E_FAIL (0x80004005) -> -1
            otherwise                -> 0 (mode 0x80/0xC0 logged, unknown mode accepted)
```

```text
ReadDeviceData_6662 (export 0x100039E0)
  -> FUN_10005200
       -> FUN_100087C0: SET_FEATURE 40 09 00 00 08 00 00 00, then 293 x GET_FEATURE
            GetFeature failures are IGNORED (buffer stays zeroed)
       -> checksum block 0 (0x000..0x0A2 vs 0x0A3)  mismatch -> E_UNEXPECTED (0x8000FFFF) -> -1
       -> checksum block 1 (0x0A4..0x0BE vs 0x0BF)  mismatch -> E_UNEXPECTED -> -1
       -> checksum block 2 (0x0C0..0x0EF vs 0x0F0)  mismatch -> E_UNEXPECTED -> -1
       -> checksum block 3 (0x0F1..0x120 vs 0x121)  mismatch -> E_UNEXPECTED -> -1
       -> all valid -> parse config, return set-feature status (0)
```

Every exported wrapper follows the same shape:

```c
result = internal_call(...);
return (result < 0) ? -1 : 0;
```

So the caller cannot distinguish "mouse not plugged in" from "handshake rejected" or "access denied".

## 2. Three hidden HRESULTs in the DLL

| HRESULT | Name | Emitted by | Real meaning |
|---|---|---|---|
| `0x80004005` | `E_FAIL` | `SetFeature` helpers (`FUN_100067B0`, `FUN_10006710`, `FUN_10006900`), `GetFeature` helper (`FUN_10006850`), failed handshake, failed open | A HID API call returned FALSE, no matching collection was found, or handshake status was not `0x5A`. |
| `0x80070006` | `E_HANDLE` | Defensive handle checks in the same helpers | Internal handle was `0` (null). Open failures in the enumeration use `INVALID_HANDLE_VALUE` (`-1`), so this is mostly an unreachable/defensive path. |
| `0x8000FFFF` | `E_UNEXPECTED` | `FUN_10005200` | One of the four configuration checksum blocks failed. This is the direct driver-level cause behind `*083`. |

## 3. Protocol-level statuses

| Condition | Driver behavior | Vendor UI equivalent | `Havit Open` scan result |
|---|---|---|---|
| No HID interface with matching VID/PID | `FUN_10004EB0` returns 0 → `E_FAIL` | `*081` | exit 2, `HAVIT-UI-081` |
| VID/PID found, but no `FeatureReportByteLength == 8` | same | `*081` | exit 3, control-shape finding |
| `CreateFileW` fails (e.g. 5 access denied) | error ignored, loop continues → `E_FAIL` | `*081` (startup) / `*082` (later) | exit 4, Win32 finding |
| Handshake `SetFeature` fails | `E_FAIL` | `*081` / `*082` | exit 5, Win32 finding |
| Handshake `GetFeature` fails | `E_FAIL`, reply buffer stays `41 00 00 00 00 00 00 00` | `*081` / `*082` | exit 6, Win32 finding |
| Reply byte 1 != `0x5A` in a legacy reply | `E_FAIL` | `*081` | exit 7, `PROTO-HANDSHAKE-NO-ACK` |
| Reply = `41 5A 80 ...` | success, logs `"Flash"` | connected | continues |
| Reply = `41 5A C0 ...` | success, logs `"I2C"` | connected | continues |
| Reply = `41 5A xx ...` (other mode) | **success**, no mode log | connected | warning, continues |
| Reply = `41 83 5A C0 08 ...` (framed, observed live) | `RX[1] = 0x83 != 0x5A` -> `E_FAIL` | `*081` even though the mouse is present and readable | continues; `PROTO-HANDSHAKE-FRAMED` info |
| Read request `SetFeature` fails | `E_FAIL` | `*083` (or `*082`) | exit 8, Win32 finding |
| Read payload `GetFeature` fails at chunk N | **ignored**, zero buffer copied; later checksum fails → `E_UNEXPECTED` | `*083` (looks like abnormal read/write, not a disconnect!) | exit 9, real Win32 code and failed chunk |
| Read completes but checksum block(s) mismatch | `E_UNEXPECTED` → `-1` | `*083` | exit 10, block-by-block stored vs calculated |
| All checksums valid | success | connected, config loaded | exit 0, full decode |

### The most important trap

The official tool will often show **`*083` "The Device Reads And Writes Abnormally"** when the actual problem is:

- a loose/unplugged USB connection (e.g. Win32 `1167 ERROR_DEVICE_NOT_CONNECTED`),
- a stalled control transfer (`31 ERROR_GEN_FAILURE` or `121 ERROR_SEM_TIMEOUT`),
- or another program interfering with feature transfers.

That happens because `FUN_100087C0` never checks the `BOOL` returned by `HidD_GetFeature`. Havit Open checks each transfer and reports the real Win32 error at the failed chunk (outcome `read-payload-failed`, exit 9 in the saved report) instead of hiding it behind a checksum message.

A second trap is a **real stored-config corruption**: the live unit returned 2048/2048 bytes with all 293 headers intact, but checksum block 0 failed. Its 16-byte product-name field at `0x6F..0x7E` had been partially overwritten (`55 53 42 20 47 61 6D 09 6E 67 00 08 6F 60 33 45` = `"USB Gam\tng"` plus garbage) while the stored checksum `0x9B` still matched the factory name `"USB Gaming Mouse"` combined with the unit's other settings. That is a genuine `*083`-class condition, not a transport error. The vendor DLL's combo-key getter also reads 4-byte records starting at `0x7B`, overlapping the last four bytes of the product-name field.

A third trap is purely self-inflicted: **never abandon a block read partway**. A read is a stream of 293 chunks; stopping early leaves the config channel answering Win32 `121 ERROR_SEM_TIMEOUT` to everything until the mouse is unplugged and replugged. Havit Open always finishes the 293-chunk loop, never retries or interrupts individual chunks, and blocks closing its window while the operation is running.

## 4. Win32 errors surfaced by Havit Open

The vendor DLL never exposes `GetLastError()`. Havit Open captures it after `CreateFileW`, `HidD_SetFeature` and `HidD_GetFeature`.

| Code | Name | Typical meaning in this context |
|---:|---|---|
| 0 | `ERROR_SUCCESS` | API returned FALSE without setting an error (rare). |
| 1 | `ERROR_INVALID_FUNCTION` | Request/report not supported by the opened collection. |
| 2 | `ERROR_FILE_NOT_FOUND` | Device path vanished (unplug, reset, sleep). |
| 3 | `ERROR_PATH_NOT_FOUND` | Stale/invalid device path. |
| 5 | `ERROR_ACCESS_DENIED` | Another program holds the interface, or the collection cannot be opened read/write (standard keyboard/mouse collections often behave this way). |
| 6 | `ERROR_INVALID_HANDLE` | Device disappeared/reset after the handle was opened. |
| 21 | `ERROR_NOT_READY` | Device still initializing or resuming. |
| 23 | `ERROR_CRC` | USB transfer/data error (cable, hub, port). |
| 31 | `ERROR_GEN_FAILURE` | General I/O failure; common on a stalled control endpoint or rejected feature report. |
| 32 | `ERROR_SHARING_VIOLATION` | Collection is exclusively in use. |
| 50 | `ERROR_NOT_SUPPORTED` | Requested feature report/operation unsupported (wrong collection/firmware). |
| 57 | `ERROR_DEVICE_REMOVED` | Device removed. |
| 87 | `ERROR_INVALID_PARAMETER` | Invalid report size/ID (protocol requires exactly 8-byte reports). |
| 121 | `ERROR_SEM_TIMEOUT` | USB transfer timed out; firmware hung/busy, or power management suspended the device. |
| 122 | `ERROR_INSUFFICIENT_BUFFER` | Report buffer smaller than the collection's feature report. |
| 1167 | `ERROR_DEVICE_NOT_CONNECTED` | Device is no longer connected (replug/sleep/reset). |
| 1168 | `ERROR_NOT_FOUND` | HID top-level collection disappeared/changed. |

## 5. Using the scan result as a decision tree

Scan the mouse in Havit Open. The UI turns the result into a plain-language status; the saved scan report (`Help & details -> Save report`) still carries the underlying outcome and exit code:

- **Exit 2 / `no-device` (`*081`)** — the target VID/PID (`1BCF:08B8` by default) is not present in present HID collections.
  - Check Device Manager for a vendor-defined collection with feature length 8 under another VID/PID. Havit Open currently targets `1BCF:08B8`.
  - Replug the mouse into a rear USB port, use a data cable, wake the mouse.
  - Close the official MS967 tool.
- **Exit 3 / `no-control-interface` (`*081`)** — the VID/PID exists but only standard mouse/keyboard collections were exposed (no 8-byte feature report). This usually means the vendor collection did not enumerate, the mouse is in a boot/standard mode, or it uses a different firmware/protocol.
- **Exit 4 / `open-failed` (`*081`, or `*082` if it used to work)** — read the Win32 code. `5` almost always means another program holds the interface or you are targeting a system keyboard/mouse collection instead of the vendor collection.
- **Exit 5/6/7 / `handshake-*` (`*081`)** — the collection opened but the mouse did not complete the 6662 handshake.
  - `41 00 00 00 00 00 00 00`: the reply stayed zeroed — usually the `GetFeature` call failed (real Win32 code is printed in the finding if `GetFeature` failed) or the device ignored command `0x0D`.
  - `41 FF FF ...`: erased/unsupported reply.
  - `41 5A 80 ...` or `41 5A C0 ...`: valid legacy reply.
  - `41 83 5A C0 08 00 00 00`: valid framed reply observed on live hardware; exit 0 if checksums pass, with info finding `PROTO-HANDSHAKE-FRAMED`. The official tool fails this handshake with `*081`.
- **Exit 8/9 (`*083` in the vendor tool)** — read request or payload transfer failed. Exit 9 is the masked-disconnect case: fix the Win32 connection error first. If you get Win32 `121 ERROR_SEM_TIMEOUT` on the next run, a previous read was interrupted: replug the mouse.
- **Exit 10 / `checksum-failed` (`*083`)** — all 293 transfers completed at the HID level, but stored and calculated checksums differ. The finding shows which block(s) differ and their stored/calculated values, and the decoded fields from the returned bytes are still shown (with a warning) for diagnosis. Save the backup and report from `Help & details`. Look for the damaged saved-name notice: if the product-name field contains control bytes or data after its NUL terminator, a partial overwrite of `0x6F..0x7E` is the likely cause of block 0's mismatch. Otherwise the raw data may be all `00`/`FF`, stale, shifted by another app's transfers, or corrupt elsewhere. If the read itself was clean, `Factory restore` backs up the current settings, writes the validated template, and verifies the read-back byte-for-byte.
- **Exit 0 / `ok`** — the mouse replied and all four checksum blocks passed. If the official app still loops on Connect Error, the framed handshake mismatch above is the likely reason.

## 6. Quick reference: what to tell the user

- "No device detected" (`*081`) means **initialization failed**, not necessarily "not plugged in": wrong/unavailable vendor HID collection, access denied, handshake failure, missing ACK, **or a framed handshake reply the installed DLL does not understand** all collapse into this one message.
- "The device is disconnected" (`*082`) means **the device vanished or stopped responding after a session existed**. It is usually a real USB/power/reset problem or a re-enumeration.
- "The Device Reads And Writes Abnormally" (`*083`) means **the 2048-byte configuration read/write failed validation**. It may be real corruption (on the live unit, an overwritten product-name field breaks block 0), but in this DLL it is also the message you get when a `GetFeature` failure was silently ignored during the read. Always check the real Win32 status and checksum details in the Havit Open scan report before blaming the firmware.
