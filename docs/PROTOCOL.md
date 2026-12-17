# SunplusIT 6662 protocol and configuration layout

This document records what `SunplusIT_6662.dll` (Havit MS967 build) actually does, as implemented by Havit Open. Addresses are virtual addresses in the DLL's preferred image base (`0x10000000`).

Havit Open scans read-only. The only write operation is the explicit, backup-first, verified **Factory restore** described in section 6.

## 1. Target artifacts

| File | SHA-256 | Role |
|---|---|---|
| `SunplusIT_6662.dll` | `79DE693A58FC7E6A5053FBDCF62DF6C1460E6F6A3760F665AE36DACFC567D878` | Device protocol, HID enumeration, config parsing, exported API |
| `MS967 Gaming Mouse.exe` | `BBBC58D125EBEBFBF47C51A9AD699CAE3F96DB872CE9C855051EA0631753AA59` | Vendor UI (MFC, loads the DLL dynamically) |
| `SPCP665x005AData_Cfg1.bin` | `B4D3BCF5E2C1AFE203D03748F40C6D06D3B1961EA39A4CC583F37DDA195876BE` | 2048-byte default configuration for this model; used as a real-layout oracle |
| `Res\Skin\XML\MousePage_6662.xml` | `3D787FE49888F9408A33DF9366FDD360E823538E75EF26FFB0F831DD16AD0B76` | DPI table, lighting mode names, UI option IDs |
| `Res\Skin\Languages\English.xml` | `D1A6BFE0C0D37B60E8EE341CFC629EE283B500080F75AED91B4F198FD1AC47AD` | Vendor error message `*081`, `*082`, `*083` |

The DLL PDB path embedded in the binary is `D:\work\mcu\MCU_DLL\SunplusITMCUSmaple_6662\SunplusITMCUSmaple\Release\SunplusIT_6662.pdb`.

## 2. HID collection selection

Recovered from `FUN_10004EB0` (called by `InitMCUDevice_6662` at `0x10003990`):

1. `HidD_GetHidGuid` + `SetupDiGetClassDevsW(hidGuid, NULL, NULL, 0x12)` (`DIGCF_PRESENT | DIGCF_DEVICEINTERFACE`).
2. Iterate interface indices `0..127` with `SetupDiEnumDeviceInterfaces` + `SetupDiGetDeviceInterfaceDetailW`.
3. Open each interface with:
   - `CreateFileW(path, 0xC0000000, 3, NULL, OPEN_EXISTING, 0, NULL)` (`GENERIC_READ|GENERIC_WRITE`, `FILE_SHARE_READ|FILE_SHARE_WRITE`)
   - `HidD_GetAttributes` → `VendorID`, `ProductID`
   - `HidD_GetPreparsedData` + `HidP_GetCaps`
4. Accept the **first** collection where:
   - `HidP_GetCaps.FeatureReportByteLength == 8`
   - `HIDD_ATTRIBUTES.VendorID == vid`
   - `HIDD_ATTRIBUTES.ProductID == pid`
5. Open a **second** handle to the same path with the same flags for asynchronous input reports (`ReadFile`, later used by `Device_Get_Change_Data_6662`). Its `InputReportByteLength` is stored for the read thread.

Consequences:

- There is no usage-page check. Any collection matching VID, PID and feature length 8 is accepted.
- Any `CreateFileW` error is ignored; the loop simply continues and `InitMCUDevice_6662` returns `-1` if nothing matches.
- Default IDs come from `Res\Skin\XML\main_frame.xml`: `7119` = `0x1BCF`, `2232` = `0x08B8`.
- The vendor DLL opens the interface with full read/write and shared access, so compatible tools can coexist unless another program opens it exclusively.

`Havit Open` performs the same enumeration for diagnostics, but opens only one handle because it never needs input reports.

## 3. Feature-report wire format

Every vendor request and response is an **8-byte HID feature report**:

### Host → device: report ID `0x40`

| Byte | Value |
|---:|---|
| 0 | `0x40` |
| 1 | command |
| 2..6 | five command parameters `p1..p5` |
| 7 | `0x00` |

Built by `FUN_100067B0` (`40 cmd p1 p2 p3 p4 p5 00`) and `FUN_10006710` (`40 cmd p1 p2 p3 p4 p5 00`); both call `HidD_SetFeature(handle, buf, 8)`.

