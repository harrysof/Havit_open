using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using HavitMs967.Protocol;

namespace HavitMs967.Config;

public sealed class RgbColor
{
    public int Index { get; set; }
    public byte R { get; set; }
    public byte G { get; set; }
    public byte B { get; set; }
    public string Hex => $"#{R:X2}{G:X2}{B:X2}";
    public override string ToString() => Hex;
}

public sealed class DpiStageInfo
{
    public int Stage { get; set; }
    public int Nibble { get; set; }
    public int Dpi { get; set; }
    public bool Active { get; set; }
    public RgbColor? Color { get; set; }
}

public sealed class FireKeyInfo
{
    public int Index { get; set; }
    public string Name { get; set; } = "";
    public byte BurstCount { get; set; }
    public ushort DelayMs { get; set; }
}

public sealed class FireMacroInfo
{
    public int Index { get; set; }
    public string Name { get; set; } = "";
    public byte ParameterA { get; set; }
    public byte ParameterB { get; set; }
    public RgbColor? Color { get; set; }
    public string Pattern24BytesHex { get; set; } = "";

    [JsonIgnore]
    public IReadOnlyList<(sbyte X, sbyte Y)> PatternPairs
    {
        get
        {
            var pairs = new List<(sbyte, sbyte)>(12);
            for (int i = 0; i + 1 < _pattern.Length; i += 2)
            {
                pairs.Add(((sbyte)_pattern[i], (sbyte)_pattern[i + 1]));
            }
            return pairs;
        }
    }

    private byte[] _pattern = Array.Empty<byte>();
    internal void SetPattern(byte[] pattern) => _pattern = pattern;
}

public sealed class DeviceConfigParser
{
    public const int ConfigLength = 2048;

    public static readonly IReadOnlyList<int> DpiTable = new[]
    {
        200, 400, 600, 800, 1000, 1200, 1600, 2000,
        2400, 3200, 4800, 6400, 8000, 10000, 12800, 20000
    };

    // XML UI labels from Res\Skin\XML\MousePage_6662.xml (userdata 1..7).
    public static readonly IReadOnlyDictionary<int, string> LedModeNames = new Dictionary<int, string>
    {
        [1] = "DPI Color",
        [2] = "Colorful Light",
        [3] = "Neon",
        [4] = "Dynamic Zone",
        [5] = "Waltz",
        [6] = "4-Seasons",
        [7] = "Off"
    };

    public static readonly IReadOnlyList<string> ReportRateNames = new[]
    {
        "125 Hz (rate index 0, code 0x00)",
        "250 Hz (rate index 1, code 0x10)",
        "500 Hz (rate index 2, code 0x20)",
        "1000 Hz (rate index 3, code 0x30)"
    };

