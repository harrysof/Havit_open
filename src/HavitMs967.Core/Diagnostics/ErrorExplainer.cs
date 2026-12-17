using HavitMs967.Config;
using HavitMs967.Hid;
using HavitMs967.Protocol;

namespace HavitMs967.Diagnostics;

/// <summary>
/// Human-readable explanation of the vendor tool's generic messages, the hidden
/// HRESULTs inside SunplusIT_6662.dll, protocol responses and Win32 errors.
/// </summary>
public static class ErrorExplainer
{
    public const string Ui081Text = "No device detected, please check the device status";
    public const string Ui082Text = "The device is disconnected, please check the device status";
    public const string Ui083Text = "The Device Reads And Writes Abnormally, Please Check";

    public static readonly ErrorCodeInfo Ui081 = new()
    {
        Code = "HAVIT-UI-081",
        Title = "No device detected, please check the device status",
        OriginalMessageId = "*081",
        OriginalMessage = Ui081Text,
        Source = "Res\\Skin\\Languages\\English.xml (*081); displayed by the vendor UI when initialization fails.",
        Meaning = "The vendor tool could not open a usable control interface and complete its startup handshake. " +
                  "SunplusIT_6662.dll collapses every initialization failure to a single value: its exported " +
                  "InitMCUDevice_6662() returns 0 on success and -1 on any failure, discarding the real HRESULT.",
        LikelyCauses = new()
        {
            "No present HID interface has the expected vendor/product ID (default 1BCF:08B8) and an 8-byte feature report.",
            "The mouse is unplugged, asleep, on a charge-only cable, or its 2.4 GHz receiver is not connected.",
            "The mouse enumerated with a different VID/PID or in a different mode/firmware (for example a boot or office mode).",
            "CreateFileW failed: access denied (another program holds the interface), device removed, or the USB stack is in an error state.",
            "The control interface opened, but the handshake command 0x0D was rejected: SetFeature/GetFeature failed or the response byte was not 0x5A.",
        },
        NextSteps = new()
        {
            "Reconnect the mouse directly to a rear USB port (avoid unpowered hubs) and wake it.",
            "Close the official 'MS967 Gaming Mouse' tool and any other mouse configuration utility, then retry.",
            "Scan again in Havit Open. This build targets the Havit MS967 USB ID 1BCF:08B8.",
            "Check Device Manager for a yellow-bang HID device, then unplug/replug or reinstall the HID device.",
            "Try a different USB cable/port. If the control interface is missing entirely, the mouse may only expose a standard boot-mouse collection in its current mode.",
        }
    };

    public static readonly ErrorCodeInfo Ui082 = new()
    {
        Code = "HAVIT-UI-082",
        Title = "The device is disconnected, please check the device status",
        OriginalMessageId = "*082",
        OriginalMessage = Ui082Text,
        Source = "Res\\Skin\\Languages\\English.xml (*082); used by the vendor UI when the device is lost after startup.",
        Meaning = "The tool had a working device session and a later operation found the device gone or unusable. " +
                  "The driver layer normally reports this as a failed HidD_SetFeature/HidD_GetFeature/ReadFile call " +
                  "(for example Win32 1167 ERROR_DEVICE_NOT_CONNECTED, 6 ERROR_INVALID_HANDLE or 2 ERROR_FILE_NOT_FOUND).",
        LikelyCauses = new()
        {
            "USB cable/receiver disconnected, loose port, or the mouse entered deep sleep/reset.",
            "The mouse re-enumerated (for example after a mode switch or firmware reset), invalidating the open handles.",
            "Another process reset or removed the HID collection.",
            "A USB selective-suspend or power-management event suspended the device.",
        },
        NextSteps = new()
        {
            "Reconnect the mouse and wake it, then scan again in Havit Open.",
            "Disable USB selective suspend for the mouse/HUB if the disconnects repeat.",
            "Avoid switching mouse modes while a configuration tool is reading or writing.",
        }
    };