### Device → host: report ID `0x41`

`FUN_10006850` initializes an 8-byte buffer to `41 00 00 00 00 00 00 00`, calls `HidD_GetFeature(handle, buf, 8)`, and copies bytes `1..7` into the class reply buffer (class offset `+0x800`).

- Legacy handshake reply expected by the vendor DLL: `[0]=0x41`, `[1]=0x5A` status, `[2]=mode`, `[3..7]=other/zero`.
- Framed handshake reply observed on live hardware: `[0]=0x41`, `[1]=0x83`, `[2]=0x5A` status, `[3]=mode`, `[4]=0x08` report length, `[5..7]=0`.
- During block reads, bytes `1..7` are raw payload (no status byte).

The vendor driver **never checks byte 0** (`0x41`). `Havit Open` records an informational finding if a reply does not echo `0x41`, but still consumes bytes `1..7` exactly like the driver.

### Command bytes

| Command | Name | Where used |
|---:|---|---|
| `0x0D` | Handshake / query transport | `FUN_100069D0`, global `0x10016BD8` |
| `0x09` | Read memory block | `FUN_100087C0`, global `0x10016BD4` |
| `0x07` | Write memory block | `FUN_10008930`, global `0x10016BD0`; used by Havit Open Factory restore |
| `0x05` | Block write to I2C-style offset space | `FUN_10008C50` (used by write paths only) |
| `0x0E` | Commit/reload after a full-config write | global `0x10016BDC`, loaded at `0x10009641` inside `FUN_100095F0` (macro write helper); `40 0E 00 00 00 00 00 00` made the written config take effect in the live restore |

There are also register-level helpers that send other command/parameter combinations (for example `FUN_10006710` with `param1` from class fields at `+0x1374..+0x138c`). Havit Open scans do not use them, and Factory restore does not use them either.

## 4. Handshake

`FUN_100069D0`:

```text
TX: 40 0D 00 00 00 00 00 00       (HidD_SetFeature)
RX: 41 ?? ?? ?? ?? ?? ?? ??       (HidD_GetFeature)

status = RX[1]
mode   = RX[2]
```

- If `SetFeature` fails, `GetFeature` fails, or `status != 0x5A` → `FUN_100069D0` returns `E_FAIL` (`0x80004005`); the exported `InitMCUDevice_6662` wrapper converts any negative value to `-1`.
- `status == 0x5A` is the acknowledgement. The function only logs:
  - `mode == 0x80` → string `"Flash"` (class `+0x14AC`)
  - `mode == 0xC0` → string `"I2C"` (class `+0x14AC`)
  - any other mode → **no failure**; initialization still succeeds and no mode string is assigned.
- `FUN_10006850` copies its stack buffer even when `HidD_GetFeature` fails. Because the buffer is zero-initialized with `0x41` in byte 0, a failed read looks like `41 00 00 00 00 00 00 00` (status `0x00`).

### Framed handshake reply observed on live hardware

On 2026-12-17 a live `1BCF:08B8` "HID Gaming mouse" (5 HID interfaces, collection `FF00:0001`, feature length 8) answered the standard request exactly as follows:

```text
TX SetFeature: 40 0D 00 00 00 00 00 00
RX GetFeature: 41 83 5A C0 08 00 00 00
```

Because `SunplusIT_6662.dll` checks `RX[1] == 0x5A`, it rejects this reply and returns `E_FAIL`; the official tool's `*081` result on this firmware is therefore a handshake-parser mismatch, not a missing mouse.

`Havit Open` recognizes the framed layout as:

| Byte | Value | Meaning |
|---:|---:|---|
| 0 | `0x41` | feature reply report ID |
| 1 | `0x83` | prefix; inferred to be `0x80 | 3` (three data fields follow) |
| 2 | `0x5A` | acknowledgement status |
| 3 | `0xC0` | transport mode (`0x80` Flash / `0xC0` I2C) |
| 4 | `0x08` | feature-report length |
| 5..7 | `0x00` | zero |

Evidence: the raw reply is observed, the 0x09 read command works immediately afterwards without any other setup, and all 293 chunks of the 2048-byte configuration are returned with valid 0x41 report headers. The exact semantic of byte 1 (`0x83`) is inferred, not documented by the vendor.

## 5. Read memory block

