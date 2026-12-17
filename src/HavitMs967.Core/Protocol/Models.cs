using System.Text.Json.Serialization;

namespace HavitMs967.Protocol;

/// <summary>
/// Abstraction over the two HID feature-report calls. The native implementation
/// lives in HidDevice; tests supply an in-memory emulator.
/// </summary>
public interface IFeatureTransport
{
    bool SetFeature(byte[] report, out int win32Error);
    bool GetFeature(byte[] report, out int win32Error);
}

public enum TransportMode
{
    Unknown = 0,
    Flash = 0x80,
    I2C = 0xC0
}

public enum HandshakeReplyFormat
{
    /// <summary>Legacy reply: [0x41, 0x5A, mode, ...]. Expected by SunplusIT_6662.dll.</summary>
    Legacy = 0,
    /// <summary>Framed reply observed on live hardware: [0x41, 0x83, 0x5A, mode, 0x08, ...].</summary>
    Framed = 1
}

public sealed class FeatureTransfer
{
    public string Direction { get; set; } = "";
    public string Hex { get; set; } = "";
    public bool Ok { get; set; }
    public int Win32Error { get; set; }
    public string? Note { get; set; }
}

public sealed class HandshakeResult
{
    public bool SetFeatureOk { get; set; }
    public int SetFeatureError { get; set; }
    public bool GetFeatureOk { get; set; }
    public int GetFeatureError { get; set; }
    public byte[] Request { get; set; } = new byte[8];
    public byte[] Response { get; set; } = new byte[8];
    public bool Acknowledged { get; set; }
    public HandshakeReplyFormat ReplyFormat { get; set; } = HandshakeReplyFormat.Legacy;
    public byte StatusByte { get; set; }
    public byte ModeByte { get; set; }
    public byte? ReportLengthByte { get; set; }
    public TransportMode Mode { get; set; }
    public byte[] Payload { get; set; } = Array.Empty<byte>();

    public bool Succeeded => SetFeatureOk && GetFeatureOk && Acknowledged;
}

public sealed class ConfigReadResult
{
    public bool Succeeded { get; set; }
    public int RequestedLength { get; set; } = 2048;
    public int BytesRead { get; set; }
    public int ChunksRequested { get; set; }
    public int ChunksCompleted { get; set; }
    public int? FirstTransferError { get; set; }
    public int? FailedChunkIndex { get; set; }
    public bool UnexpectedReportHeaderSeen { get; set; }
    [JsonIgnore] public byte[] Data { get; set; } = Array.Empty<byte>();
}

public sealed class WriteConfigProgress
{
    /// <summary>"Preparing", "Writing", "Committing" or "Done".</summary>
    public string Stage { get; set; } = "";
    public int ChunkIndex { get; set; }
    public int ChunksTotal { get; set; }
    public string Detail { get; set; } = "";
}

public sealed class WriteConfigResult
{
    public bool Succeeded { get; set; }
    public bool HeaderOk { get; set; }
    public int HeaderError { get; set; }
    public int ChunksTotal { get; set; }
    public int ChunksSent { get; set; }
    public int? FailedChunkIndex { get; set; }
    public bool CommitOk { get; set; }
    public int CommitError { get; set; }
    public int FirstTransferError { get; set; }
    /// <summary>"validation", "header", "chunk", "commit" or "done".</summary>
    public string Stage { get; set; } = "";
    public string? ErrorMessage { get; set; }
}

public sealed class ChecksumBlockResult
{
    public string Name { get; set; } = "";
    public int Start { get; set; }
    public int EndExclusive { get; set; }
    public int StoredOffset { get; set; }
    public byte Stored { get; set; }
    public byte Calculated { get; set; }
    public bool Ok => Stored == Calculated;
    public string Range => $"0x{Start:X3}..0x{EndExclusive - 1:X3}";
}

public sealed class ChecksumReport
{
    public List<ChecksumBlockResult> Blocks { get; set; } = new();
    [JsonIgnore] public bool AllOk => Blocks.Count > 0 && Blocks.All(b => b.Ok);
    public int FailedCount => Blocks.Count(b => !b.Ok);
}

public static class ProtocolConstants
{
    public const byte SetReportId = 0x40;
    public const byte GetReportId = 0x41;
    public const byte CmdWriteMemory = 0x07;
    public const byte CmdReadMemory = 0x09;
    public const byte CmdHandshake = 0x0D;
    public const byte Ack = 0x5A;
    public const byte ModeFlash = 0x80;
    public const byte ModeI2C = 0xC0;
    // Live SPCP665x/6662-class hardware replies to handshake with
    // 41 83 5A <mode> 08 00 00 00. 0x83 is inferred to be a type/length
    // prefix (0x80 | 3) for the three fields ACK, mode and report length.
    public const byte FramedReplyPrefix = 0x83;
    public const byte InitialHandshakeArgument = 0x0D;
    public const int ConfigLength = 2048;
    public const int FeatureReportLength = 8;
    public const int PayloadBytesPerChunk = 7;

    // Internal globals recovered from SunplusIT_6662.dll .data (RVA 0x16BD0..0x16BD8):
    //   0x10016BD0 = 0x07  write-memory command used by FUN_10008930
    //   0x10016BD4 = 0x09  read-memory command used by FUN_100087C0
    //   0x10016BD8 = 0x0D  handshake/query-transport command used by FUN_100069D0
}
