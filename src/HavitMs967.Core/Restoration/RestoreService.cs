using HavitMs967.Diagnostics;
using HavitMs967.Hid;
using HavitMs967.Protocol;

namespace HavitMs967.Restoration;

public enum RestoreStage
{
    Validating,
    BackingUp,
    Connecting,
    Writing,
    Committing,
    Verifying,
    Completed,
    Failed
}

public sealed class RestoreProgress
{
    public RestoreStage Stage { get; init; }
    public string Message { get; init; } = "";
    public int ChunkIndex { get; init; }
    public int ChunkTotal { get; init; }
}

public sealed class RestoreResult
{
    public bool Success { get; set; }
    public RestoreStage FinalStage { get; set; }
    public string Message { get; set; } = "";
    public string? Detail { get; set; }
    public string BackupPath { get; set; } = "";
    public string TemplatePath { get; set; } = "";
    public string TemplateSha256 { get; set; } = "";
    public int ChunksWritten { get; set; }
    public int ChunksTotal { get; set; }
    public InspectionReport? VerificationReport { get; set; }
}

/// <summary>
/// Guarded recovery flow for the live-validated repair:
///   1. validate the template and current read,
///   2. back up the current 2048-byte configuration to disk,
///   3. write the complete vendor template (0x07 + 293 chunks + 0x0E),
///   4. re-read and require a byte-for-byte match before reporting success.
/// If the backup cannot be saved, nothing is written to the mouse.
/// </summary>
public sealed class RestoreService
{
    public RestoreResult Restore(
        FactoryTemplateInfo template,
        InspectionReport current,
        string backupDirectory,
        IProgress<RestoreProgress>? progress = null,
        Action<int>? delay = null)
    {
        delay ??= Thread.Sleep;
        var result = new RestoreResult
        {
            TemplatePath = template.Path,
            TemplateSha256 = template.Sha256,
            ChunksTotal = (template.Bytes.Length + ProtocolConstants.PayloadBytesPerChunk - 1) / ProtocolConstants.PayloadBytesPerChunk
        };

        void Report(RestoreStage stage, string message, int chunk = 0)
        {
            progress?.Report(new RestoreProgress
            {
                Stage = stage,
                Message = message,
                ChunkIndex = chunk,
                ChunkTotal = result.ChunksTotal
            });
        }

        RestoreResult Fail(RestoreStage stage, string message, string? detail = null)
        {
            result.Success = false;
            result.FinalStage = RestoreStage.Failed;
            result.Message = message;
            result.Detail = detail;
            progress?.Report(new RestoreProgress
            {
                Stage = RestoreStage.Failed,
                Message = message,
                ChunkIndex = result.ChunksWritten,
                ChunkTotal = result.ChunksTotal
            });
            return result;
        }

        Report(RestoreStage.Validating, "Checking the factory template and current mouse settings");

        if (template.Bytes.Length != ProtocolConstants.ConfigLength ||
            !Sunplus6662Protocol.ValidateConfig(template.Bytes).AllOk)
        {
            return Fail(RestoreStage.Validating, "The factory template is not valid, so nothing was changed.");
        }

        HidInterfaceInfo? iface = current.SelectedInterface;
        if (iface is null || current.ConfigRead is not { Succeeded: true } read || current.Config is null || read.Data.Length != ProtocolConstants.ConfigLength)
        {
            return Fail(RestoreStage.Validating,
                "Havit Open needs a complete, uninterrupted read of the mouse before it can restore it. Scan again first.");
        }

        if (iface.VendorId != template.Config.HeaderVendorId || iface.ProductId != template.Config.HeaderProductId)
        {
            return Fail(RestoreStage.Validating,
                "The factory template does not match the connected mouse, so nothing was changed.");
        }

        Report(RestoreStage.BackingUp, "Saving a backup of the current settings");

        byte[] backup = read.Data.ToArray();
        string backupPath;
        try
        {
            Directory.CreateDirectory(backupDirectory);
            string stem = $"havit-ms967-backup-{DateTime.Now:yyyyMMdd-HHmmss}";
            backupPath = Path.Combine(backupDirectory, stem + ".bin");
            int suffix = 2;
            while (File.Exists(backupPath))
            {
                backupPath = Path.Combine(backupDirectory, $"{stem}-{suffix++}.bin");
            }
            File.WriteAllBytes(backupPath, backup);
            if (!File.Exists(backupPath) || new FileInfo(backupPath).Length != ProtocolConstants.ConfigLength)
            {
                throw new IOException("The backup file was not written completely.");
            }
            result.BackupPath = backupPath;
        }
        catch (Exception ex)
        {
            return Fail(RestoreStage.BackingUp,
                "Havit Open could not save a backup of your current settings, so it stopped before changing anything.",
                ex.Message);
        }

        Report(RestoreStage.Connecting, "Connecting to the mouse for the restore");

        if (!HidDevice.TryOpen(iface.DevicePath, out HidDevice? device, out int openError) || device is null)
        {
            return Fail(RestoreStage.Connecting,
                "The mouse could not be opened for the restore. Close the official MS967 app, keep the mouse connected and try again.",
                $"CreateFileW failed with Win32 {openError} ({NativeWin32.GetName(openError)}).");
        }

        using (device)
        {
            var protocol = new Sunplus6662Protocol(device);
            HandshakeResult handshake = protocol.Handshake();
            if (!handshake.Succeeded)
            {
                return Fail(RestoreStage.Connecting,
                    "The mouse did not answer the restore handshake. Unplug it for 30 seconds, reconnect it and scan again before retrying.",
                    $"Handshake failed: setOk={handshake.SetFeatureOk} (Win32 {handshake.SetFeatureError}), getOk={handshake.GetFeatureOk} (Win32 {handshake.GetFeatureError}), ack={handshake.Acknowledged}, status=0x{handshake.StatusByte:X2}.");
            }

            WriteConfigResult write = protocol.WriteConfig(template.Bytes, wp =>
            {
                switch (wp.Stage)
                {
                    case "Preparing":
                        Report(RestoreStage.Writing, "Starting the factory settings write", 0);
                        break;
                    case "Writing":
                        Report(RestoreStage.Writing, "Writing factory settings", wp.ChunkIndex);
                        break;
                    case "Committing":
                        Report(RestoreStage.Committing, "Saving and reloading the configuration", result.ChunksTotal);
                        break;
                }
            }, delay);

            result.ChunksWritten = write.ChunksSent;
            if (!write.Succeeded)
            {
                string userMessage = write.Stage switch
                {
                    "header" => "The mouse did not accept the restore header. Unplug it for 30 seconds, reconnect it and scan again.",
                    "chunk" => "The restore was interrupted while writing. Keep the mouse connected, scan again and retry the restore.",
                    "commit" => "The settings were sent, but the mouse did not confirm the save. Unplug it for 30 seconds, reconnect it and scan again.",
                    _ => "The restore did not complete. Keep the mouse connected, scan again and retry."
                };
                return Fail(RestoreStage.Writing, userMessage, write.ErrorMessage);
            }
        }

        Report(RestoreStage.Verifying, "Reading the mouse again to verify the factory settings");

        InspectionReport? verify = null;
        bool matched = false;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            verify = Inspector.Inspect(new InspectionOptions
            {
                VendorId = template.Config.HeaderVendorId,
                ProductId = template.Config.HeaderProductId
            });

            matched = verify.ConfigRead is { Succeeded: true } &&
                      verify.Config is not null &&
                      verify.Config.Raw.AsSpan().SequenceEqual(template.Bytes);
            if (matched)
            {
                break;
            }

            if (attempt < 2)
            {
                delay(700);
            }
        }

        result.VerificationReport = verify;
        if (!matched)
        {
            string detail = verify is null
                ? "No verification read was returned."
                : $"Verification scan exit code {verify.ExitCode} ({verify.Outcome}); bytes read {verify.ConfigRead?.BytesRead ?? 0}/{verify.ConfigRead?.RequestedLength ?? ProtocolConstants.ConfigLength}; SHA-256 {(verify.Config is null ? "(none)" : verify.Config.RawConfigSha256)}.";
            return Fail(RestoreStage.Verifying,
                "The factory settings were written, but the verification read did not match. Scan again to see the mouse's current state.",
                detail);
        }

        result.Success = true;
        result.FinalStage = RestoreStage.Completed;
        result.Message = "Factory settings restored and verified";
        Report(RestoreStage.Completed, "Factory settings restored and verified", result.ChunksTotal);
        return result;
    }
}
