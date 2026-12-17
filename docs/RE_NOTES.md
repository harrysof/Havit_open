# Reverse-engineering notes and evidence ledger

Date: 2026-12-17
Target installation: `C:\Program Files (x86)\MS967 Gaming Mouse\`
Project: **Havit Open** (GUI companion, v2.0.0). Scanning is read-only; the only write path is the guarded Factory restore.

## 1. Artifacts examined

| Artifact | SHA-256 |
|---|---|
| `SunplusIT_6662.dll` | `79DE693A58FC7E6A5053FBDCF62DF6C1460E6F6A3760F665AE36DACFC567D878` |
| `MS967 Gaming Mouse.exe` | `BBBC58D125EBEBFBF47C51A9AD699CAE3F96DB872CE9C855051EA0631753AA59` |
| `SPCP665x005AData_Cfg1.bin` | `B4D3BCF5E2C1AFE203D03748F40C6D06D3B1961EA39A4CC583F37DDA195876BE` |
| `Res\Skin\XML\main_frame.xml` | `92242072CC2F1710CC6EF4D126CFE3EA39F3B64BF9DC836A1564A67B779E7562` |
| `Res\Skin\XML\MousePage_6662.xml` | `3D787FE49888F9408A33DF9366FDD360E823538E75EF26FFB0F831DD16AD0B76` |
| `Res\Skin\Languages\English.xml` | `D1A6BFE0C0D37B60E8EE341CFC629EE283B500080F75AED91B4F198FD1AC47AD` |

No vendor file was modified or executed. The vendor files are read-only oracles; Havit Open neither loads `SunplusIT_6662.dll` nor bundles any vendor file. Static analysis was performed with:

- REA 6.4.0 CLI (`rea function ... --snapshot ...`) driving Ghidra 12.1.4 headless after installing the engine into the session's temp tools directory.
- Python `pefile` + `capstone` for export/import tables, disassembly and cross-checks.
- The vendor's language and XML resources for UI names and option tables.
- The installed 2048-byte template configuration as an oracle for field offsets and checksums.

## 2. Evidence ledger (REA/Ghidra 12.1.4, `confidence: observed`)

Selected Evidence IDs from `rea function` on `SunplusIT_6662.dll` and `MS967 Gaming Mouse.exe`:

| Function | Address | Role | Evidence ID |
|---|---:|---|---|
| `FUN_10004EB0` | `0x10004EB0` | HID enumeration/open/filter (`FeatureReportByteLength == 8`, VID/PID match) | `ev_f1a7563d0d1cdaed2e3901da5b2112ee5299563483269dd84493dde8b77bbcb8` |
| `FUN_10005140` | `0x10005140` | `InitMCUDevice` core | `ev_5f6fb675f76eb2464f99ad188fea990d66ae6bb5175edb14e9aaca181f9462d1` |
| `FUN_10005200` | `0x10005200` | `ReadDeviceData` core: 2048-byte read, checksums, parsing | `ev_6d5790a3807134049e5ae3ecb282a77406fa6328d2ac4fc5bbd132bc8f0cfc27` |
| `FUN_10006710` | `0x10006710` | Feature SET helper (`0x40` report) | `ev_4b3bd51526c3aa1558aead59a3bf60fa7ea6596af8ba594cd877e81dbb6728ea` |
| `FUN_100067B0` | `0x100067B0` | Feature SET helper (`0x40`, `40 cmd p1..p5 00`) | `ev_c315091ff9907f1bf4b6f90960f373535848db2370678346759d65dfa5e00ae5` |
| `FUN_10006850` | `0x10006850` | Feature GET helper (`0x41`) | `ev_4b51fa1f2bd7aa6cd29edd22d49e2d36d50ac69a26a07abb569d9add70a5f753` |
| `FUN_10006900` | `0x10006900` | Feature SET helper (`0x41` data chunks) | `ev_b9dbaaff64ea0a25ccb1729a1a29209be7a8383444735444b00e355604374a26` |
| `FUN_100069D0` | `0x100069D0` | Handshake `0x0D`, status `0x5A`, mode `0x80`/`0xC0` | `ev_7e9705c4aa635c163a9b55555f464cac8e19cfc196d656247f9b05a8aa76a58d` |
| `FUN_100087C0` | `0x100087C0` | Read memory block (command `0x09`, 7-byte chunks) | `ev_b78aa72d65a3793a512e916566c8ce1b0c34ef26e20ac8c4e72f4452531cde38` |
| `FUN_10008930` | `0x10008930` | Write memory block (command `0x07`, 7-byte chunks) | `ev_1082873eb2bf0939ca8479ad75e89ac95c37a701eb7f4bc1357185aada361377` |
| `FUN_10008C50` | `0x10008C50` | 3-/4-byte block write (command `0x05`) | `ev_23e1c8fbfe0b9c2e797683391cd6b68121ba5f0972393a121183feafdb335dc4` |
| `FUN_100063C0` | `0x100063C0` | Checksum (`sum XOR 0x5A`) | `ev_cc62ae239f3e2eba48fab19166dfc9a745501050211512272abdde36736c6d09` |
| `FUN_10007570` | `0x10007570` | Product string getter (16 bytes from `+0x13E0`) | `ev_28e4d1d94f5c2e9e2a623c10f78360e0e80da648b4f1848f1fe8c482eb6c0e80` |
| `FUN_100075C0` | `0x100075C0` | Product string setter | `ev_7f7bd2202316ee013c18c2feb4527eeb41763d5e9c401594f8b88bd83a7db08d` |
| `FUN_10007BA0` | `0x10007BA0` | LED mode getter (special `0x2A == 0xFE` handling) | `ev_0d6f224f213416919ede949a7763145f9064a64c7db6be82d2b74c7067b23df3` |
| `FUN_10007B20` | `0x10007B20` | LED mode setter (preserves high nibble of `0xA5`) | `ev_8e1bbb0b49a78e611fbe025aaefb528bbc8d559400d677414e5d6a93ac55da38` |
| `FUN_10007280` | `0x10007280` | User color getter (`config[0x39 + 3*(i-1)]`) | `ev_3540a1f021333e9d97f6f6a68d9c0eabdd4fe71c99358c76cf5e825ed244ddfe` |
| `FUN_10007510` | `0x10007510` | DPI color getter (`config[0x57 + 3*i]`) | `ev_e5db29579c2ca5403eb3504e00eacfe5bcab04f2e917fdd990a82ebdff2e97cc` |
| `FUN_10005B00` | `0x10005B00` | Fire-macro getter (params `0xAB+i`, `0xB5+i`, 24-byte pattern, user color) | `ev_251278e809de03467dea0373a14d8a212b030b05386fafbcebad15b51cd70c9a` |
| `FUN_10009C40` | `0x10009C40` | Macro table parser (input `0x1F0..0x3EF`) | `ev_c32ec875e75301e1db74329af9d140f54b49693290de8e92efa81b08e9c3f90f` |
| `FUN_1000A100` | `0x1000A100` | `Device_Get_Macro_Data` from parsed macro vector | `ev_07158330cc50ed3025bcd7e2d4c88f1c54a2183fbf4ac5950bfd4831a5bf69d0` |
| `FUN_10006250` | `0x10006250` | `Get_Data_By_Addr` (reads 6 bytes from address, returns first) | `ev_9325eff5c1689fc8c50567e6abdf2c316eef29b6d94720ccee1cf7d678777899` |
| `FUN_100092A0` | `0x100092A0` | Rebuilds config block 1 from working copy when writing | `ev_827aed3681d7683a583c39048901fd070c7454706cf22d0e3911efbe45710e1e` |
| `FUN_0040153A` (exe) | `0x40153A` | UI connection/read check; references `*081`, `*083`, `loading_gif` | `ev_9c7e1b48204966171fa43a5cbf8c5d859e4d654cae4c63a161fdd099c14a163b` |
| `FUN_004155D5` (exe) | `0x4155D5` | 6653 page connect handler; loads `*081` on failure | `ev_3da8bc7b22f236dfbe4a11b03ac796bdf9d3d12fb26b19dc3894a8d8522a7880` |
| `FUN_0041BDCE` (exe) | `0x41BDCE` | 6662 page connect handler; opens `device_Mouse_6662_page` on success, otherwise shows "Connect Error" message | `ev_1f75773d30f39081988c8d627e2c657b05e1df32a5ce7179849a8884654da9fa` |
| `FUN_0040270A` (exe) | `0x40270A` | UI connection/read check; references `*081`, `*083`, `loading_gif` | `ev_4b76bd71f7583f9a368d15e0763ef627431cf5c782449fefb89e131ff05ef1ef` |

Additional functions (getters/setters and the low-level blocks) were checked with direct disassembly and are cited in [PROTOCOL.md](PROTOCOL.md) by address.

## 3. Observations vs. inferences vs. unknowns

### Observed directly (high confidence)

- HID selection predicate and `CreateFileW` flags (`FUN_10004EB0`).
- 8-byte feature report format for report IDs `0x40` and `0x41`, command bytes `0x0D`, `0x09`, `0x07`, `0x05`.
- Legacy handshake reply check `byte[1] == 0x5A`, modes `0x80` (Flash) and `0xC0` (I2C), unknown mode still succeeds. Live hardware instead returns the framed reply `41 83 5A C0 08 00 00 00` (see live validation below).
- Read-memory wire sequence and 7-byte chunk semantics; 293 transfers for 2048 bytes; last chunk copies the first 4 bytes.
- `HidD_GetFeature` return value ignored in `FUN_100087C0`.
- Four checksum coverage ranges and the `(sum & 0xFF) XOR 0x5A` formula, confirmed against `SPCP665x005AData_Cfg1.bin`.
- Config offsets for VID/PID, report rate, rotation, DPI count/nibbles, active DPI, palette colors, product string, key-mode nibble, LED mode nibble, fire-key triples, fire-macro params/patterns, transport marker `0x12D`, macro-table region, lighting speed/params and patch-code region.
- Exported wrappers convert any negative internal result to `-1`; HRESULT values `0x80004005`, `0x80070006`, `0x8000FFFF`.
- Language resource strings `*081`, `*082`, `*083`; UI presence of `*081`/`*083` and connection handlers in the executable.
- DPI lookup table and LED mode names from `MousePage_6662.xml`.
- Vendor template decodes to 6 DPI stages `[800,1600,2400,4800,6400,20000]`, active stage 2 (`1600 DPI`), 1000 Hz, 180°, lighting mode "Colorful Light", speed level 6, fire-key bursts 2/4/7 with 30 ms delays, empty macro table, non-empty patch code.

### Inferred (medium confidence; stated as such in the tool/docs)

- Mapping of vendor UI messages to lifecycle stages:
  - `*081` = initialization/connection failure (supported by literal xrefs and all init paths collapsing to `-1`).
  - `*083` = failed config read/write validation (supported by literal xrefs and `E_UNEXPECTED` checksum path).
  - `*082` = device lost/disconnected after startup (from message text and API split; literal not found in exe string scan).
- Semantic labels:
  - Report-rate index 0..3 = 125/250/500/1000 Hz (from UI report image names and enum case order).
  - Key-mode ids 0/1/2 correspond to UI office/game/third modes (the setter accepts exactly 0,1,2 and the UI exposes office/game/third labels; exact id→label mapping is not proven).
  - `0x3F8` speed level `7 - value` (setter/getter formulas are observed; "speed" comes from UI slider `result_mode_speed_6662`).
  - `0x3F9` low nibble parameter `9 - nibble` and bit 7 flag (formulas observed; UI meaning such as direction/brightness mode is not proven).
  - Fire-macro 24-byte blob interpreted as 12 signed `(x,y)` pairs is a presentation choice; the DLL itself treats the 24 bytes as opaque.
  - Fire-macro `ParameterA/B` are burst-count/delay-related fields (used by UI and stored via `Device_Get_Fire_Macro_Data`; exact units/meaning not independently proven).
  - Key blocks at `0xC0..0x121` contain key-mapping records for modes (supported by getters accessing this region, but encoding is unresolved).
  - Product name "Havit MS967" for VID:PID `1BCF:08B8` comes from install folder/UI/default labels; the live USB product string is `"HID Gaming mouse"` (config product field is overwritten, see below), so the retail model name itself is not proven by USB strings.
  - Framed handshake byte `0x83` is inferred to be a type/length prefix (`0x80 | 3`) for the three fields `5A C0 08`; the vendor provides no documentation.

### Live hardware validation (2026-12-17)

A physical `1BCF:08B8` mouse ("HID Gaming mouse", version `0x0100`) was attached and inspected with read-only commands only (`0x0D` handshake, `0x09` read; no writes were sent).

- **Enumeration:** 5 present HID interfaces with VID/PID `1BCF:08B8`; the control collection is `FF00:0001` with feature/input/output lengths `8/4/0` and opens read/write successfully.
- **Handshake:** TX `400D000000000000` -> RX `41835AC008000000`. This is the framed reply (`byte[1]=0x83`, `byte[2]=0x5A`, `byte[3]=0xC0` I2C, `byte[4]=0x08` report length). `SunplusIT_6662.dll` checks `byte[1] == 0x5A` only, so the installed vendor DLL would reject the live mouse with `*081`; Havit Open recognizes the framed layout and continues.
- **Read:** request `4009000008000000`; all 293/293 chunks returned with header `0x41` and 2048/2048 bytes in about 1.25 s. Repeated full reads produced the identical dump SHA-256 `460EC231EA43873C8781A1C14E181EA76E42D9D76F27F88335851473483D2446`.
- **Checksums:** block0 (`0x000..0x0A2` vs `0x0A3`) FAILED: stored `0x9B`, calculated `0xDD`. Blocks 1, 2 and 3 passed (`0xDF`, `0x24`, `0xD5`). This is a real stored-config failure, not a transport error.
- **Product-name overwrite:** raw bytes at `0x6F..0x7E` are `55 53 42 20 47 61 6D 09 6E 67 00 08 6F 60 33 45` (`"USB Gam\tng"` followed by a NUL and four trailing bytes) instead of `"USB Gaming Mouse"` in the vendor template. Comparing live block0 to the template: the only non-product differences are settings (`0x04` 250 Hz, `0x2C`/`0x2E` DPI nibbles, all correctly covered by checksum `0x9B`). Restoring the 16-byte template product string `"USB Gaming Mouse"` and keeping the live settings makes the calculated block0 checksum `0x9B`, exactly the stored value. That is strong evidence the product-name area was partially overwritten after the checksum was last computed. The vendor DLL's own combo-key getter also reads 4-byte records starting at `0x7B`, overlapping the last four bytes of this field.
- **Transport marker:** framed handshake reported I2C (`0xC0`), while `config[0x12D]` is `0x00` (Flash marker). The vendor driver tolerates this mismatch; Havit Open reports `CFG-TRANSPORT-MISMATCH` as a warning/info.
- **Decoded live settings:** 250 Hz, 180 degrees rotation, key mode 0, lighting mode Neon (`0xA5 = 0x83`), speed level 1 (`0x3F8 = 0x06`), 6 DPI stages with nibbles `5,6,8,10,11,6` (1200/1600/2400/4800/6400/1600 on the vendor table), active stage 3 (2400 DPI), fire keys 2/4/7 bursts x 30 ms, empty macro table, non-empty patch code (SHA-256 identical to the vendor template).
- **Abandoned-read hazard:** taking only 5 of 293 chunks during probing left the config channel answering every subsequent `SetFeature`/`GetFeature` with Win32 `121 ERROR_SEM_TIMEOUT`; closing/reopening the handle did not recover it, and only a USB replug restored operation. Full 293-chunk reads before and after recovered cleanly. This matches the third-party 6651 findings. Havit Open never retries or abandons individual chunks and prevents closing the window while reading.
- **Live fault and recovery (buttons dead, sensor/wheel/LED working):** on the live unit, all click buttons stopped producing HID input reports, while sensor movement and wheel scrolling continued. The button tables in the stored configuration were intact and identical to the vendor template. Writing the six corrupted product-name bytes with single-byte command `0x05` followed by `0x0E` produced a checksum-valid configuration, but the read-back changed to firmware-default data (`"HID Gaming Mouse"`, default DPI/colors) and the buttons remained dead. Writing the complete 2048-byte vendor template via block-write command `0x07`, 293 `0x41` data chunks (last chunk 0xFF-padded as in `FUN_10008930`), then `0x0E` commit/reload produced a read-back identical to `SPCP665x005AData_Cfg1.bin` (`SHA-256 B4D3BCF5E2C1AFE203D03748F40C6D06D3B1961EA39A4CC583F37DDA195876BE`) with all four checksums valid. **The buttons then worked again** (confirmed by the user). This demonstrates the failure was caused by the corrupted stored configuration/firmware state, not a hardware button-board fault; it also shows that single-byte writes + reload were insufficient for this recovery, whereas the full block write + reload restored consistent operation.
- **Havit Open v2.0 live validation (2026-12-17, later session):** the connected `1BCF:08B8` unit enumerated with 5 interfaces and passed a read (framed handshake, 2048/2048 bytes, all checksums valid). Its active settings at that moment differed from the factory template (active stage 3 = 2400 DPI, Neon lighting, speed level 6) while all four checksums still passed. The Release GUI scanned it successfully. Havit Open's `RestoreService` was then run against the live unit: it saved a pre-write backup (`SHA-256 4609B4F59E659E1592BE0856C329064BE89C31BB353ADFECDB0A6FF2AF2F6872`), wrote all 293 chunks with 4 ms pacing, sent `0x0E`, and verified a read-back byte-for-byte identical to `SPCP665x005AData_Cfg1.bin` (`SHA-256 B4D3BCF5E2C1AFE203D03748F40C6D06D3B1961EA39A4CC583F37DDA195876BE`) with exit 0 and all four checksums valid. This validates the C# recovery path end-to-end.
- **UI validation:** the Debug build was exercised with saved pre-repair and restored dumps through the `--dev-preview` fixture path, covering healthy, damaged, restore-progress, restore-success, and restore-failure screens. Release builds do not compile the debug fixture code. The self-test suite reports 17 passed, 0 failed, 0 skipped.
- **Screenshots:** `docs/screenshots/device.png` and `settings.png` were captured from the Release app reading the live mouse. `restore.png` uses the saved pre-repair configuration in the Debug preview to show the before/after comparison; the Windows username in the backup path was replaced with `you`. `help.png` uses the same pre-repair dump.

### Unresolved / not verified

- Whether other retail units use the legacy or framed handshake, whether they report mode `0x80` or `0xC0`, and whether all units use VID/PID `1BCF:08B8`.
- Which component or write operation overwrote the live unit's product-name bytes. Factory restore replaces the damaged configuration with a clean template, but the original trigger remains unknown.
- Exact semantics of framed-reply byte `0x83` (inferred type/length prefix).
- Exact encoding of key blocks `0xC0..0x121`, the combo-key getter overlap at `0x7B..0x7E`, checksum-like byte `0x3FF`, and bytes `0x3F0..0x3F7`, `0x3FA..0x3FD`, `0x3FE`, `0x122..0x123`, `0x12E..0x12F`, `0x190..0x1EF`.
- Macro event opcode semantics beyond the length table recovered from `FUN_10009C40`.
- Semantics of `config[0xA7]` (stored in internal field `+0x1484`; no exported consumer located).
- Exact UI message selection for `*082` and the message-table entry used by the 6662 `"Connect Error"` dialog.
- Complete write-path behavior for vendor setters other than full-template restore (not implemented; noted bugs in `FUN_10008930` retry logic). The guarded full-block restore path is implemented and live-validated.

## 4. Useful reproduction commands

```powershell
# Run the emulator/protocol/parser/template self-tests (no hardware needed)
dotnet run --project tests/HavitMs967.SelfTest -c Release

# Build the desktop app
dotnet build HavitOpen.slnx -c Release
```

With REA and a Ghidra 12.1.4 installation available, individual functions can be re-opened with:

```powershell
rea function "C:\Program Files (x86)\MS967 Gaming Mouse\SunplusIT_6662.dll" 0x10005200 --format json
rea function "C:\Program Files (x86)\MS967 Gaming Mouse\MS967 Gaming Mouse.exe" 0x41BDCE --format json
```
