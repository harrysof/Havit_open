namespace HavitMs967.Protocol;

/// <summary>
/// Reimplementation of the read-only subset of the SunplusIT 6662 feature-report
/// protocol, recovered from SunplusIT_6662.dll.
///
/// Every feature report is exactly 8 bytes:
///   host -> device (report id 0x40): [0x40, command, p1, p2, p3, p4, p5, 0]
///   device -> host (report id 0x41): [0x41, d0, d1, d2, d3, d4, d5, d6]
///
/// Handshake: send command 0x0D. Legacy replies carry the ACK byte 0x5A at
/// response[1] and the transport/mode byte (0x80 = Flash, 0xC0 = I2C) at
/// response[2]. Live SPCP665x hardware also uses a framed reply
/// [0x41, 0x83, 0x5A, mode, 0x08, ...], accepted here as well.
///
/// Read memory: send command 0x09 with big-endian address and length in
/// parameters 1..4; then fetch ceil(length / 7) feature reports. Bytes 1..7
/// of each response are payload, including the last (short) chunk.
/// </summary>
public sealed class Sunplus6662Protocol
{
    private readonly IFeatureTransport _transport;

    public Sunplus6662Protocol(IFeatureTransport transport)
    {
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
    }

    public HandshakeResult Handshake(List<FeatureTransfer>? trace = null)
    {
        var result = new HandshakeResult();
        byte[] request = BuildSetCommand(ProtocolConstants.CmdHandshake, 0, 0, 0, 0, 0);
        result.Request = request;

        result.SetFeatureOk = _transport.SetFeature(request, out int setError);
        result.SetFeatureError = setError;
        trace?.Add(new FeatureTransfer
        {
            Direction = "SET",
            Hex = Convert.ToHexString(request),
            Ok = result.SetFeatureOk,
            Win32Error = setError,
            Note = "handshake command 0x0D"
        });
        if (!result.SetFeatureOk)
        {
            return result;
        }

        byte[] response = new byte[ProtocolConstants.FeatureReportLength];
        response[0] = ProtocolConstants.GetReportId;
        result.GetFeatureOk = _transport.GetFeature(response, out int getError);
        result.GetFeatureError = getError;
        result.Response = response;
        trace?.Add(new FeatureTransfer
        {
            Direction = "GET",
            Hex = Convert.ToHexString(response),
            Ok = result.GetFeatureOk,
            Win32Error = getError,
            Note = "handshake response (expect [1] == 0x5A)"
        });

        if (!result.GetFeatureOk)
        {
            return result;
        }

        result.Payload = response[1..8];

        // Legacy firmware: [0x41, 0x5A, mode, ...] (what SunplusIT_6662.dll expects).
        // Framed firmware observed on live SPCP665x hardware:
        //   [0x41, 0x83, 0x5A, mode, 0x08, 0, 0, 0]
        // where 0x83 is inferred to be a type/length prefix (0x80 | 3) for the
        // following three fields: ACK, transport mode, feature-report length.
        bool framed = response[1] == ProtocolConstants.FramedReplyPrefix &&
                      response[2] == ProtocolConstants.Ack &&
                      response[4] == ProtocolConstants.FeatureReportLength;
        if (framed)
        {
            result.ReplyFormat = HandshakeReplyFormat.Framed;
            result.StatusByte = response[2];
            result.ModeByte = response[3];
            result.ReportLengthByte = response[4];
        }
        else
        {
            result.ReplyFormat = HandshakeReplyFormat.Legacy;
            result.StatusByte = response[1];
            result.ModeByte = response[2];
        }

        result.Acknowledged = result.StatusByte == ProtocolConstants.Ack;
        result.Mode = result.ModeByte switch
        {
            ProtocolConstants.ModeFlash => TransportMode.Flash,
            ProtocolConstants.ModeI2C => TransportMode.I2C,
            _ => TransportMode.Unknown
        };
        return result;
    }

    public ConfigReadResult ReadConfig(List<FeatureTransfer>? trace = null) =>
        ReadMemory(0, ProtocolConstants.ConfigLength, trace);