    public static readonly ErrorCodeInfo Ui083 = new()
    {
        Code = "HAVIT-UI-083",
        Title = "The Device Reads And Writes Abnormally, Please Check",
        OriginalMessageId = "*083",
        OriginalMessage = Ui083Text,
        Source = "Res\\Skin\\Languages\\English.xml (*083); vendor UI message for a failed configuration read/write.",
        Meaning = "The mouse answered enough to pass initialization, but the 2048-byte configuration transfer failed validation " +
                  "or a write/verify step failed. ReadDeviceData_6662 returns E_UNEXPECTED (0x8000FFFF) when any of the four " +
                  "checksum blocks in the configuration is wrong; the exported wrapper then returns -1.",
        LikelyCauses = new()
        {
            "The feature-report read returned 0x00/0xFF/stale data instead of configuration bytes, so the checksum checks failed.",
            "SunplusIT_6662.dll ignores the BOOL result of HidD_GetFeature inside its block reader. A disconnect or control-transfer failure during the read therefore appears as a checksum error (UI-083) rather than a clear disconnect message.",
            "The mouse is in a mode/firmware whose config layout differs from the 6662 layout (wrong transport marker or layout version).",
            "The stored configuration is actually corrupt (for example an interrupted write or failed flash update).",
            "Another program is sending vendor feature reports concurrently, interleaving request/response chunks.",
        },
        NextSteps = new()
        {
            "Close other mouse utilities and scan again in Havit Open; the scan details show the exact Win32 status of each read step.",
            "Reconnect the mouse and avoid moving it during the read.",
            "If checksums fail on valid-looking data, save the backup and report from Help & details and compare the stored and calculated checksum bytes.",
            "If the tool reports a real transfer error (Win32 1167/31/121), fix the USB connection first: the vendor tool would mislabel that failure as UI-083.",
        }
    };

    public static IReadOnlyList<ErrorCodeInfo> OriginalUiMessages { get; } = new[] { Ui081, Ui082, Ui083 };

