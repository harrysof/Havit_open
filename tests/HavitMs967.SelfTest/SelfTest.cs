using System.Buffers.Binary;
using System.Text;
using HavitMs967.Config;
using HavitMs967.Protocol;
using HavitMs967.Restoration;

namespace HavitMs967.Diagnostics;

public sealed class TestResult
{
    public string Name { get; set; } = "";
    public bool Passed { get; set; }
    public bool Skipped { get; set; }
    public string Detail { get; set; } = "";
}

/// <summary>
/// Dependency-free self tests for the protocol layer and configuration parser.
/// The emulator below mirrors the request/response frames recovered from
/// SunplusIT_6662.dll, so the whole read path can be exercised without hardware.
/// </summary>
public static class SelfTest
{
    public const string DefaultVendorTemplatePath = @"C:\Program Files (x86)\MS967 Gaming Mouse\SPCP665x005AData_Cfg1.bin";

    public static List<TestResult> Run(string? vendorConfigPath)
    {
        var results = new List<TestResult>();

        void Check(string name, Func<(bool ok, string detail)> body)
        {
            try
            {
                var (ok, detail) = body();
                results.Add(new TestResult { Name = name, Passed = ok, Detail = detail });
            }
            catch (Exception ex)
            {
                results.Add(new TestResult { Name = name, Passed = false, Detail = "Exception: " + ex.Message });
            }
        }

        Check("checksum rule matches DLL pseudocode", () =>
        {
            byte value = Sunplus6662Protocol.Checksum(new byte[] { 0x01, 0x02, 0x03 });
            byte expected = (byte)((1 + 2 + 3) ^ 0x5A);
            return (value == expected, $"got 0x{value:X2}, expected 0x{expected:X2}");
        });

        byte[] cfg = BuildSyntheticConfig();
        Check("synthetic config has four valid checksum blocks", () =>
        {
            var c = Sunplus6662Protocol.ValidateConfig(cfg);
            return (c.AllOk && c.Blocks.Count == 4, string.Join("; ", c.Blocks.Select(b => $"{b.Range}: {b.Stored:X2}/{b.Calculated:X2}")));
        });

        Check("each flipped block is detected", () =>
        {
            int[] offsets = { 0x10, 0xA5, 0xC5, 0x100 };
            var failures = new List<string>();
            foreach (int off in offsets)
            {
                byte[] bad = (byte[])cfg.Clone();
                bad[off] ^= 0x01;
                var c = Sunplus6662Protocol.ValidateConfig(bad);
                int expectedBlock = Array.IndexOf(offsets, off);
                if (c.Blocks[expectedBlock].Ok || c.FailedCount != 1)
                    failures.Add($"flip 0x{off:X3}: failedCount={c.FailedCount}, block{expectedBlock}Ok={c.Blocks[expectedBlock].Ok}");
            }
            return (failures.Count == 0, failures.Count == 0 ? "all four blocks detect corruption independently" : string.Join("; ", failures));
        });

        Check("config parser decodes every known field", () =>
        {
            ParsedConfig c = DeviceConfigParser.Parse(cfg);
            var errors = new List<string>();
            if (c.HeaderVendorId != 0x1BCF || c.HeaderProductId != 0x08B8) errors.Add("header VID/PID");
            if (c.ProductString != "TEST MOUSE") errors.Add($"product '{c.ProductString}'");
            if (c.ReportRateIndex != 2) errors.Add($"rate index {c.ReportRateIndex}");
            if (c.SensorRotationDegrees != 90) errors.Add($"rotation {c.SensorRotationDegrees}");
            if (c.DpiStageCountRaw != 4) errors.Add($"stage count {c.DpiStageCountRaw}");
            int[] expectedDpi = { 400, 600, 800, 1000 };
            for (int i = 0; i < 4; i++)
                if (c.DpiStages[i].Dpi != expectedDpi[i] || !c.DpiStages[i].Active) errors.Add($"dpi stage {i + 1}");
            if (c.DpiStages[4].Active) errors.Add("stage 5 should be disabled");
            if (c.ActiveDpiStageRaw != 3 || c.ActiveDpi?.Dpi != 800) errors.Add($"active DPI {c.ActiveDpiStageRaw}/{c.ActiveDpi?.Dpi}");
            if (c.KeyModeId != 1 || c.KeyModeHighNibble != 0) errors.Add("key mode");
            if (c.LedModeRaw != 3 || c.LedModeId != 3 || c.LedModeName != "Neon") errors.Add($"LED mode {c.LedModeRaw}/{c.LedModeId}/{c.LedModeName}");
            if (c.LightingSpeedLevel != 5) errors.Add($"lighting speed {c.LightingSpeedLevel}");
            if (c.LightingNibbleParameter != 6 || c.LightingBit7Flag != 1) errors.Add("lighting 0x3F9 parameters");
            if (c.UserColors[0].Hex != "#112233") errors.Add("user color 1 " + c.UserColors[0].Hex);
            if (c.DpiColors[0].Hex != "#A1B2C3") errors.Add("DPI color 1 " + c.DpiColors[0].Hex);
            if (c.FireKeys[0].BurstCount != 5 || c.FireKeys[0].DelayMs != 100) errors.Add("fire key 1");
            if (c.FireKeys[1].BurstCount != 6 || c.FireKeys[1].DelayMs != 500) errors.Add("fire key 2");
            if (c.FireKeys[2].BurstCount != 7 || c.FireKeys[2].DelayMs != 1000) errors.Add("fire key 3");
            if (c.FireMacros[0].ParameterA != 1 || c.FireMacros[0].ParameterB != 5) errors.Add("fire macro params");
            if (c.FireMacros[0].Color?.Hex != "#112233") errors.Add("fire macro color");
            if (c.FireMacros[0].PatternPairs[0] != (0, 1)) errors.Add("fire macro pattern");
            if (c.MacroTablePresent) errors.Add("macro table should be empty");
            if (c.PatchCodePresent || c.PatchCodeNonEmptyBytes != 0) errors.Add("patch code should be empty");
            return (errors.Count == 0, errors.Count == 0 ? "all synthetic values match" : string.Join(", ", errors));
        });

        Check("product-string corruption detector distinguishes clean and overwritten fields", () =>
        {
            var clean = DeviceConfigParser.Parse(cfg);
            byte[] damaged = (byte[])cfg.Clone();
            damaged[0x76] = 0x09; // control byte inside the name
            damaged[0x79] = 0x00; // early NUL terminator
            damaged[0x7A] = 0x08; damaged[0x7C] = 0x60; damaged[0x7D] = 0x33; damaged[0x7E] = 0x45; // data after NUL
            var bad = DeviceConfigParser.Parse(damaged);
            bool ok = !clean.ProductStringLooksCorrupt && bad.ProductStringLooksCorrupt &&
                      bad.ProductStringRawHex == Convert.ToHexString(damaged.AsSpan(0x6F, 0x10));
            return (ok, $"clean={clean.ProductStringLooksCorrupt}, damaged={bad.ProductStringLooksCorrupt}, raw={bad.ProductStringRawHex}");
        });

        Check("emulated Flash mouse: handshake + 2048-byte config read", () =>
        {
            var mock = new MockTransport(cfg) { AckByte = 0x5A, ModeByte = 0x80 };
            var protocol = new Sunplus6662Protocol(mock);
            var hs = protocol.Handshake();
            if (!hs.Succeeded || hs.Mode != TransportMode.Flash || hs.StatusByte != 0x5A || hs.ModeByte != 0x80)
                return (false, $"handshake ok={hs.Succeeded}, mode={hs.Mode}, status=0x{hs.StatusByte:X2}, modeByte=0x{hs.ModeByte:X2}");
            var read = protocol.ReadConfig();
            bool same = read.Succeeded && read.Data.AsSpan().SequenceEqual(cfg);
            bool shapeOk = read.ChunksCompleted == 293 && read.BytesRead == 2048 && read.ChunksRequested == 293;
            return (same && shapeOk, $"read={read.Succeeded}, bytes={read.BytesRead}, chunks={read.ChunksCompleted}/{read.ChunksRequested}, identical={same}, request={Convert.ToHexString(mock.LastReadRequest)}");
        });

        Check("emulated I2C mouse: mode 0xC0 is reported", () =>
        {
            var mock = new MockTransport(cfg) { AckByte = 0x5A, ModeByte = 0xC0 };
            var hs = new Sunplus6662Protocol(mock).Handshake();
            return (hs.Succeeded && hs.Mode == TransportMode.I2C, $"ok={hs.Succeeded}, mode={hs.Mode}, modeByte=0x{hs.ModeByte:X2}");
        });

        Check("framed handshake 41 83 5A C0 08 is accepted and config reads", () =>
        {
            var mock = new MockTransport(cfg) { AckByte = 0x5A, ModeByte = 0xC0, FramedHandshake = true };
            var protocol = new Sunplus6662Protocol(mock);
            var hs = protocol.Handshake();
            var read = protocol.ReadConfig();
            bool same = read.Succeeded && read.Data.AsSpan().SequenceEqual(cfg);
            bool ok = hs.Succeeded && hs.ReplyFormat == HandshakeReplyFormat.Framed && hs.StatusByte == 0x5A &&
                      hs.ModeByte == 0xC0 && hs.Mode == TransportMode.I2C && hs.ReportLengthByte == 8 &&
                      Convert.ToHexString(hs.Response) == "41835AC008000000" && same;
            return (ok, $"hs={hs.Succeeded}, format={hs.ReplyFormat}, response={Convert.ToHexString(hs.Response)}, mode={hs.Mode}, read={read.Succeeded}/{read.ChunksCompleted}, identical={same}");
        });

        Check("missing ACK (0x00 reply) fails handshake", () =>
        {
            var mock = new MockTransport(cfg) { AckByte = 0x00, ModeByte = 0x80 };
            var hs = new Sunplus6662Protocol(mock).Handshake();
            return (!hs.Succeeded && !hs.Acknowledged && hs.StatusByte == 0, $"succeeded={hs.Succeeded}, status=0x{hs.StatusByte:X2}, response={Convert.ToHexString(hs.Response)}");
        });

        Check("GetFeature failure at chunk 5 reports real error 1167", () =>
        {
            // GET call 0 is the handshake reply; GET call 1 is chunk 0. Chunk 5 is call 6.
            var mock = new MockTransport(cfg) { AckByte = 0x5A, ModeByte = 0x80, FailGetAtCall = 6, FailGetError = 1167 };
            var protocol = new Sunplus6662Protocol(mock);
            var hs = protocol.Handshake();
            var read = protocol.ReadConfig();
            bool ok = hs.Succeeded && !read.Succeeded && read.FailedChunkIndex == 5 && read.ChunksCompleted == 5 &&
                      read.BytesRead == 35 && read.FirstTransferError == 1167;
            return (ok, $"hs={hs.Succeeded}, read={read.Succeeded}, failedChunk={read.FailedChunkIndex}, completed={read.ChunksCompleted}, bytes={read.BytesRead}, error={read.FirstTransferError}");
        });

        Check("plain HID mouse emulator (no ACK) is rejected before config read", () =>
        {
            var mock = new MockTransport(Array.Empty<byte>()) { AckByte = 0xFF, ModeByte = 0xFF };
            var hs = new Sunplus6662Protocol(mock).Handshake();
            return (!hs.Acknowledged, $"acknowledged={hs.Acknowledged}, response={Convert.ToHexString(hs.Response)}");
        });

        Check("emulated restore write: 0x07 header, 293 chunks, 0x0E commit, read-back", () =>
        {
            byte[] start = BuildSyntheticConfig();
            byte[] target = (byte[])start.Clone();
            target[0x04] = 0x30; // 1000 Hz instead of 500 Hz
            target[0xA3] = Sunplus6662Protocol.Checksum(target.AsSpan(0x000, 0xA3));

            var mock = new MockTransport(start) { AckByte = 0x5A, ModeByte = 0xC0, FramedHandshake = true };
            var protocol = new Sunplus6662Protocol(mock);
            var progress = new List<WriteConfigProgress>();
            var delays = new List<int>();

            HandshakeResult hs = protocol.Handshake();
            WriteConfigResult wr = protocol.WriteConfig(target, progress.Add, delays.Add, interChunkDelayMs: 0);
            int writeSetCalls = mock.SetCallCount;
            ConfigReadResult read = protocol.ReadConfig();

            bool headerOk = Convert.ToHexString(mock.LastWriteHeader) == "4007000008000000";
            bool lastChunkOk = mock.LastWriteChunk.Length == 8 &&
                               mock.LastWriteChunk[0] == 0x41 &&
                               mock.LastWriteChunk.AsSpan(1, 4).SequenceEqual(target.AsSpan(2044, 4)) &&
                               mock.LastWriteChunk[5] == 0xFF && mock.LastWriteChunk[6] == 0xFF && mock.LastWriteChunk[7] == 0xFF;
            bool progressOk = progress.Count > 0 && progress[0].Stage == "Preparing" &&
                              progress.Any(p => p.Stage == "Writing" && p.ChunkIndex == 293 && p.ChunksTotal == 293) &&
                              progress.Any(p => p.Stage == "Committing") && progress[^1].Stage == "Done";
            bool delaysOk = delays.SequenceEqual(new[] { 800, 1500 });
            bool ok = hs.Succeeded && wr.Succeeded && wr.HeaderOk && wr.CommitOk &&
                      wr.ChunksSent == 293 && wr.ChunksTotal == 293 && mock.CommitSeen && headerOk && lastChunkOk &&
                      progressOk && delaysOk && writeSetCalls == 296 && mock.SetCallCount == 297 &&
                      read.Succeeded && read.Data.AsSpan().SequenceEqual(target);
            return (ok, $"ok={wr.Succeeded}, chunks={wr.ChunksSent}/{wr.ChunksTotal}, header={Convert.ToHexString(mock.LastWriteHeader)}, " +
                        $"commit={mock.CommitSeen}, delays=[{string.Join(",", delays)}], writeSetCalls={writeSetCalls}, setCalls={mock.SetCallCount}, " +
                        $"readback={read.Succeeded}/{read.Data.AsSpan().SequenceEqual(target)}");
        });

        Check("write helper pads the final chunk with 0xFF and guards bad input", () =>
        {
            byte[] custom = BuildSyntheticConfig();
            custom[2044] = 0x11; custom[2045] = 0x22; custom[2046] = 0x33; custom[2047] = 0x44;
            string last = Convert.ToHexString(Sunplus6662Protocol.BuildWriteChunk(custom, 292));

            var mock = new MockTransport(BuildSyntheticConfig());
            var protocol = new Sunplus6662Protocol(mock);
            WriteConfigResult invalid = protocol.WriteConfig(new byte[10], delay: _ => { });
            bool threw = false;
            try { Sunplus6662Protocol.BuildWriteChunk(custom, 293); }
            catch (ArgumentOutOfRangeException) { threw = true; }

            bool ok = last == "4111223344FFFFFF" && invalid.Stage == "validation" && invalid.ChunksSent == 0 &&
                      mock.SetCallCount == 0 && threw;
            return (ok, $"lastChunk={last}, badLengthStage={invalid.Stage}, setCalls={mock.SetCallCount}, indexGuard={threw}");
        });

        Check("write protocol rejects a damaged checksum before sending anything", () =>
        {
            var mock = new MockTransport(cfg);
            byte[] bad = (byte[])cfg.Clone();
            bad[0x10] ^= 0x01;
            WriteConfigResult wr = new Sunplus6662Protocol(mock).WriteConfig(bad, delay: _ => { });
            bool ok = !wr.Succeeded && wr.Stage == "validation" && wr.ChunksSent == 0 && mock.SetCallCount == 0;
            return (ok, $"succeeded={wr.Succeeded}, stage={wr.Stage}, chunksSent={wr.ChunksSent}, setCalls={mock.SetCallCount}, message={wr.ErrorMessage}");
        });

        Check("write protocol reports the failing chunk and real Win32 error", () =>
        {
            // SetFeature call indices: 0 handshake, 1 write header, 2..294 chunks. Call 7 is chunk index 5.
            var mock = new MockTransport(cfg) { FailSetAtCall = 7, FailSetError = 1167 };
            var protocol = new Sunplus6662Protocol(mock);
            HandshakeResult hs = protocol.Handshake();
            var delays = new List<int>();
            WriteConfigResult wr = protocol.WriteConfig(cfg, delay: delays.Add, interChunkDelayMs: 0);
            bool ok = hs.Succeeded && !wr.Succeeded && wr.Stage == "chunk" && wr.FailedChunkIndex == 5 &&
                      wr.ChunksSent == 5 && wr.FirstTransferError == 1167 && !mock.CommitSeen && delays.Count == 0;
            return (ok, $"stage={wr.Stage}, failedChunk={wr.FailedChunkIndex}, sent={wr.ChunksSent}, error={wr.FirstTransferError}, " +
                        $"commit={mock.CommitSeen}, delays={delays.Count}, message={wr.ErrorMessage}");
        });

        Check("factory-template validator accepts clean images and rejects damaged or foreign ones", () =>
        {
            string dir = Path.Combine(Path.GetTempPath(), "havit-open-selftest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string goodPath = Path.Combine(dir, "good.bin");
                File.WriteAllBytes(goodPath, cfg);
                bool valid = FactoryTemplateValidator.TryLoad(goodPath, out FactoryTemplateInfo? info, out _) &&
                             info is not null && info.Bytes.AsSpan().SequenceEqual(cfg);

                byte[] corrupt = (byte[])cfg.Clone();
                corrupt[0x20] ^= 0x01;
                string corruptPath = Path.Combine(dir, "corrupt.bin");
                File.WriteAllBytes(corruptPath, corrupt);
                bool corruptRejected = !FactoryTemplateValidator.TryLoad(corruptPath, out _, out string corruptError) &&
                                       corruptError.Contains("integrity", StringComparison.OrdinalIgnoreCase);

                byte[] foreign = (byte[])cfg.Clone();
                BinaryPrimitives.WriteUInt16BigEndian(foreign.AsSpan(0x00, 2), 0x1234);
                foreign[0xA3] = Sunplus6662Protocol.Checksum(foreign.AsSpan(0x000, 0xA3));
                string foreignPath = Path.Combine(dir, "foreign.bin");
                File.WriteAllBytes(foreignPath, foreign);
                bool foreignRejected = !FactoryTemplateValidator.TryLoad(foreignPath, out _, out string foreignError) &&
                                       foreignError.Contains("different device", StringComparison.OrdinalIgnoreCase);

                string shortPath = Path.Combine(dir, "short.bin");
                File.WriteAllBytes(shortPath, new byte[100]);
                bool sizeRejected = !FactoryTemplateValidator.TryLoad(shortPath, out _, out _);

                bool ok = valid && corruptRejected && foreignRejected && sizeRejected;
                return (ok, $"valid={valid}, corruptRejected={corruptRejected}, foreignRejected={foreignRejected}, sizeRejected={sizeRejected}");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { /* temp cleanup is best-effort */ }
            }
        });

        string? templatePath = vendorConfigPath ?? (File.Exists(DefaultVendorTemplatePath) ? DefaultVendorTemplatePath : null);
        if (vendorConfigPath is not null && !File.Exists(vendorConfigPath))
        {
            results.Add(new TestResult { Name = "vendor template config", Passed = false, Detail = $"file not found: {vendorConfigPath}" });
        }
        else if (templatePath is null)
        {
            results.Add(new TestResult { Name = "vendor template config", Skipped = true, Detail = "vendor config not found; pass --config <file> to test it" });
        }
        else
        {
            Check($"decode vendor template ({Path.GetFileName(templatePath)})", () =>
            {
                byte[] raw = File.ReadAllBytes(templatePath);
                if (raw.Length != 2048) return (false, $"length {raw.Length}, expected 2048");
                var checks = Sunplus6662Protocol.ValidateConfig(raw);
                if (!checks.AllOk) return (false, "checksum failure: " + string.Join("; ", checks.Blocks.Where(b => !b.Ok).Select(b => $"{b.Range} {b.Stored:X2}!={b.Calculated:X2}")));
                ParsedConfig c = DeviceConfigParser.Parse(raw);
                int[] expectedDpi = { 800, 1600, 2400, 4800, 6400, 20000 };
                var errors = new List<string>();
                if (c.HeaderVendorId != 0x1BCF || c.HeaderProductId != 0x08B8) errors.Add($"header {c.HeaderVendorId:X4}:{c.HeaderProductId:X4}");
                if (c.ProductString != "USB Gaming Mouse") errors.Add($"product '{c.ProductString}'");
                if (c.DpiStageCountRaw != 6) errors.Add($"stage count {c.DpiStageCountRaw}");
                for (int i = 0; i < expectedDpi.Length; i++)
                    if (c.DpiStages[i].Dpi != expectedDpi[i]) errors.Add($"dpi{i + 1}={c.DpiStages[i].Dpi}");
                if (c.ActiveDpiStageRaw != 2 || c.ActiveDpi?.Dpi != 1600) errors.Add($"active {c.ActiveDpiStageRaw}/{c.ActiveDpi?.Dpi}");
                if (c.ReportRateIndex != 3) errors.Add($"rate {c.ReportRateIndex}");
                if (c.SensorRotationDegrees != 180) errors.Add($"rotation {c.SensorRotationDegrees}");
                if (c.KeyModeId != 0) errors.Add($"key mode {c.KeyModeId}");
                if (c.LedModeId != 2 || c.LedModeName != "Colorful Light") errors.Add($"LED {c.LedModeId}/{c.LedModeName}");
                if (c.LightingSpeedLevel != 6) errors.Add($"LED speed {c.LightingSpeedLevel}");
                if (c.LightingNibbleParameter != 5 || c.LightingBit7Flag != 1) errors.Add("lighting 0x3F9 params");
                if (c.FireKeys[0].BurstCount != 2 || c.FireKeys[1].BurstCount != 4 || c.FireKeys[2].BurstCount != 7) errors.Add("fire key counts");
                if (c.FireKeys[0].DelayMs != 30 || c.FireKeys[1].DelayMs != 30 || c.FireKeys[2].DelayMs != 30) errors.Add("fire key delays");
                if (!c.PatchCodePresent) errors.Add("patch code not detected");
                return (errors.Count == 0, errors.Count == 0
                    ? "all four checksums valid; VID/PID, 6 DPI stages, active 1600 DPI, 1000 Hz, 180 deg, Colorful Light, speed 6, patch code detected"
                    : string.Join(", ", errors));
            });
        }

        return results;
    }