    public ConfigReadResult ReadMemory(int address, int length, List<FeatureTransfer>? trace = null)
    {
        if (address < 0 || address > 0xFFFF)
        {
            throw new ArgumentOutOfRangeException(nameof(address), "Protocol addresses are 16-bit.");
        }
        if (length <= 0 || length > 0xFFFF)
        {
            throw new ArgumentOutOfRangeException(nameof(length), "Protocol lengths are 16-bit and non-zero.");
        }

        int chunks = (length + ProtocolConstants.PayloadBytesPerChunk - 1) / ProtocolConstants.PayloadBytesPerChunk;
        var result = new ConfigReadResult
        {
            RequestedLength = length,
            ChunksRequested = chunks,
            Data = new byte[length]
        };

        byte[] request = BuildReadCommand(address, length);
        bool setOk = _transport.SetFeature(request, out int setError);
        trace?.Add(new FeatureTransfer
        {
            Direction = "SET",
            Hex = Convert.ToHexString(request),
            Ok = setOk,
            Win32Error = setError,
            Note = $"read command 0x09 address 0x{address:X4} length 0x{length:X4}"
        });
        if (!setOk)
        {
            result.FirstTransferError = setError;
            return result;
        }

        int offset = 0;
        for (int chunk = 0; chunk < chunks; chunk++)
        {
            byte[] response = new byte[ProtocolConstants.FeatureReportLength];
            response[0] = ProtocolConstants.GetReportId;
            bool got = _transport.GetFeature(response, out int getError);
            trace?.Add(new FeatureTransfer
            {
                Direction = "GET",
                Hex = Convert.ToHexString(response),
                Ok = got,
                Win32Error = getError,
                Note = $"payload chunk {chunk + 1}/{chunks}"
            });
            if (!got)
            {
                result.FirstTransferError = getError;
                result.FailedChunkIndex = chunk;
                result.BytesRead = offset;
                return result;
            }

            if (response[0] != ProtocolConstants.GetReportId)
            {
                result.UnexpectedReportHeaderSeen = true;
            }

            int copy = Math.Min(ProtocolConstants.PayloadBytesPerChunk, length - offset);
            Array.Copy(response, 1, result.Data, offset, copy);
            offset += copy;
            result.ChunksCompleted = chunk + 1;
        }

        result.BytesRead = offset;
        result.Succeeded = offset == length;
        return result;
    }

    /// <summary>
    /// Writes a complete 2048-byte configuration using the recovery sequence that
    /// was validated on live hardware: command 0x07 header, 293 report-0x41 data
    /// chunks (last chunk padded with 0xFF, paced 4 ms apart as in the live probe),
    /// an 800 ms pause, command 0x0E to commit/reload, and a final 1500 ms pause.
    /// The caller must re-read the configuration afterwards to verify it.
    /// </summary>
    public WriteConfigResult WriteConfig(
        byte[] config,
        Action<WriteConfigProgress>? progress = null,
        Action<int>? delay = null,
        int interChunkDelayMs = 4)
    {
        ArgumentNullException.ThrowIfNull(config);
        delay ??= Thread.Sleep;

        int totalChunks = (config.Length + ProtocolConstants.PayloadBytesPerChunk - 1) / ProtocolConstants.PayloadBytesPerChunk;
        var result = new WriteConfigResult { ChunksTotal = totalChunks };

        if (config.Length != ProtocolConstants.ConfigLength)
        {
            result.Stage = "validation";
            result.ErrorMessage = $"Expected a {ProtocolConstants.ConfigLength}-byte configuration, got {config.Length} bytes.";
            result.FirstTransferError = 13;
            return result;
        }

        ChecksumReport checksums = ValidateConfig(config);
        if (!checksums.AllOk)
        {
            result.Stage = "validation";
            result.ErrorMessage = "The configuration did not pass all four checksum blocks; nothing was sent to the mouse.";
            result.FirstTransferError = 13;
            return result;
        }

        progress?.Invoke(new WriteConfigProgress
        {
            Stage = "Preparing",
            ChunksTotal = totalChunks,
            Detail = "Preparing the factory write"
        });

        byte[] header = BuildSetCommand(
            ProtocolConstants.CmdWriteMemory,
            0x00, 0x00,
            (byte)((ProtocolConstants.ConfigLength >> 8) & 0xFF),
            (byte)(ProtocolConstants.ConfigLength & 0xFF),
            0x00);

        result.HeaderOk = _transport.SetFeature(header, out int headerError);
        result.HeaderError = headerError;
        if (!result.HeaderOk)
        {
            result.Stage = "header";
            result.FirstTransferError = headerError;
            result.ErrorMessage = $"The mouse did not accept the write header (Win32 {headerError}).";
            return result;
        }

        for (int i = 0; i < totalChunks; i++)
        {
            byte[] chunk = BuildWriteChunk(config, i);
            if (!_transport.SetFeature(chunk, out int chunkError))
            {
                result.Stage = "chunk";
                result.FailedChunkIndex = i;
                result.FirstTransferError = chunkError;
                result.ErrorMessage = $"The write stopped at chunk {i + 1} of {totalChunks} (Win32 {chunkError}).";
                return result;
            }

            result.ChunksSent = i + 1;
            progress?.Invoke(new WriteConfigProgress
            {
                Stage = "Writing",
                ChunkIndex = i + 1,
                ChunksTotal = totalChunks,
                Detail = $"Writing factory settings ({i + 1} of {totalChunks})"
            });
            if (interChunkDelayMs > 0)
            {
                delay(interChunkDelayMs);
            }
        }

        progress?.Invoke(new WriteConfigProgress
        {
            Stage = "Committing",
            ChunkIndex = totalChunks,
            ChunksTotal = totalChunks,
            Detail = "Saving and reloading the configuration"
        });
        delay(800);

        byte[] commit = BuildSetCommand(0x0E, 0x00, 0x00, 0x00, 0x00, 0x00);
        result.CommitOk = _transport.SetFeature(commit, out int commitError);
        result.CommitError = commitError;
        if (!result.CommitOk)
        {
            result.Stage = "commit";
            result.FirstTransferError = commitError;
            result.ErrorMessage = $"The mouse did not accept the save command (Win32 {commitError}).";
            return result;
        }

        delay(1500);
        result.Succeeded = true;
        result.Stage = "done";
        progress?.Invoke(new WriteConfigProgress
        {
            Stage = "Done",
            ChunkIndex = totalChunks,
            ChunksTotal = totalChunks,
            Detail = "Factory settings written"
        });
        return result;
    }