    public static ErrorCodeInfo ExplainWin32(int error)
    {
        string name = NativeWin32.GetName(error);
        var info = new ErrorCodeInfo
        {
            Code = $"WIN32-{error}",
            Title = $"{name} ({error})",
            OriginalMessageId = "*081 / *082 / *083 (depending on when it happens)",
            OriginalMessage = "Any of the vendor tool's generic connection/read-write messages; the Win32 code itself is discarded by SunplusIT_6662.dll.",
            Source = "GetLastError() after CreateFileW / HidD_SetFeature / HidD_GetFeature; the vendor DLL never surfaces this value.",
        };

        switch (error)
        {
            case 0:
                info.Meaning = "No Win32 error was reported. The API call still returned FALSE.";
                info.LikelyCauses.Add("HidD_*Feature failed without setting a thread error (or the error was already cleared).");
                info.NextSteps.Add("Reconnect the mouse and check whether a synchronous control transfer succeeds on a second attempt.");
                break;
            case 1:
                info.Meaning = "The HID request or function is not supported by the device/driver.";
                info.LikelyCauses.Add("Wrong HID interface/collection was opened.");
                info.LikelyCauses.Add("The firmware does not implement report ID 0x40/0x41 on this collection.");
                info.NextSteps.Add("Check Device Manager and scan again; a valid control collection must report an 8-byte feature report.");
                break;
            case 2:
                info.Meaning = "The device interface path no longer exists. The mouse was removed, reset, or went to sleep.";
                info.LikelyCauses.Add("USB disconnect or re-enumeration between enumeration and open/transfer.");
                info.NextSteps.Add("Reconnect the mouse and retry; if it recurs, change the USB port/hub.");
                break;
            case 3:
                info.Meaning = "The device interface path is invalid.";
                info.LikelyCauses.Add("A stale device path was used after the mouse re-enumerated.");
                info.NextSteps.Add("Scan again in Havit Open so it enumerates a fresh device path.");
                break;
            case 5:
                info.Meaning = "Access to the HID collection was denied.";
                info.LikelyCauses.Add("Another process opened the vendor collection exclusively or with incompatible sharing.");
                info.LikelyCauses.Add("The collection is a system keyboard/mouse collection, which Windows normally denies to GENERIC_READ|GENERIC_WRITE opens (common in the 'list' inventory; not an error for those interfaces).");
                info.LikelyCauses.Add("Device policy blocks raw HID access.");
                info.NextSteps.Add("If this is the vendor control collection: close the official MS967 tool and any other mouse/HID utility, then retry.");
                info.NextSteps.Add("Try running Havit Open as the same (non-elevated) user that owns the desktop session.");
                break;
            case 6:
                info.Meaning = "The HID handle is invalid or was closed.";
                info.LikelyCauses.Add("The mouse was disconnected/reset after the handle was opened.");
                info.LikelyCauses.Add("The device object was removed by a driver reload.");
                info.NextSteps.Add("Reconnect the mouse and scan again in Havit Open.");
                break;
            case 21:
                info.Meaning = "The device is not ready.";
                info.LikelyCauses.Add("The mouse is still initializing after plug-in or is resuming from sleep.");
                info.NextSteps.Add("Wait a few seconds, move the mouse to wake it, then retry.");
                break;
            case 23:
                info.Meaning = "A CRC/data error occurred on the USB transfer.";
                info.LikelyCauses.Add("Noisy USB link, bad cable, or unpowered hub.");
                info.NextSteps.Add("Use a different cable and a rear motherboard port; retry.");
                break;
            case 31:
                info.Meaning = "A general device I/O failure occurred (often a stalled control endpoint or failed USB transaction).";
                info.LikelyCauses.Add("The firmware rejected or stalled the feature report.");
                info.LikelyCauses.Add("The device reset mid-transfer.");
                info.LikelyCauses.Add("Loose cable or unpowered hub.");
                info.NextSteps.Add("Reconnect the mouse, close other vendor tools, and retry in a different USB port.");
                break;
            case 32:
                info.Meaning = "The device is in use by another process and cannot be shared.";
                info.LikelyCauses.Add("A vendor utility opened the collection without FILE_SHARE_READ|FILE_SHARE_WRITE.");
                info.NextSteps.Add("Close all mouse utilities and retry.");
                break;
            case 50:
                info.Meaning = "The request is not supported by the HID driver/device.";
                info.LikelyCauses.Add("The selected collection does not support feature reports (or lacks report ID 0x40/0x41).");
                info.LikelyCauses.Add("The mouse is a plain HID mouse without the vendor control collection.");
                info.NextSteps.Add("Check the interface list in a saved scan report; a valid control collection must have FeatureReportByteLength == 8.");
                break;
            case 57:
                info.Meaning = "The device has been removed.";
                info.LikelyCauses.Add("USB unplug, reset, or sleep.");
                info.NextSteps.Add("Reconnect and retry.");
                break;
            case 87:
                info.Meaning = "An invalid parameter was passed to the HID API.";
                info.LikelyCauses.Add("Wrong report size or report ID; the vendor protocol requires exactly 8-byte feature reports.");
                info.NextSteps.Add("Report this as a tool bug with the interface table and raw exchange trace.");
                break;
            case 1167:
                info.Meaning = "The device is not connected (ERROR_DEVICE_NOT_CONNECTED).";
                info.LikelyCauses.Add("The mouse was unplugged or re-enumerated between the handshake and this transfer.");
                info.LikelyCauses.Add("The interface is present in SetupAPI but its HID collection is not active.");
                info.NextSteps.Add("Reconnect the mouse, wake it, and scan again in Havit Open.");
                break;
            case 1168:
                info.Meaning = "The element was not found (ERROR_NOT_FOUND).";
                info.LikelyCauses.Add("The HID top-level collection was removed or changed.");
                info.NextSteps.Add("Reconnect the mouse and retry.");
                break;
            case 121:
                info.Meaning = "The semaphore timeout expired (USB transfer did not complete in time).";
                info.LikelyCauses.Add("The mouse firmware is hung or busy.");
                info.LikelyCauses.Add("The control endpoint stalled.");
                info.LikelyCauses.Add("USB power management suspended the device.");
                info.NextSteps.Add("Unplug/replug the mouse, move it to wake it, and try another USB port. If the device still times out, the vendor tool would usually show UI-083 or UI-082.");
                break;
            case 122:
                info.Meaning = "The supplied report buffer was too small.";
                info.LikelyCauses.Add("The HID collection's feature report length is not 8 bytes.");
                info.NextSteps.Add("Check the interface properties in the saved scan report.");
                break;
            default:
                info.Meaning = "A Win32/USB I/O error occurred while accessing the HID collection.";
                info.LikelyCauses.Add("USB disconnect, device reset, access conflict, or a stalled control transfer.");
                info.NextSteps.Add("Reconnect the mouse, close other HID tools, and search the Win32 error code.");
                break;
        }

        return info;
    }