    public static byte[] BuildSyntheticConfig()
    {
        byte[] b = new byte[2048];
        // 0x1F0..0x3EF stays zero (empty macro table); 0x400..0x7FF is an erased/empty patch area.
        Array.Fill(b, (byte)0xFF, 0x400, 0x400);

        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(0x00, 2), 0x1BCF);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(0x02, 2), 0x08B8);
        b[0x04] = 0x20; // report rate code 0x20 -> 500 Hz
        b[0x06] = 0x80; // rotation code 0x80 -> 90 degrees
        b[0x2A] = 0xFE;
        b[0x2B] = 3;    // 4 stages
        b[0x2C] = 0x21; // nibbles 1,2 -> 400,600
        b[0x2D] = 0x43; // nibbles 3,4 -> 800,1000
        b[0x2E] = 0x00;
        b[0x2F] = 0x00;

        SetColor(b, 0x39, 0x11, 0x22, 0x33);
        SetColor(b, 0x39 + 3, 0x44, 0x55, 0x66);
        SetColor(b, 0x57, 0xA1, 0xB2, 0xC3);
        SetColor(b, 0x57 + 3, 0xD4, 0xE5, 0xF6);

        byte[] product = Encoding.ASCII.GetBytes("TEST MOUSE");
        Array.Clear(b, 0x6F, 16);
        Array.Copy(product, 0, b, 0x6F, product.Length);

        b[0xA4] = 0x01; // key mode 1, high nibble 0
        b[0xA5] = 0x13; // raw lighting mode 3, high nibble 1
        b[0xA6] = 2;    // active stage = 2 + 1 = 3
        b[0xA7] = 0x00;

        b[0xAB] = 1; b[0xAC] = 2; b[0xAD] = 3; b[0xAE] = 4;
        b[0xB5] = 5; b[0xB6] = 6; b[0xB7] = 7; b[0xB8] = 8;

        b[0x124] = 5; b[0x125] = 0x00; b[0x126] = 0x64; // 100 ms
        b[0x127] = 6; b[0x128] = 0x01; b[0x129] = 0xF4; // 500 ms
        b[0x12A] = 7; b[0x12B] = 0x03; b[0x12C] = 0xE8; // 1000 ms
        b[0x12D] = 0x00; // Flash marker

        for (int m = 0; m < 4; m++)
            for (int j = 0; j < 24; j++)
                b[0x130 + m * 24 + j] = (byte)((m * 24 + j) & 0xFF);

        b[0x3F8] = 2;    // speed level 7 - 2 = 5
        b[0x3F9] = 0x83; // low nibble 3 -> nibble parameter 9-3=6; bit7 -> flag 1
        b[0x3FE] = 9;

        // Four checksum blocks validated by ReadDeviceData_6662.
        b[0xA3] = Sunplus6662Protocol.Checksum(b.AsSpan(0x000, 0xA3));
        b[0xBF] = Sunplus6662Protocol.Checksum(b.AsSpan(0xA4, 0x1B));
        b[0xF0] = Sunplus6662Protocol.Checksum(b.AsSpan(0xC0, 0x30));
        b[0x121] = Sunplus6662Protocol.Checksum(b.AsSpan(0xF1, 0x30));
        return b;
    }

    private static void SetColor(byte[] b, int offset, byte r, byte g, byte bl)
    {
        b[offset] = r;
        b[offset + 1] = g;
        b[offset + 2] = bl;
    }

    /// <summary>
    /// In-memory emulator for the read-only command subset.
    /// </summary>
    private sealed class MockTransport : IFeatureTransport
    {
        private readonly byte[] _config;
        private readonly byte[] _writeBuffer = new byte[ProtocolConstants.ConfigLength + 16];
        private bool _readMode;
        private bool _writeMode;
        private int _readAddress;
        private int _readLength;
        private int _getCall;
        private int _readCursor;
        private int _writeLength;
        private int _writeCursor;

        public byte AckByte { get; init; } = 0x5A;
        public byte ModeByte { get; init; } = 0x80;
        public bool FramedHandshake { get; init; }
        public int? FailGetAtCall { get; init; }
        public int FailGetError { get; init; } = 31;
        public int? FailSetAtCall { get; init; }
        public int FailSetError { get; init; } = 31;
        public int SetCallCount { get; private set; }
        public byte[] LastReadRequest { get; private set; } = Array.Empty<byte>();
        public byte[] LastWriteHeader { get; private set; } = Array.Empty<byte>();
        public byte[] LastWriteChunk { get; private set; } = Array.Empty<byte>();
        public bool CommitSeen { get; private set; }

        public MockTransport(byte[] config)
        {
            _config = config;
        }

        public bool SetFeature(byte[] report, out int win32Error)
        {
            int call = SetCallCount++;
            win32Error = 0;
            if (FailSetAtCall is int failAt && call == failAt)
            {
                win32Error = FailSetError;
                return false;
            }

            if (report.Length != 8)
            {
                win32Error = 87;
                return false;
            }

            if (_writeMode && report[0] == 0x41)
            {
                LastWriteChunk = (byte[])report.Clone();
                for (int j = 0; j < 7; j++)
                {
                    int destination = _writeCursor + j;
                    if (destination < _writeBuffer.Length)
                    {
                        _writeBuffer[destination] = report[j + 1];
                    }
                }
                _writeCursor += 7;
                return true;
            }

            if (report[0] != 0x40)
            {
                win32Error = 87;
                return false;
            }

            byte command = report[1];
            switch (command)
            {
                case 0x0D:
                    _readMode = false;
                    _writeMode = false;
                    return true;

                case 0x09:
                    LastReadRequest = (byte[])report.Clone();
                    _readAddress = (report[2] << 8) | report[3];
                    _readLength = (report[4] << 8) | report[5];
                    _readCursor = _readAddress;
                    _readMode = true;
                    _writeMode = false;
                    return true;

                case 0x07:
                    LastWriteHeader = (byte[])report.Clone();
                    _writeLength = (report[4] << 8) | report[5];
                    _writeCursor = 0;
                    Array.Clear(_writeBuffer);
                    _writeMode = true;
                    _readMode = false;
                    return true;

                case 0x0E:
                    _writeMode = false;
                    _readMode = false;
                    CommitSeen = true;
                    int copyLength = Math.Min(Math.Min(_writeLength, _config.Length), _writeBuffer.Length);
                    Array.Copy(_writeBuffer, 0, _config, 0, copyLength);
                    return true;

                default:
                    win32Error = 1;
                    return false;
            }
        }

        public bool GetFeature(byte[] report, out int win32Error)
        {
            int call = _getCall++;
            if (FailGetAtCall is int failAt && call == failAt)
            {
                win32Error = FailGetError;
                return false;
            }

            win32Error = 0;
            Array.Clear(report);
            report[0] = 0x41;

            if (!_readMode)
            {
                if (FramedHandshake)
                {
                    report[1] = 0x83;
                    report[2] = AckByte;
                    report[3] = ModeByte;
                    report[4] = 0x08;
                }
                else
                {
                    report[1] = AckByte;
                    report[2] = ModeByte;
                }
                return true;
            }

            int remaining = _readAddress + _readLength - _readCursor;
            if (remaining <= 0)
            {
                return true; // zero-filled payload
            }

            int copy = Math.Min(7, remaining);
            if (_readCursor + copy <= _config.Length)
            {
                Array.Copy(_config, _readCursor, report, 1, copy);
            }
            _readCursor += 7;
            return true;
        }
    }
}