    public static ParsedConfig Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < ConfigLength)
        {
            throw new ArgumentException($"Expected a {ConfigLength}-byte SunplusIT 6662 configuration, got {data.Length} bytes.", nameof(data));
        }

        byte[] b = data.ToArray();
        var c = new ParsedConfig
        {
            Length = b.Length,
            Checksums = Sunplus6662Protocol.ValidateConfig(b),
            Raw = b
        };

        c.HeaderVendorId = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(0x00, 2));
        c.HeaderProductId = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(0x02, 2));
        c.ProductString = ReadAsciiZ(b, 0x6F, 0x10);
        c.ProductStringRawHex = Convert.ToHexString(b.AsSpan(0x6F, 0x10));
        c.ProductStringLooksCorrupt = LooksLikeCorruptProductField(b.AsSpan(0x6F, 0x10));
        c.TransportMarkerByte = b[0x12D];
        c.TransportMarker = b[0x12D] == 0xE0 ? "I2C (config[0x12D] == 0xE0)" : "Flash (config[0x12D] != 0xE0)";

        c.ReportRateCode = (byte)(b[0x04] & 0x30);
        c.ReportRateIndex = c.ReportRateCode >> 4;
        c.ReportRateName = ReportRateNames[Math.Clamp(c.ReportRateIndex, 0, 3)];

        c.SensorRotationCode = (byte)(b[0x06] & 0xC0);
        c.SensorRotationDegrees = c.SensorRotationCode switch
        {
            0x00 => 270,
            0x40 => 180,
            0x80 => 90,
            0xC0 => 0,
            _ => -1
        };

        for (int i = 0; i < 10; i++)
        {
            c.UserColors.Add(new RgbColor
            {
                Index = i + 1,
                R = b[0x39 + i * 3],
                G = b[0x3A + i * 3],
                B = b[0x3B + i * 3]
            });
        }

        var dpiColors = new List<RgbColor>();
        for (int i = 0; i < 8; i++)
        {
            dpiColors.Add(new RgbColor
            {
                Index = i + 1,
                R = b[0x57 + i * 3],
                G = b[0x58 + i * 3],
                B = b[0x59 + i * 3]
            });
        }
        c.DpiColors = dpiColors;

        c.DpiStageCountRaw = b[0x2B] + 1;
        int stageCount = Math.Clamp(c.DpiStageCountRaw, 1, 8);
        int[] nibbles = new int[8];
        for (int i = 0; i < 8; i++)
        {
            byte packed = b[0x2C + i / 2];
            nibbles[i] = (i % 2 == 0) ? (packed & 0x0F) : (packed >> 4);
        }

        for (int i = 0; i < 8; i++)
        {
            int nibble = nibbles[i];
            c.DpiStages.Add(new DpiStageInfo
            {
                Stage = i + 1,
                Nibble = nibble,
                Dpi = DpiTable[nibble],
                Active = i < stageCount,
                Color = dpiColors[i]
            });
        }

        c.ActiveDpiStageRaw = b[0xA6] + 1; // driver getter adds one
        c.ActiveDpiStage = Math.Clamp(c.ActiveDpiStageRaw, 1, 8);

        c.KeyModeId = (byte)(b[0xA4] & 0x0F);
        c.KeyModeHighNibble = (byte)(b[0xA4] >> 4);

        c.LedFlag0x2A = b[0x2A];
        c.LedModeRaw = (byte)(b[0xA5] & 0x0F);
        c.LedModeHighNibble = (byte)(b[0xA5] >> 4);
        // Get_LED_Breath_Mode returns (raw + 1) unless config[0x2A] == 0xFE.
        c.LedModeId = c.LedFlag0x2A == 0xFE ? c.LedModeRaw : c.LedModeRaw + 1;
        c.LedModeName = LedModeNames.TryGetValue(c.LedModeId, out string? name)
            ? name
            : $"Unknown lighting mode id {c.LedModeId}";

        c.LightingSpeedRaw0x3F8 = b[0x3F8];
        c.LightingSpeedLevel = 7 - b[0x3F8];
        c.LightingParamRaw0x3F9 = b[0x3F9];
        c.LightingNibbleParameter = 9 - (b[0x3F9] & 0x0F);
        c.LightingBit7Flag = (b[0x3F9] & 0x80) != 0 ? 1 : 0;
        c.LightingExtra0x3FE = b[0x3FE];

        for (int i = 0; i < 3; i++)
        {
            int o = 0x124 + i * 3;
            c.FireKeys.Add(new FireKeyInfo
            {
                Index = i + 1,
                Name = $"Fire Key {i + 1}",
                BurstCount = b[o],
                DelayMs = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(o + 1, 2))
            });
        }

        for (int i = 0; i < 4; i++)
        {
            var fm = new FireMacroInfo
            {
                Index = i + 1,
                Name = $"Fire Macro {i + 1}",
                ParameterA = b[0xAB + i],
                ParameterB = b[0xB5 + i],
                Color = i < c.UserColors.Count ? c.UserColors[i] : null,
                Pattern24BytesHex = Convert.ToHexString(b.AsSpan(0x130 + i * 24, 24))
            };
            fm.SetPattern(b.AsSpan(0x130 + i * 24, 24).ToArray());
            c.FireMacros.Add(fm);
        }

        c.MacroTableStart = 0x1F0;
        c.MacroTableEndExclusive = 0x3F0;
        c.MacroTablePresent = !(b[0x1F0] == 0x00 && b[0x1F1] == 0x00) &&
                              !(b[0x1F0] == 0xFF && b[0x1F1] == 0xFF);

        c.PatchCodeStart = 0x400;
        c.PatchCodeEndExclusive = 0x800;
        int nonEmpty = 0;
        for (int i = 0x400; i < 0x800; i++)
        {
            if (b[i] != 0xFF && b[i] != 0x00)
            {
                nonEmpty++;
            }
        }
        c.PatchCodeNonEmptyBytes = nonEmpty;
        c.PatchCodePresent = nonEmpty > 16;
        c.PatchCodeSha256 = Convert.ToHexString(SHA256.HashData(b.AsSpan(0x400, 0x400)));

        c.RawConfigSha256 = Convert.ToHexString(SHA256.HashData(b));
        return c;
    }

    private static string ReadAsciiZ(byte[] data, int offset, int maxLength)
    {
        int end = offset;
        int limit = Math.Min(data.Length, offset + maxLength);
        while (end < limit && data[end] != 0)
        {
            end++;
        }
        return Encoding.ASCII.GetString(data, offset, end - offset).Trim();
    }

    /// <summary>
    /// The factory field is plain printable ASCII, either filling all 16 bytes
    /// ("USB Gaming Mouse") or NUL-terminated with zero padding ("TEST MOUSE").
    /// Control bytes inside the string, non-ASCII bytes, or non-zero bytes after
    /// the NUL terminator indicate a partial overwrite.
    /// </summary>
    private static bool LooksLikeCorruptProductField(ReadOnlySpan<byte> field)
    {
        bool sawNul = false;
        bool nonZeroAfterNul = false;
        for (int i = 0; i < field.Length; i++)
        {
            byte v = field[i];
            if (v == 0)
            {
                sawNul = true;
                continue;
            }
            if (sawNul)
            {
                nonZeroAfterNul = true;
            }
            if (v < 0x20 || v > 0x7E)
            {
                return true;
            }
        }
        return nonZeroAfterNul;
    }
}