    public static DiagnosticFinding FindingFrom(ErrorCodeInfo info, string severity, string? technical = null)
    {
        return new DiagnosticFinding
        {
            Id = info.Code,
            Severity = severity,
            Title = info.Title,
            Explanation = info.Meaning,
            LikelyCauses = info.LikelyCauses.ToList(),
            NextSteps = info.NextSteps.ToList(),
            OriginalMessageId = info.OriginalMessageId,
            OriginalMessage = info.OriginalMessage,
            Technical = technical
        };
    }

    public static DiagnosticFinding NoDeviceFinding(ushort vid, ushort pid, IReadOnlyList<HidInterfaceInfo> allInterfaces, int? lastWin32Error)
    {
        var info = Ui081;
        var finding = FindingFrom(info, "error");
        finding.Technical = $"Enumerated {allInterfaces.Count} HID interfaces. None matched VID {vid:X4} PID {pid:X4} with FeatureReportByteLength == 8.";

        var sameVid = allInterfaces.Where(i => i.VendorId == vid).ToList();
        var samePid = allInterfaces.Where(i => i.ProductId == pid).ToList();
        if (sameVid.Count > 0)
        {
            finding.Explanation += $" {sameVid.Count} interface(s) share VID {vid:X4} but have a different PID or feature length.";
            finding.Technical += " Same-VID interfaces: " + string.Join("; ", sameVid.Select(i => i.DescribeShort()));
        }
        if (samePid.Count > 0)
        {
            finding.Technical += " Same-PID interfaces: " + string.Join("; ", samePid.Select(i => i.DescribeShort()));
        }
        if (lastWin32Error is int win32)
        {
            var w = ExplainWin32(win32);
            finding.Technical += $" CreateFileW last error on matching attempt: {w.Title}.";
            if (win32 == 5)
            {
                finding.LikelyCauses.Insert(0, "A matching control interface exists but CreateFileW was denied (Win32 5). Close the vendor tool and retry.");
                finding.NextSteps.Insert(0, "Close any program currently using the mouse's vendor HID collection, then retry.");
            }
        }
        return finding;
    }