    /// <summary>
    /// Builds one 8-byte report-0x41 data chunk. The final short chunk is padded
    /// with 0xFF, matching FUN_10008930 and the live-validated recovery write.
    /// </summary>
    public static byte[] BuildWriteChunk(byte[] config, int chunkIndex)
    {
        ArgumentNullException.ThrowIfNull(config);
        int offset = chunkIndex * ProtocolConstants.PayloadBytesPerChunk;
        if (offset < 0 || offset >= config.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(chunkIndex));
        }

        byte[] report = new byte[ProtocolConstants.FeatureReportLength];
        report[0] = ProtocolConstants.GetReportId;
        for (int j = 0; j < ProtocolConstants.PayloadBytesPerChunk; j++)
        {
            int source = offset + j;
            report[j + 1] = source < config.Length ? config[source] : (byte)0xFF;
        }
        return report;
    }

    public static byte[] BuildSetCommand(byte command, byte p1, byte p2, byte p3, byte p4, byte p5)
    {
        return new byte[]
        {
            ProtocolConstants.SetReportId, command, p1, p2, p3, p4, p5, 0x00
        };
    }

    public static byte[] BuildReadCommand(int address, int length)
    {
        return BuildSetCommand(
            ProtocolConstants.CmdReadMemory,
            (byte)((address >> 8) & 0xFF),
            (byte)(address & 0xFF),
            (byte)((length >> 8) & 0xFF),
            (byte)(length & 0xFF),
            0x00);
    }

    /// <summary>
    /// Checksum used by the vendor DLL: XOR 0x5A with the 8-bit sum of all bytes
    /// in the block. Recovered from FUN_10008390 and FUN_10006560/FUN_100063C0.
    /// </summary>
    public static byte Checksum(ReadOnlySpan<byte> data)
    {
        byte sum = 0;
        for (int i = 0; i < data.Length; i++)
        {
            sum = unchecked((byte)(sum + data[i]));
        }
        return (byte)(sum ^ 0x5A);
    }

    /// <summary>
    /// The four config blocks validated by ReadDeviceData_6662 (FUN_10005200).
    /// </summary>
    public static ChecksumReport ValidateConfig(ReadOnlySpan<byte> config)
    {
        var report = new ChecksumReport();
        if (config.Length < 0x122)
        {
            return report;
        }

        AddBlock(report, config, "block0 (device/settings)", 0x000, 0xA3, 0xA3);
        AddBlock(report, config, "block1 (modes/lighting/fire-macro counts)", 0xA4, 0xBF, 0xBF);
        AddBlock(report, config, "block2 (key block A)", 0xC0, 0xF0, 0xF0);
        AddBlock(report, config, "block3 (key block B)", 0xF1, 0x121, 0x121);
        return report;
    }

    private static void AddBlock(ChecksumReport report, ReadOnlySpan<byte> data, string name, int start, int checksumOffset, int endExclusive)
    {
        var block = data[start..endExclusive];
        report.Blocks.Add(new ChecksumBlockResult
        {
            Name = name,
            Start = start,
            EndExclusive = checksumOffset,
            StoredOffset = checksumOffset,
            Stored = data[checksumOffset],
            Calculated = Checksum(block)
        });
    }
}