`FUN_100087C0(this, address, length, outBuffer)`:

```text
SET_FEATURE: 40 09 addr_hi addr_lo len_hi len_lo 00 00
```

Both `address` and `length` are 16-bit big-endian fields. Then:

```text
chunks = ceil(length / 7)
for i in 0 .. chunks-1:
    buf = [0x41, 0, 0, 0, 0, 0, 0, 0]
    HidD_GetFeature(handle, buf, 8)
    copy min(7, remaining) bytes from buf[1..7] to outBuffer
```

- The 2048-byte configuration is `address=0`, `length=0x0800`, so **293 chunks**: 292 × 7 = 2044 bytes plus one 4-byte final chunk.
- The final short chunk takes the **first** `remaining` bytes of `buf[1..7]`.
- **Quirk:** `FUN_100087C0` ignores the `BOOL` returned by `HidD_GetFeature`. If a transfer fails, it keeps the zeroed/unchanged buffer; the corruption is noticed only when checksum validation fails later.
- **Abandoned-read hazard (observed live and in third-party 6651 experiments):** a block read is a stream. If the host requests `chunks` replies but stops reading partway, the config channel wedges: subsequent `SetFeature` and `GetFeature` calls return Win32 `121 ERROR_SEM_TIMEOUT` until the mouse is unplugged/replugged. Closing/reopening the handle does not recover it. `Havit Open` therefore always consumes the full 293-chunk loop, never retries or aborts individual chunks, and blocks closing its window while a scan or restore is running.
- `Device_Get_Device_Data_6662` (`0x10004290`) uses the same function to return a raw 2048-byte copy to its caller.
- `Device_Get_Data_By_Addr_6662` (`0x10004390` → `FUN_10006250`) zeroes the 2048-byte buffer, calls `FUN_100087C0(addr, 6, buffer)` and returns the first byte.

## 6. Write memory block and commit sequence (Havit Open Factory restore)

Scans are read-only. Havit Open uses the write path only in its guarded **Factory restore** flow: validate the 2048-byte template, save a backup of the current raw read, write the complete template, send the commit/reload command, then re-read the mouse and require a byte-for-byte match before reporting success.

`FUN_10008930(this, address, length, inBuffer)`:

```text
SET_FEATURE: 40 07 addr_hi addr_lo len_hi len_lo 00 00      (config: 40 07 00 00 08 00 00 00)
```

Then sends each payload chunk as a feature report with ID `0x41`:

```text
SET_FEATURE: 41 d0 d1 d2 d3 d4 d5 d6       (FUN_10006900)
```

- The final short chunk is padded with `0xFF` (buffer pre-filled with `FF`). For a 2048-byte config this is 293 chunks: `292 x 7 = 2044` bytes plus 4 data bytes and 3 padding bytes.
- The live-validated recovery sequence used by Havit Open paces chunks 4 ms apart, waits 800 ms after the last chunk, sends `SET_FEATURE 40 0E 00 00 00 00 00 00` to commit/reload, waits 1500 ms, and then performs a fresh 0x09 read. The `0x0E` command is loaded from global `0x10016BDC` inside `FUN_100095F0` (a macro write helper in the vendor DLL); on live hardware it made the written full-config block take effect.
- Havit Open does **not** rely on the vendor setter retry loops. It accepts the restore only when the verification scan succeeds (all four checksums valid) and the 2048 read-back bytes are identical to the template. If opening, writing, committing, or verification fails, the UI reports the stage and asks for a fresh scan before a retry.
- `FUN_10008C50` implements a different `0x05` block write in 3-byte chunks (`param1 == 0`) or 4-byte chunks (`param1 == 1`); it is used inside `Device_Set_Fire_Macro_Data_6662`. Havit Open does not use it.
- **Live validation (2026-12-17):** the original recovery (temporary Python script) restored dead buttons with this exact sequence. Havit Open's C# `RestoreService` was later run on the connected unit as well: it backed up the pre-write read (`SHA-256 4609B4F5...F6872`), wrote all 293 chunks, committed, and verified a byte-for-byte match to `SPCP665x005AData_Cfg1.bin` (`SHA-256 B4D3BCF5...876BE`, exit 0, four checksums valid).

## 7. Configuration checksums

Checksum primitive (`FUN_10008390`, `FUN_10006560`, `FUN_100063C0`):