    public static DiagnosticFinding InterfaceShapeFinding(IReadOnlyList<HidInterfaceInfo> matchingVidPid)
    {
        var finding = FindingFrom(Ui081, "error");
        finding.Title = "Matching VID/PID present, but no 8-byte vendor feature collection";
        finding.Explanation =
            $"The configured VID/PID was found ({matchingVidPid.Count} HID interface(s)), but none has FeatureReportByteLength == 8. " +
            "SunplusIT_6662.dll only accepts a collection whose FeatureReportByteLength is 8, whose VendorID matches and whose ProductID matches. " +
            "Without that collection InitMCUDevice_6662 fails and the vendor UI shows *081. " +
            "Typical reasons: the device is a plain mouse/keyboard collection, it is in a boot/standard mode, the firmware/driver differs, or the vendor control collection did not enumerate.";
        finding.LikelyCauses.Clear();
        finding.NextSteps.Clear();
        finding.LikelyCauses.Add("A standard mouse or keyboard collection was matched (usage page 1), not the vendor control collection.");
        finding.LikelyCauses.Add("The device is in a different mode (try the office/game mode key combination printed in the manual).");
        finding.LikelyCauses.Add("Windows failed to start the vendor HID collection; check Device Manager for a warning icon.");
        finding.LikelyCauses.Add("The connected Havit device uses different firmware/protocol or different IDs than the 6662 tool.");
        finding.NextSteps.Add("Replug the device, switch it out of boot/standard mode, and scan again.");
        finding.NextSteps.Add("Check Device Manager under Human Interface Devices and Mice and other pointing devices.");
        finding.NextSteps.Add("Havit Open looks for a vendor-defined collection (usage page >= FF00) with feature length 8 under 1BCF:08B8.");
        finding.NextSteps.Add("If the mouse uses different USB IDs, save a scan report and include the HID interface list in a bug report.");
        finding.Technical = string.Join("; ", matchingVidPid.Select(i =>
            $"index {i.Index}: {i.DescribeShort()} (RW open error: {i.ReadWriteOpenError?.ToString() ?? "none"})"));
        return finding;
    }

    public static DiagnosticFinding HandshakeSetFailed(HandshakeResult hs)
    {
        var win = ExplainWin32(hs.SetFeatureError);
        var finding = FindingFrom(win, "error",
            $"HidD_SetFeature(8 bytes) failed while sending handshake command 0x0D: {Convert.ToHexString(hs.Request)}. " + Ui081.Meaning);
        finding.Title = "Handshake write failed - " + win.Title;
        finding.OriginalMessageId = "*081 (or *082 if it happened after a working connection)";
        finding.OriginalMessage = $"{Ui081Text} / {Ui082Text}";
        finding.NextSteps.Insert(0, "Reconnect the mouse and close any other mouse configuration utility before retrying.");
        return finding;
    }

    public static DiagnosticFinding HandshakeGetFailed(HandshakeResult hs)
    {
        var win = ExplainWin32(hs.GetFeatureError);
        var finding = FindingFrom(win, "error",
            $"HidD_GetFeature(8 bytes) failed while reading the handshake response to command 0x0D. " + Ui081.Meaning);
        finding.Title = "Handshake read failed - " + win.Title;
        finding.OriginalMessageId = "*081 (or *082 if it happened after a working connection)";
        finding.OriginalMessage = $"{Ui081Text} / {Ui082Text}";
        finding.NextSteps.Insert(0, "Reconnect the mouse, wake it, and close other mouse utilities before retrying.");
        return finding;
    }

    public static DiagnosticFinding HandshakeNoAck(HandshakeResult hs)
    {
        var info = Ui081;
        var finding = FindingFrom(info, "error",
            $"Handshake request {Convert.ToHexString(hs.Request)} returned {Convert.ToHexString(hs.Response)}; " +
            $"expected response[1] == 0x5A, got 0x{hs.StatusByte:X2}.");
        finding.Title = $"Handshake was not acknowledged (status 0x{hs.StatusByte:X2})";
        finding.Explanation =
            "The control interface accepted the feature report, but its reply did not contain the 0x5A acknowledgement byte. " +
            "The vendor DLL's FUN_100069D0 treats any status other than 0x5A as a fatal initialization error and returns E_FAIL (0x80004005), " +
            "which the exported InitMCUDevice_6662 wrapper turns into -1; the vendor UI then reports *081. " +
            "The raw reply is shown above: all-zero or all-0xFF replies usually mean the mouse did not process the request or this is not its vendor command collection.";
        finding.LikelyCauses.Add("The selected interface is not the mouse's active vendor command collection (wrong collection/report ID).");
        finding.LikelyCauses.Add("The mouse firmware is in a different mode, bootloader, or protocol revision that does not answer command 0x0D.");
        finding.LikelyCauses.Add("A previous transfer stalled or the device is asleep/busy; try waking it or replugging.");
        finding.LikelyCauses.Add("Another application is interleaving feature transfers and consumed the response.");
        finding.NextSteps.Add("Close the official MS967 tool and other HID utilities, replug the mouse, and retry.");
        finding.NextSteps.Add("Inspect the raw reply: 00..00 or FF..FF indicates no command processing rather than a data error.");
        finding.NextSteps.Add("If reply[0] != 0x41, Windows returned a different report ID; capture the raw exchange for a bug report.");
        if (hs.Response.All(b => b == 0x00))
        {
            finding.Technical = "Reply was all zeroes. With HidD_GetFeature failing, the vendor DLL also leaves its reply buffer zeroed and then fails the 0x5A test; Havit Open reports the actual GetFeature result separately.";
        }
        else if (hs.Response.All(b => b == 0xFF))
        {
            finding.Technical = "Reply was all 0xFF (erased flash / unsupported GET_FEATURE reply).";
        }
        return finding;
    }

