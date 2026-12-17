using HavitMs967.Config;
using HavitMs967.Hid;
using HavitMs967.Protocol;

namespace HavitMs967.Diagnostics;

public sealed class TargetSelection
{
    public ushort VendorId { get; set; }
    public ushort ProductId { get; set; }
    public string DeviceLabel { get; set; } = "Havit MS967 gaming mouse (SunplusIT 6662 protocol)";
    public string? RequestedPath { get; set; }
    public string ExpectedShape { get; set; } = "HID collection with VID/PID match and FeatureReportByteLength == 8";
    public string VendorIdHex => $"0x{VendorId:X4}";
    public string ProductIdHex => $"0x{ProductId:X4}";
}

public sealed class InspectionOptions
{
    public ushort VendorId { get; set; } = 0x1BCF;
    public ushort ProductId { get; set; } = 0x08B8;
    public string? DevicePath { get; set; }
    public string? DumpPath { get; set; }
    public bool Trace { get; set; }
}

public sealed class InspectionReport
{
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.Now;
    public string Tool { get; set; } = "Havit Open 2.0.0 (read-only scan)";
    public string AccessMode { get; set; } = "read-only";
    public TargetSelection Target { get; set; } = new();
    public bool Success { get; set; }
    public string Outcome { get; set; } = "";
    public int ExitCode { get; set; }
    public HidInterfaceInfo? SelectedInterface { get; set; }
    public List<HidInterfaceInfo> TargetInterfaces { get; set; } = new();
    public List<HidInterfaceInfo> NearMatches { get; set; } = new();
    public HandshakeResult? Handshake { get; set; }
    public ConfigReadResult? ConfigRead { get; set; }
    public ChecksumReport? Checksums { get; set; }
    public ParsedConfig? Config { get; set; }
    public string? DumpPath { get; set; }
    public string? DumpSha256 { get; set; }
    public List<DiagnosticFinding> Findings { get; set; } = new();
    public List<FeatureTransfer>? RawTrace { get; set; }
}