```text
checksum(block) = (sum(block bytes) & 0xFF) XOR 0x5A
```

`ReadDeviceData_6662` (`0x100039E0` → `FUN_10005200`) validates four blocks in order. On the first mismatch it returns `E_UNEXPECTED` (`0x8000FFFF`).

| Block | Covered bytes | Stored at | Template value |
|---|---|---|---:|
| 0 | `0x000..0x0A2` (163 bytes) | `0x0A3` | `0x35` |
| 1 | `0x0A4..0x0BE` (27 bytes) | `0x0BF` | `0xD9` |
| 2 | `0x0C0..0x0EF` (48 bytes) | `0x0F0` | `0x24` |
| 3 | `0x0F1..0x120` (48 bytes) | `0x121` | `0xD5` |

After checksum validation, `FUN_10005200` keeps working copies at these class offsets:

| Raw config range | Class copy | Size |
|---|---|---:|
| `0x000..0x0A3` | `+0x1072` | `0xA4` |
| `0x0A4..0x0BF` | `+0x1116` | `0x1C` |
| `0x0C0..0x0F0` | `+0x1132` | `0x31` |
| `0x0F1..0x121` | `+0x1163` | `0x31` |
| `0x122..0x12D` | `+0x1194` | 12 |
| `0x130..0x1D7` | `+0x0FCA` | 168 |
| `0x1F0..0x3EF` | `+0x08BA` | 512 |
| `0x3F0..0x3FF` | `+0x0ABA` | 16 |

The raw 2048-byte buffer also remains at class offset `+0x000` until overwritten by other buffers (`+0x800` is the feature reply scratch area, so raw bytes `0x800..` do not exist beyond the 2048 bytes).

## 8. Configuration map (2048 bytes)

Offsets are relative to the raw 2048-byte block read from address 0. Labels marked **(observed)** come directly from decompiled logic; labels marked **(inferred/UI)** come from the vendor XML or naming; unknowns are stated explicitly.