    public static DiagnosticFinding FramedHandshakeFinding(HandshakeResult hs)
    {
        return new DiagnosticFinding
        {
            Id = "PROTO-HANDSHAKE-FRAMED",
            Severity = "info",
            Title = "Mouse acknowledged with the framed handshake reply layout",
            Explanation =
                $"The mouse replied {Convert.ToHexString(hs.Response)} to handshake command 0x0D. " +
                "This is the framed reply layout observed on live hardware: response[1] = 0x83 (inferred type/length prefix for three fields), " +
                $"response[2] = 0x{hs.StatusByte:X2} (ACK), response[3] = 0x{hs.ModeByte:X2} (transport mode), " +
                $"response[4] = 0x{hs.ReportLengthByte ?? 0:X2} (feature-report length). " +
                "SunplusIT_6662.dll only checks response[1] for 0x5A, so with this firmware the vendor DLL's handshake fails and the official UI reports *081 " +
                "\"No device detected, please check the device status\" even though the mouse is present and answers configuration reads. " +
                "Havit Open recognizes this reply and continues with the read-only configuration read.",
            OriginalMessageId = "*081 in the official tool",
            OriginalMessage = Ui081Text,
            LikelyCauses =
            {
                "Mouse firmware uses a newer framed handshake reply than the installed vendor DLL understands.",
                "The device still uses the same 0x09 read command and 2048-byte configuration layout."
            },
            NextSteps =
            {
                "No action is needed; Havit Open continues to the checksum-validated configuration read.",
                "If the official MS967 tool shows *081 while this tool can read the mouse, this handshake-format mismatch is the reason."
            },
            Technical = $"Request {Convert.ToHexString(hs.Request)} -> {Convert.ToHexString(hs.Response)}; framed ACK at response[2], mode at response[3], length at response[4]."
        };
    }

    public static DiagnosticFinding UnknownModeFinding(HandshakeResult hs)
    {
        return new DiagnosticFinding
        {
            Id = "PROTO-UNKNOWN-MODE",
            Severity = "warning",
            Title = $"Handshake acknowledged, but mode byte 0x{hs.ModeByte:X2} is unknown",
            Explanation = "The mouse returned 0x5A, so Havit Open considers initialization successful. The vendor DLL only recognizes " +
                          "mode 0x80 (Flash) and 0xC0 (I2C) for logging; it still continues with the read. The configuration read is attempted anyway.",
            OriginalMessageId = "*083 (if the following read fails)",
            OriginalMessage = Ui083Text,
            LikelyCauses = { "Newer/different firmware with another transport marker.", "Transient/corrupted response byte." },
            NextSteps = { "Check whether the following configuration read passes its checksums.", "Save the raw exchange and configuration dump for comparison." }
        };
    }