public static class Inspector
{
    public static InspectionReport Inspect(InspectionOptions options)
    {
        bool isDefaultTarget = options.VendorId == 0x1BCF && options.ProductId == 0x08B8;
        var report = new InspectionReport
        {
            Target = new TargetSelection
            {
                VendorId = options.VendorId,
                ProductId = options.ProductId,
                DeviceLabel = isDefaultTarget
                    ? "Havit MS967 gaming mouse (SunplusIT 6662 protocol)"
                    : "Custom HID target (SunplusIT 6662 protocol probe)",
                RequestedPath = options.DevicePath
            }
        };

        List<HidInterfaceInfo> all = HidEnumerator.EnumeratePresent();
        List<HidInterfaceInfo> matching;

        if (!string.IsNullOrWhiteSpace(options.DevicePath))
        {
            matching = all.Where(i => string.Equals(i.DevicePath, options.DevicePath, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matching.Count == 0)
            {
                report.NearMatches = all.Where(i => i.UsagePage == 1 && i.Usage == 2 || i.IsVendorDefined)
                    .Take(16).ToList();
                var f = ErrorExplainer.FindingFrom(ErrorExplainer.Ui081, "error",
                    $"The explicitly requested device path is not present: {options.DevicePath}");
                f.Title = "Requested HID interface path is not present";
                f.Explanation = "SetupAPI did not return the supplied device path. The mouse may have been unplugged or re-enumerated, or the path belongs to another machine/session.";
                f.NextSteps.Insert(0, "Scan again in Havit Open so it picks the current control interface automatically.");
                report.Findings.Add(f);
                Finish(report, false, "path-not-found", 2);
                return report;
            }
        }
        else
        {
            matching = all.Where(i => i.VendorId == options.VendorId && i.ProductId == options.ProductId).ToList();
        }

        if (matching.Count == 0)
        {
            report.NearMatches = all
                .Where(i => i.VendorId == options.VendorId ||
                            (i.UsagePage == 1 && i.Usage == 2) ||
                            i.IsVendorDefined)
                .Take(20)
                .ToList();

            report.Findings.Add(ErrorExplainer.NoDeviceFinding(options.VendorId, options.ProductId, all, null));
            Finish(report, false, "no-device", 2);
            return report;
        }

        report.TargetInterfaces = matching;

        List<HidInterfaceInfo> controls = matching
            .Where(i => i.FeatureReportByteLength == ProtocolConstants.FeatureReportLength)
            .OrderByDescending(i => i.IsVendorDefined)
            .ThenBy(i => i.Index)
            .ToList();

        if (controls.Count == 0)
        {
            report.Findings.Add(ErrorExplainer.InterfaceShapeFinding(matching));
            Finish(report, false, "no-control-interface", 3);
            return report;
        }

        HidInterfaceInfo selected = controls[0];
        report.SelectedInterface = selected;

        if (!HidDevice.TryOpen(selected.DevicePath, out HidDevice? device, out int openError) || device is null)
        {
            var info = ErrorExplainer.ExplainWin32(openError);
            var finding = ErrorExplainer.FindingFrom(info, "error",
                $"CreateFileW(GENERIC_READ|GENERIC_WRITE, share READ|WRITE, OPEN_EXISTING) failed for {selected.DevicePath}: {info.Title}.");
            finding.OriginalMessageId = "*081 (during startup) / *082 (if it worked before)";
            finding.OriginalMessage = $"{ErrorExplainer.Ui081Text} / {ErrorExplainer.Ui082Text}";
            finding.Explanation += " The vendor DLL ignores the CreateFileW error and simply keeps scanning, so the UI only shows a generic no-device/disconnected message.";
            finding.NextSteps.Insert(0, "Close the official MS967 utility and any other HID tool, replug the mouse, then retry.");
            report.Findings.Add(finding);
            Finish(report, false, "open-failed", 4);
            return report;
        }

        using (device)
        {
            var protocol = new Sunplus6662Protocol(device);
            var trace = options.Trace ? new List<FeatureTransfer>() : null;

            HandshakeResult handshake = protocol.Handshake(trace);
            report.Handshake = handshake;

            if (!handshake.SetFeatureOk)
            {
                report.Findings.Add(ErrorExplainer.HandshakeSetFailed(handshake));
                report.RawTrace = trace;
                Finish(report, false, "handshake-write-failed", 5);
                return report;
            }
            if (!handshake.GetFeatureOk)
            {
                report.Findings.Add(ErrorExplainer.HandshakeGetFailed(handshake));
                report.RawTrace = trace;
                Finish(report, false, "handshake-read-failed", 6);
                return report;
            }
            if (!handshake.Acknowledged)
            {
                report.Findings.Add(ErrorExplainer.HandshakeNoAck(handshake));
                report.RawTrace = trace;
                Finish(report, false, "handshake-no-ack", 7);
                return report;
            }
            if (handshake.ReplyFormat == HandshakeReplyFormat.Framed)
            {
                report.Findings.Add(ErrorExplainer.FramedHandshakeFinding(handshake));
            }
            if (handshake.Mode == TransportMode.Unknown)
            {
                report.Findings.Add(ErrorExplainer.UnknownModeFinding(handshake));
            }

            ConfigReadResult read = protocol.ReadConfig(trace);
            report.ConfigRead = read;

            if (!read.Succeeded)
            {
                if (read.FailedChunkIndex is null)
                {
                    report.Findings.Add(ErrorExplainer.ReadSetFailed(read));
                    Finish(report, false, "read-request-failed", 8);
                }
                else
                {
                    report.Findings.Add(ErrorExplainer.ReadGetFailed(read));
                    Finish(report, false, "read-payload-failed", 9);
                }
                report.RawTrace = trace;
                return report;
            }

            ChecksumReport checksums = Sunplus6662Protocol.ValidateConfig(read.Data);
            report.Checksums = checksums;
            ParsedConfig parsed = DeviceConfigParser.Parse(read.Data);
            report.Config = parsed;

            if (read.UnexpectedReportHeaderSeen)
            {
                report.Findings.Add(new DiagnosticFinding
                {
                    Id = "PROTO-REPORT-ID",
                    Severity = "info",
                    Title = "Some GET_FEATURE replies did not echo report ID 0x41 in byte 0",
                    Explanation = "The driver ignores byte 0 of each feature reply and only consumes bytes 1..7. The configuration still parsed, but the raw trace should be reviewed if the device behaves unusually.",
                    NextSteps = { "Save a scan report from Help & details and review the raw trace for chunks with a different header byte." }
                });
            }

            // Run the data-quality cross-checks even when a checksum block failed:
            // they often identify what is wrong (for example an overwritten product
            // name field inside the failed block).
            AddCrossChecks(report, selected, handshake, parsed);

            if (!checksums.AllOk)
            {
                report.Findings.Add(ErrorExplainer.ChecksumFailed(checksums, parsed));
                TryDump(options.DumpPath, read.Data, report, addFailureFinding: true);
                report.RawTrace = trace;
                Finish(report, false, "checksum-failed", 10);
                return report;
            }

            TryDump(options.DumpPath, read.Data, report, addFailureFinding: false);

            report.Findings.Insert(0, new DiagnosticFinding
            {
                Id = "HID-OK",
                Severity = "info",
                Title = "Mouse responded and its configuration is valid",
                Explanation = $"Handshake acknowledged (0x5A), transport mode {handshake.Mode}, read {read.BytesRead}/{read.RequestedLength} bytes in {read.ChunksCompleted} chunks, and all four checksum blocks passed.",
                Technical = $"Handshake response {Convert.ToHexString(handshake.Response)}; config SHA-256 {parsed.RawConfigSha256}."
            });

            report.RawTrace = trace;
            Finish(report, true, "ok", 0);
            return report;
        }
    }

    private static void AddCrossChecks(InspectionReport report, HidInterfaceInfo selected, HandshakeResult hs, ParsedConfig parsed)
    {
        if (parsed.HeaderVendorId != selected.VendorId || parsed.HeaderProductId != selected.ProductId)
        {
            report.Findings.Add(new DiagnosticFinding
            {
                Id = "CFG-VIDPID-MISMATCH",
                Severity = "warning",
                Title = "Configuration header VID/PID differs from the HID interface",
                Explanation = $"HID interface reports {selected.VendorId:X4}:{selected.ProductId:X4}, while config bytes 0..3 contain {parsed.HeaderVendorId:X4}:{parsed.HeaderProductId:X4}. The vendor DLL overwrites its VID/PID fields with the configured values after parsing, so it does not treat this as an error, but it can indicate a cross-flashed or generic config image.",
                Technical = $"config[0x00..0x03] = {parsed.Raw[0]:X2} {parsed.Raw[1]:X2} {parsed.Raw[2]:X2} {parsed.Raw[3]:X2}",
                NextSteps = { "Verify the dump against the device; if the mouse works, this is informational." }
            });
        }

        bool markerI2C = parsed.TransportMarkerByte == 0xE0;
        bool handshakeI2C = hs.Mode == TransportMode.I2C;
        if ((hs.Mode == TransportMode.Flash || hs.Mode == TransportMode.I2C) && markerI2C != handshakeI2C)
        {
            report.Findings.Add(new DiagnosticFinding
            {
                Id = "CFG-TRANSPORT-MISMATCH",
                Severity = "warning",
                Title = "Transport marker in configuration does not match handshake mode",
                Explanation = $"Handshake reported {hs.Mode} (mode byte 0x{hs.ModeByte:X2}), while config[0x12D] = 0x{parsed.TransportMarkerByte:X2} marks {(markerI2C ? "I2C" : "Flash")} (0xE0 means I2C). The vendor driver records both separately and does not fail on a mismatch; some firmware revisions keep config[0x12D] at 0x00 even when the handshake reports I2C, so treat this as informational unless reads or checksums fail.",
                Technical = "FUN_100069D0 maps the handshake mode byte to Flash/I2C; FUN_10005200 maps config[0x12D] == 0xE0 to I2C."
            });
        }

        if (parsed.ProductStringLooksCorrupt)
        {
            report.Findings.Add(new DiagnosticFinding
            {
                Id = "CFG-PRODUCT-STRING",
                Severity = "warning",
                Title = "Product-name field contains non-printable or overwritten bytes",
                Explanation =
                    $"The 16-byte product-name field at 0x6F..0x7E should hold readable ASCII, but its raw bytes are {parsed.ProductStringRawHex}. " +
                    "It contains control bytes and/or non-zero data after the NUL terminator, which usually means the name area was partially overwritten; " +
                    "the decoded text is shown in section 5 with escapes. Note that the vendor DLL's combo-key getter also reads 4-byte records starting at 0x7B, " +
                    "overlapping the last four bytes of this name field. Because the field lies inside checksum block 0 (0x000..0x0A2), " +
                    "such an overwrite also breaks block 0's stored checksum unless the writer updated it.",
                Technical = $"config[0x6F..0x7E] = {parsed.ProductStringRawHex}",
                NextSteps =
                {
                    "Compare the raw field with the vendor template; if block 0's checksum failed, this field is the likely trigger.",
                    "Factory restore can write a clean factory name and configuration back to the mouse."
                }
            });
        }

        if (parsed.DpiStageCountRaw > 8)
        {
            report.Findings.Add(new DiagnosticFinding
            {
                Id = "CFG-DPI-COUNT",
                Severity = "warning",
                Title = "DPI stage count is outside the documented 1..8 range",
                Explanation = $"config[0x2B] + 1 = {parsed.DpiStageCountRaw}. The driver accepts up to 8 nibble-packed CPI values; the UI combo box exposes 1..7 stages.",
                Technical = $"config[0x2B] = 0x{parsed.Raw[0x2B]:X2}"
            });
        }

        int effectiveStages = Math.Clamp(parsed.DpiStageCountRaw, 1, 8);
        if (parsed.ActiveDpiStageRaw < 1 || parsed.ActiveDpiStageRaw > effectiveStages)
        {
            report.Findings.Add(new DiagnosticFinding
            {
                Id = "CFG-ACTIVE-DPI",
                Severity = "warning",
                Title = "Active DPI stage index is outside the enabled stage range",
                Explanation = $"config[0xA6] + 1 = {parsed.ActiveDpiStageRaw}, but only {effectiveStages} stage(s) are enabled.",
                Technical = $"config[0xA6] = 0x{parsed.Raw[0xA6]:X2}"
            });
        }
    }

    private static void TryDump(string? dumpPath, byte[] data, InspectionReport report, bool addFailureFinding)
    {
        if (string.IsNullOrWhiteSpace(dumpPath))
        {
            return;
        }

        try
        {
            string full = Path.GetFullPath(dumpPath);
            string? dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllBytes(full, data);
            report.DumpPath = full;
            report.DumpSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
        }
        catch (Exception ex)
        {
            report.Findings.Add(new DiagnosticFinding
            {
                Id = "DUMP-FAILED",
                Severity = addFailureFinding ? "error" : "warning",
                Title = "Could not write configuration dump",
                Explanation = ex.Message,
                Technical = $"Path: {dumpPath}",
                NextSteps =
                {
                    "Use a writable folder such as Documents, or save the backup from Help & details."
                }
            });
        }
    }

    private static void Finish(InspectionReport report, bool success, string outcome, int exitCode)
    {
        report.Success = success;
        report.Outcome = outcome;
        report.ExitCode = exitCode;
    }
}