| Offset | Size | Meaning | Evidence |
|---|---:|---|---|
| `0x000` | 2 | VID, big-endian (`1BCF` in template) | `FUN_10005200`; `Device_Get_VID_6662` |
| `0x002` | 2 | PID, big-endian (`08B8` in template) | `FUN_10005200`; `Device_Get_PID_6662` |
| `0x004` | 1 | Report-rate bits `0x30` → index 0..3 = 125/250/500/1000 Hz | `FUN_10005200` switch; `FUN_100077A0` setter; XML `report_125..report_1000` |
| `0x006` | 1 | Sensor rotation bits `0xC0`: `0x00`→270°, `0x40`→180°, `0x80`→90°, `0xC0`→0° | `FUN_10005200` switch; `FUN_10007950` setter stores `0x10E/0xB4/0x5A/0` |
| `0x02A` | 1 | Lighting-mode layout flag. Value `0xFE` makes the mode getter return raw mode without `+1` | `FUN_10007BA0`, `FUN_10007B20`; template has `0xFE` |
| `0x02B` | 1 | DPI stage count minus 1 (getter adds 1; template `5` → 6 stages) | `FUN_10005200`; `Device_Get_Number_CPI_6662` (`0x10003D60`) |
| `0x02C..0x02F` | 4 | 8 packed 4-bit DPI indices, low nibble first. Byte `0x2C` low → stage 1, high → stage 2, etc. Each nibble indexes the 16-entry DPI table | `FUN_10006C20` setter; `FUN_10006F60` getter; `FUN_10005200` decode |
| `0x039..0x056` | 30 | 10 user RGB colors (`R,G,B` each); 1-based index in API | `FUN_10007280` (`0x10AB` = config `0x39`); template colors: green, red, blue, cyan, yellow, orange, purple, pink, violet, white |
| `0x057..0x06E` | 24 | 8 DPI-stage RGB colors | `FUN_10007510` (`0x10C9` = config `0x57`) |
| `0x06F..0x07E` | 16 | USB product string, ASCII, NUL-padded; template `"USB Gaming Mouse"` | `FUN_10005200` copies `0x10E1..0x10F0`; `FUN_10007570` getter; `FUN_100075C0` setter |
| `0x07B..0x0A2` | 40 | **Driver getter `Devcie_Get_Combo_Key_6662` reads 4-byte records from `+0x10ED` = config `0x7B`.** That overlaps bytes `0x7B..0x7E` of the product string in the template. Havit Open does not decode combo keys; Factory restore writes the template image verbatim, which restores the full 16-byte product string `"USB Gaming Mouse"`. | `FUN_10008510`, `FUN_10008570` |
| `0x0A3` | 1 | Block 0 checksum | `FUN_10008390` |
| `0x0A4` | 1 | Key mode: low nibble = mode id (`Devcie_Get_Key_Mode_6662` returns raw low nibble; `Devcie_Set_Key_Mode_6662` accepts 0, 1, 2). High nibble is stored at `+0x14A0` and used as a register parameter in key-mode 1 writes. | `FUN_10005200`; `FUN_100092F0`; `FUN_10009310` |
| `0x0A5` | 1 | Lighting mode storage: low nibble = raw mode; high nibble preserved on writes. Effective UI mode id = raw (`0x2A==0xFE`) or raw+1. Template: raw `2`, id `2` = "Colorful Light". | `FUN_10005200`; `FUN_10007BA0`; `FUN_10007B20`; XML userdata |
| `0x0A6` | 1 | Active DPI stage, 0-based in config; getter returns +1. Template `1` → stage 2. | `FUN_10005200`; `Device_Get_Current_CPI_Gear_6662` (`0x10003DC0`) |
| `0x0A7` | 1 | Stored in class field `+0x1484`; no exported getter or clear consumer found. Unknown/auxiliary. | `FUN_10005200` |
| `0x0AB..0x0AE` | 4 | Fire-macro parameter A for macro indices 0..3 (`+0x111D + index`) | `FUN_10005B00` |
| `0x0B5..0x0B8` | 4 | Fire-macro parameter B for macro indices 0..3 (`+0x1127 + index`) | `FUN_10005B00` |
| `0x0BF` | 1 | Block 1 checksum | `FUN_10008390` |
| `0x0C0..0x0F0` | 49 | "Key block A" (48 bytes) + checksum at `0xF0`. Exported getters such as `Devcie_Get_Macro_Key_6662` read 4-byte records from working copies of this area (`+0x112E..`, `+0x115F..`), which suggests mode/key-mapping data (inferred). The encoding is unresolved: some getter indices overlap checksum bytes, so Havit Open does not decode these blocks. | `FUN_10005200`; `FUN_10008640` |
| `0x0F1..0x121` | 49 | "Key block B" (48 bytes) + checksum at `0x121`; same caveat. | `FUN_10005200` |
| `0x122..0x123` | 2 | Zero in template; copied with fire-key block. | `FUN_10005200` |
| `0x124..0x12C` | 9 | Three fire-key entries, 3 bytes each: `burst_count`, `delay_ms` big-endian 16-bit. Template: `2/30ms`, `4/30ms`, `7/30ms`. | `Device_Get_Fire_Key_Data_6662` (`0x10003A80` → `FUN_10006070`) |
| `0x12D` | 1 | Transport/layout marker: `0xE0` → class string `"I2C"`; anything else → `"Flash"`. Not covered by a checksum. | `FUN_10005200` (class `+0x890`) |
| `0x12E..0x12F` | 2 | Unknown/padding (`05 00` in template) | template |
| `0x130..0x18F` | 96 | Four 24-byte fire-macro burst patterns (index × 24). Each 24-byte blob is treated as opaque by the DLL and returned verbatim by `Device_Get_Fire_Macro_Data_6662`. The vendor UI exposes bursts, X/Y and delay values; Havit Open shows the rapid-fire counts/delays and treats the 24-byte pattern as opaque. | `FUN_10005B00` (`+0x0FCA + index*0x18`); copy of `0x130..0x1D7` |
| `0x190..0x1EF` | 96 | Remaining raw data copied to `+0x0FCA` (not used by the 24-byte fire-macro getter); unknown/reserved. | `FUN_10005200` |
| `0x1F0..0x3EF` | 512 | Macro table. `FUN_10009C40` parses repeated records starting with a 16-byte header; it stops when the first two bytes are `00 00` or the first byte is `FF` (and second `FF`). Event stream length is determined by an opcode table (known opcode lengths: `01,02,81,82,FD` = 2 bytes; `04,FE` = 3 bytes; `21,22,24,28,30,A1,A2,A4,A8,B0,FC` = 1 byte; `00` ends the stream). The template has an empty table. | `FUN_10009C40`; `FUN_1000A100` |
| `0x3F0..0x3FF` | 16 | Lighting/control block copied to `+0x0ABA`. `0x3F8`: `7 - value` = speed level 0..7 (`Devcie_Set_LED_Breath_Rate` writes `7-speed`). `0x3F9`: low nibble sets parameter `9 - nibble`; bit 7 sets a 0/1 flag (stored at `+0x1458`). `0x3FE`: byte copied to `+0x14A8` (semantics unknown). Other bytes unknown. | `FUN_10005200`; `FUN_10007BF0`; `FUN_100083F0` |
| `0x400..0x7FF` | 1024 | "Patch code" region. In the template it contains dense 8051-style machine code (opcodes `90`, `E0`, `A3`, `F0`, `12`, `02`, ...) with a few `FF` gaps. `Devcie_Import_Patch_Code_6662` exists in the export table; the flashing routine was not reverse-engineered. Factory restore writes this region verbatim as part of the validated 2048-byte template. | Hexdump of template; decode notes |