public sealed class ParsedConfig
{
    public int Length { get; set; }
    public ChecksumReport Checksums { get; set; } = new();
    public ushort HeaderVendorId { get; set; }
    public ushort HeaderProductId { get; set; }
    public string ProductString { get; set; } = "";
    public string ProductStringRawHex { get; set; } = "";
    public bool ProductStringLooksCorrupt { get; set; }
    public byte TransportMarkerByte { get; set; }
    public string TransportMarker { get; set; } = "";

    public byte ReportRateCode { get; set; }
    public int ReportRateIndex { get; set; }
    public string ReportRateName { get; set; } = "";
    public byte SensorRotationCode { get; set; }
    public int SensorRotationDegrees { get; set; }

    public int DpiStageCountRaw { get; set; }
    public int ActiveDpiStageRaw { get; set; }
    public int ActiveDpiStage { get; set; }
    public List<DpiStageInfo> DpiStages { get; set; } = new();
    public List<RgbColor> DpiColors { get; set; } = new();
    public List<RgbColor> UserColors { get; set; } = new();

    public byte KeyModeId { get; set; }
    public byte KeyModeHighNibble { get; set; }

    public byte LedFlag0x2A { get; set; }
    public byte LedModeRaw { get; set; }
    public byte LedModeHighNibble { get; set; }
    public int LedModeId { get; set; }
    public string LedModeName { get; set; } = "";
    public byte LightingSpeedRaw0x3F8 { get; set; }
    public int LightingSpeedLevel { get; set; }
    public byte LightingParamRaw0x3F9 { get; set; }
    public int LightingNibbleParameter { get; set; }
    public int LightingBit7Flag { get; set; }
    public byte LightingExtra0x3FE { get; set; }

    public List<FireKeyInfo> FireKeys { get; set; } = new();
    public List<FireMacroInfo> FireMacros { get; set; } = new();

    public int MacroTableStart { get; set; }
    public int MacroTableEndExclusive { get; set; }
    public bool MacroTablePresent { get; set; }

    public int PatchCodeStart { get; set; }
    public int PatchCodeEndExclusive { get; set; }
    public int PatchCodeNonEmptyBytes { get; set; }
    public bool PatchCodePresent { get; set; }
    public string PatchCodeSha256 { get; set; } = "";
    public string RawConfigSha256 { get; set; } = "";

    [JsonIgnore] public byte[] Raw { get; set; } = Array.Empty<byte>();

    [JsonIgnore] public DpiStageInfo? ActiveDpi =>
        DpiStages.FirstOrDefault(s => s.Stage == ActiveDpiStage);

    public string RgbSummary() =>
        string.Join(" ", UserColors.Select(c => c.Hex));
}