    public static DiagnosticFinding ReadSetFailed(ConfigReadResult rr)
    {
        int err = rr.FirstTransferError ?? 0;
        var win = ExplainWin32(err);
        var finding = FindingFrom(win, "error",
            $"HidD_SetFeature failed while sending read-memory command 0x09 (address 0, length 0x800): {win.Title}. " +
            "The vendor DLL maps this to E_FAIL and the UI typically shows *083 (or *082 if the device vanished).");
        finding.Title = "Config read request failed - " + win.Title;
        finding.OriginalMessageId = "*083 / *082";
        finding.OriginalMessage = $"{Ui083Text} / {Ui082Text}";
        return finding;
    }

    public static DiagnosticFinding ReadGetFailed(ConfigReadResult rr)
    {
        int err = rr.FirstTransferError ?? 0;
        var win = ExplainWin32(err);
        var finding = FindingFrom(win, "error",
            $"Read request was accepted, but HidD_GetFeature failed at payload chunk {rr.FailedChunkIndex} " +
            $"({rr.ChunksCompleted}/{rr.ChunksRequested} chunks completed, {rr.BytesRead} bytes read).");
        finding.Title = $"Config payload read failed at chunk {rr.FailedChunkIndex} - {win.Title}";
        finding.OriginalMessageId = "*083 / *082";
        finding.OriginalMessage = $"{Ui083Text} / {Ui082Text}";
        finding.Explanation +=
            " Important: the vendor DLL's block reader (FUN_100087C0) ignores the BOOL returned by HidD_GetFeature. " +
            "It keeps copying its zeroed/stale buffer and only notices at the checksum stage, so this exact failure is reported by the official tool as *083 " +
            "\"The Device Reads And Writes Abnormally\" even when the real problem is a disconnect or stalled transfer. " +
            "Havit Open stops at the first failed chunk and shows the real Win32 status.";
        finding.NextSteps.Insert(0, "Fix the USB connection first: replug the mouse into a rear port, wake it, and close other mouse tools.");
        return finding;
    }

    public static DiagnosticFinding ChecksumFailed(ChecksumReport report, ParsedConfig? parsed)
    {
        var bad = report.Blocks.Where(b => !b.Ok).ToList();
        var finding = FindingFrom(Ui083, "error");
        finding.Title = $"{bad.Count} configuration checksum block(s) failed";
        finding.Technical = string.Join("; ", bad.Select(b =>
            $"{b.Name} [{b.Range}] stored 0x{b.Stored:X2} at 0x{b.StoredOffset:X3}, calculated 0x{b.Calculated:X2}"));
        finding.Explanation +=
            " The 2048-byte configuration is protected by four independent (sum of bytes XOR 0x5A) checksums. " +
            $"Failed here: {string.Join(", ", bad.Select(b => $"{b.Name} ({b.Range})"))}. " +
            "The vendor driver returns E_UNEXPECTED (0x8000FFFF) on the first mismatch. If the data is all 0x00/0xFF, or the mouse was disconnected mid-read, " +
            "the real cause is transport-level; otherwise the stored configuration may be damaged.";
        if (parsed is not null && parsed.TransportMarkerByte == 0xE0)
        {
            finding.Technical += "; config[0x12D] == 0xE0 marks an I2C-layout image.";
        }
        if (parsed is not null && parsed.ProductStringLooksCorrupt && bad.Any(b => b.StoredOffset == 0xA3))
        {
            finding.Explanation +=
                " Block 0 also contains the 16-byte product-name field at 0x6F..0x7E, and that field contains non-printable/overwritten bytes " +
                $"(raw: {parsed.ProductStringRawHex}). A partial overwrite of the name area (for example via the vendor DLL's overlapping combo-key storage at 0x7B..0x7E) is a likely cause of the block 0 mismatch.";
            finding.LikelyCauses.Insert(0, "The product-name bytes at 0x6F..0x7E were partially overwritten without recomputing block 0's checksum.");
        }
        return finding;
    }

    public static DiagnosticFinding ChecksumMismatchFinding(string toolMessage, string originalMessage)
    {
        var finding = FindingFrom(Ui083, "warning");
        finding.Title = toolMessage;
        finding.Explanation = originalMessage;
        return finding;
    }
}