### DPI table (16 entries, index = 4-bit nibble)

From `Res\Skin\XML\MousePage_6662.xml`, `result_DPI1_edit_6662` `userdata`:

```text
0:200  1:400  2:600  3:800  4:1000  5:1200  6:1600  7:2000
8:2400 9:3200 10:4800 11:6400 12:8000 13:10000 14:12800 15:20000
```

Template nibbles `[3, 6, 8, 10, 11, 15, 0, 0]` with 6 enabled stages decode to `800, 1600, 2400, 4800, 6400, 20000` DPI, active stage 2 = 1600 DPI. This matches the vendor UI defaults and is a strong cross-check of the layout.

### Lighting mode IDs

From `MousePage_6662.xml` (`result_LED_mode_0..6_6662` `userdata`):

| UI id | XML label id | Name |
|---:|---|---|
| 1 | `*161` | DPI Color |
| 2 | `*162` | Colorful Light |
| 3 | `*072` | Neon |
| 4 | `*163` | Dynamic Zone |
| 5 | `*164` | Waltz |
| 6 | `*165` | 4-Seasons |
| 7 | `*070` | Turn Off |

### Fire-macro colors

`Device_Get_Fire_Macro_Data_6662` returns `R,G,B` from config `0x39 + index*3` — i.e. the first four **user colors** are reused as fire-macro colors.

## 9. Function map

### Exported API (selected)

| Export address | Name | Internal target |
|---:|---|---:|
| `0x10003990` | `InitMCUDevice_6662` | `FUN_10005140` |
| `0x100039E0` | `ReadDeviceData_6662` | `FUN_10005200` |
| `0x10003A80` / `0x10003AC0` | `Device_Get/Set_Fire_Key_Data_6662` | `FUN_10006070` / `FUN_10006130` |
| `0x10003B00` / `0x10003B40` | `Device_Get/Set_Macro_Data_6662` | `FUN_1000A100` / `FUN_1000A2D0` |
| `0x10003B80` / `0x10003BD0` | `Device_Get/Set_Fire_Macro_Data_6662` | `FUN_10005B00` / `FUN_10005BC0` |
| `0x10003C20` / `0x10003C60` | `Device_Get/Set_LED_Breath_Rate_6662` | `FUN_100083F0` / `FUN_10007BF0` |
| `0x10003CA0` / `0x10003CD0` | `Device_Get/Set_VID_6662` | `FUN_10006A70` / `FUN_10006AB0` |
| `0x10003D00` / `0x10003D30` | `Device_Get/Set_PID_6662` | `FUN_10006A90` / `FUN_10006B00` |
| `0x10003D60` / `0x10003D90` | `Device_Get/Set_Number_CPI_6662` | `FUN_10006B50` / `FUN_10006B70` |
| `0x10003DC0` / `0x10003DF0` | `Device_Get/Set_Current_CPI_Gear_6662` | `FUN_10006BC0` / `FUN_10006BE0` |
| `0x10003E20` / `0x10003E60` | `Device_Get/Set_CPI_Value_6662` | `FUN_10006F60` / `FUN_10006C20` |
| `0x10003EE0` / `0x10003EA0` | `Device_Get/Set_CPI_Color_6662` | `FUN_10007510` / `FUN_100072F0` |
| `0x10003F60` / `0x10003F20` | `Device_Get/Set_User_Color_6662` | `FUN_10007280` / `FUN_10007030` |
| `0x10003FD0` / `0x10003FA0` | `Devcie_Get/Set_USB_Product_String_6662` | `FUN_10007570` / `FUN_100075C0` |
| `0x10004000` / `0x10004030` | `Devcie_Get/Set_Key_Mode_6662` | `FUN_100092F0` / `FUN_10009310` |
| `0x10004120` / `0x100040F0` | `Devcie_Get/Set_Report_Rate_6662` | `FUN_10007930` / `FUN_100077A0` |
| `0x10004180` / `0x10004150` | `Devcie_Get/Set_Sensor_Rotation_6662` | `FUN_10007B00` / `FUN_10007950` |
| `0x10004290` | `Devcie_Get_Device_Data_6662` | `FUN_10005AB0` (raw 2048-byte read) |
| `0x10004390` | `Device_Get_Data_By_Addr_6662` | `FUN_10006250` |
| `0x100043D0` | `Device_Get_Change_Data_6662` | `FUN_100050E0` (reads input reports) |

