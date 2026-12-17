#if DEBUG
using System.IO;
using HavitMs967.Config;
using HavitMs967.Diagnostics;
using HavitMs967.Hid;
using HavitMs967.Protocol;

namespace HavitOpen;

/// <summary>
/// Debug-build-only UI preview built from a saved 2048-byte configuration dump.
/// It never opens or writes to hardware; Release builds do not compile it.
/// Usage: HavitOpen.exe --dev-preview path\to\config.bin
/// </summary>
internal static class DevPreview
{
    public static InspectionReport Build(string configPath, bool framed = true)
    {
        byte[] data = File.ReadAllBytes(configPath);
        ParsedConfig cfg = DeviceConfigParser.Parse(data);
        ChecksumReport checksums = cfg.Checksums;

        var handshake = new HandshakeResult
        {
            SetFeatureOk = true,
            GetFeatureOk = true,
            Acknowledged = true,
            ReplyFormat = framed ? HandshakeReplyFormat.Framed : HandshakeReplyFormat.Legacy,
            Mode = TransportMode.I2C,
            ModeByte = ProtocolConstants.ModeI2C,
            StatusByte = ProtocolConstants.Ack,
            Request = Sunplus6662Protocol.BuildSetCommand(ProtocolConstants.CmdHandshake, 0, 0, 0, 0, 0),
            Response = framed
                ? new byte[] { 0x41, 0x83, 0x5A, 0xC0, 0x08, 0x00, 0x00, 0x00 }
                : new byte[] { 0x41, 0x5A, 0xC0, 0x00, 0x00, 0x00, 0x00, 0x00 },
            ReportLengthByte = framed ? (byte)8 : null
        };
        handshake.Payload = handshake.Response[1..8];

        var iface = new HidInterfaceInfo
        {
            Index = 0,
            DevicePath = @"\\?\hid#vid_1bcf&pid_08b8&mi_01&col04#dev-preview",
            VendorId = 0x1BCF,
            ProductId = 0x08B8,
            VersionNumber = 0x0100,
            UsagePage = 0xFF00,
            Usage = 0x0001,
            FeatureReportByteLength = 8,
            InputReportByteLength = 4,
            Manufacturer = "SunplusIT",
            Product = "HID Gaming mouse"
        };

        bool success = checksums.AllOk;
        var report = new InspectionReport
        {
            Timestamp = DateTimeOffset.Now,
            Tool = "Havit Open 2.0.0 (debug preview)",
            AccessMode = "read-only preview",
            Success = success,
            Outcome = success ? "ok" : "checksum-failed",
            ExitCode = success ? 0 : 10,
            SelectedInterface = iface,
            TargetInterfaces = { iface },
            Handshake = handshake,
            ConfigRead = new ConfigReadResult
            {
                Succeeded = true,
                RequestedLength = 2048,
                BytesRead = 2048,
                ChunksRequested = 293,
                ChunksCompleted = 293,
                Data = data
            },
            Checksums = checksums,
            Config = cfg
        };

        if (success)
        {
            report.Findings.Add(new DiagnosticFinding
            {
                Id = "HID-OK",
                Severity = "info",
                Title = "Mouse responded and its configuration is valid",
                Explanation = "Handshake acknowledged (0x5A), read 2048/2048 bytes in 293 chunks, and all four checksum blocks passed.",
                Technical = $"Handshake response {Convert.ToHexString(handshake.Response)}; config SHA-256 {cfg.RawConfigSha256}."
            });
        }

        report.Findings.Add(ErrorExplainer.FramedHandshakeFinding(handshake));

        if (!checksums.AllOk)
        {
            report.Findings.Add(ErrorExplainer.ChecksumFailed(checksums, cfg));
        }

        if (cfg.ProductStringLooksCorrupt)
        {
            report.Findings.Add(new DiagnosticFinding
            {
                Id = "CFG-PRODUCT-STRING",
                Severity = "warning",
                Title = "Product-name field contains non-printable or overwritten bytes",
                Explanation = "The 16-byte product-name field at 0x6F..0x7E should hold readable ASCII, but it contains control bytes and/or non-zero data after the NUL terminator. This usually means the name area was partially overwritten.",
                Technical = $"config[0x6F..0x7E] = {cfg.ProductStringRawHex}"
            });
        }

        return report;
    }
}
#endif