(Spelling `Devcie_` is the vendor's original export spelling.)

### Internal helpers

| Address | Role |
|---:|---|
| `0x10004EB0` | Enumerate/open the matching HID collection(s) |
| `0x10005140` | Initialize device: open, clear buffers, handshake, store client parameter |
| `0x10005200` | Read 2048-byte config, validate checksums, populate parsed fields, parse macros, start input thread |
| `0x10006560` / `0x10008390` / `0x100063C0` | Checksum (`sum XOR 0x5A`) |
| `0x10006710` / `0x100067B0` | Send 8-byte feature report ID `0x40` with command + five parameters |
| `0x10006850` | Send `GET_FEATURE` for report ID `0x41` and copy reply bytes `1..7` |
| `0x10006900` | Send `SET_FEATURE` report ID `0x41` + seven data bytes (used for write chunks) |
| `0x100069D0` | Handshake (`0x0D`), require status `0x5A`, log mode `0x80`/`0xC0` |
| `0x100087C0` | Read memory block (command `0x09`, 7-byte chunks) |
| `0x10008930` | Write memory block (command `0x07`, 7-byte chunks via report ID `0x41`) |
| `0x10008C50` | 3-/4-byte block write (command `0x05`) |
| `0x10009C40` | Parse macro table at config `0x1F0..0x3EF` into UI macro objects |
| `0x100050E0` | `ReadFile` on the second handle for input-change notifications |

## 10. Behavioral quirks relevant to diagnostics

1. **All init errors look the same.** The exported wrappers turn any negative internal status into `-1`.
2. **GetFeature failures are ignored during block reads.** Corrupt/zero chunks turn into checksum failures (`*083`) instead of an I/O error.
3. **A legacy handshake reply with status `0x5A` but an unknown mode byte still succeeds.** Only the mode log string is skipped. A framed reply (`41 83 5A <mode> 08 ...`) has status at byte 2 and mode at byte 3; the vendor DLL does not recognize it.
4. **After `ReadDeviceData_6662`, VID/PID are taken from the configuration bytes**, not from the HID attributes, even though enumeration required both to match.
5. **Transport marker mismatch is not fatal.** Handshake mode (`0x80`/`0xC0`) and config byte `0x12D` (`0xE0` = I2C, else Flash) are tracked independently. The live unit reported I2C (`0xC0`) in the framed handshake while `config[0x12D]` remained `0x00`.
6. **The write helper's verification retry logic is buggy** (an error variable is not refreshed for some chunks). Avoid relying on write verification alone.
7. **The combo-key getter overlaps the product string** in this config layout (`0x7B..0x7E`), and some macro-key getters read across checksum bytes. Havit Open does not decode those regions; it reports the saved name, raw dump, and checksum status. The live unit's product-string field was partially overwritten and failed block 0's checksum; Factory restore repaired it (see [RE_NOTES.md](RE_NOTES.md)).
8. **A partial block read wedges the config channel** until USB replug (Win32 `121`). Never interrupt the 293-chunk loop. Havit Open prevents closing the window while a scan or restore is in progress.
