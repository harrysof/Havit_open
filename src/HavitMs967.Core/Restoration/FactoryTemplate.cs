using HavitMs967.Config;
using HavitMs967.Protocol;
using Microsoft.Win32;

namespace HavitMs967.Restoration;

/// <summary>
/// A validated 2048-byte configuration image that can be written back to the mouse.
/// For the Havit MS967 this is the vendor's own SPCP665x005AData_Cfg1.bin file.
/// </summary>
public sealed class FactoryTemplateInfo
{
    public string Path { get; init; } = "";
    public byte[] Bytes { get; init; } = Array.Empty<byte>();
    public ParsedConfig Config { get; init; } = new();
    public string Sha256 => Config.RawConfigSha256;
    public string FileName => System.IO.Path.GetFileName(Path);
}

public static class FactoryTemplateValidator
{
    public const string TemplateFileName = "SPCP665x005AData_Cfg1.bin";

    public static bool TryLoad(
        string path,
        out FactoryTemplateInfo? info,
        out string error,
        ushort expectedVendorId = 0x1BCF,
        ushort expectedProductId = 0x08B8)
    {
        info = null;
        error = "";

        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                error = "The factory template file was not found.";
                return false;
            }

            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length != ProtocolConstants.ConfigLength)
            {
                error = $"That file is {bytes.Length} bytes. A Havit MS967 configuration must be exactly {ProtocolConstants.ConfigLength} bytes.";
                return false;
            }

            ChecksumReport checksums = Sunplus6662Protocol.ValidateConfig(bytes);
            if (!checksums.AllOk)
            {
                error = "That file did not pass its built-in integrity checks, so it cannot be used for a restore.";
                return false;
            }

            ParsedConfig config = DeviceConfigParser.Parse(bytes);
            if (config.HeaderVendorId != expectedVendorId || config.HeaderProductId != expectedProductId)
            {
                error = $"That file belongs to a different device ({config.HeaderVendorId:X4}:{config.HeaderProductId:X4}), not a Havit MS967 ({expectedVendorId:X4}:{expectedProductId:X4}).";
                return false;
            }

            if (config.ProductStringLooksCorrupt)
            {
                error = "The device-name field in that file is damaged, so it is not a clean factory template.";
                return false;
            }

            int stages = Math.Clamp(config.DpiStageCountRaw, 1, 8);
            if (config.DpiStageCountRaw > 8 || config.ActiveDpiStageRaw < 1 || config.ActiveDpiStageRaw > stages)
            {
                error = "The DPI stages in that file are invalid, so it is not a clean factory template.";
                return false;
            }

            info = new FactoryTemplateInfo
            {
                Path = System.IO.Path.GetFullPath(path),
                Bytes = bytes,
                Config = config
            };
            return true;
        }
        catch (Exception ex)
        {
            error = "The factory template could not be read: " + ex.Message;
            return false;
        }
    }
}

public static class FactoryTemplateLocator
{
    /// <summary>
    /// Looks for the official vendor template in the places a normal installation
    /// puts it. No vendor files are bundled with Havit Open.
    /// </summary>
    public static FactoryTemplateInfo? FindDefault()
    {
        foreach (string candidate in CandidatePaths())
        {
            if (File.Exists(candidate) &&
                FactoryTemplateValidator.TryLoad(candidate, out FactoryTemplateInfo? info, out _) &&
                info is not null)
            {
                return info;
            }
        }
        return null;
    }

    public static IReadOnlyList<string> CandidatePaths()
    {
        var paths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? path)
        {
            if (!string.IsNullOrWhiteSpace(path) && seen.Add(path))
            {
                paths.Add(path);
            }
        }

        string baseDir = AppContext.BaseDirectory;
        Add(Path.Combine(baseDir, "templates", FactoryTemplateValidator.TemplateFileName));
        Add(Path.Combine(baseDir, FactoryTemplateValidator.TemplateFileName));

        foreach (string root in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
                 })
        {
            if (!string.IsNullOrWhiteSpace(root))
            {
                Add(Path.Combine(root, "MS967 Gaming Mouse", FactoryTemplateValidator.TemplateFileName));
            }
        }

        foreach (string dir in RegistryInstallDirectories())
        {
            Add(Path.Combine(dir, FactoryTemplateValidator.TemplateFileName));
            Add(Path.Combine(dir, "Res", FactoryTemplateValidator.TemplateFileName));
            Add(Path.Combine(dir, "Data", FactoryTemplateValidator.TemplateFileName));
        }

        return paths;
    }

    private static IEnumerable<string> RegistryInstallDirectories()
    {
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (RegistryHive hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using RegistryKey? uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    if (uninstall is null)
                    {
                        continue;
                    }

                    foreach (string subName in uninstall.GetSubKeyNames())
                    {
                        try
                        {
                            using RegistryKey? entry = uninstall.OpenSubKey(subName);
                            if (entry is null)
                            {
                                continue;
                            }

                            string displayName = entry.GetValue("DisplayName") as string ?? "";
                            if (displayName.IndexOf("MS967", StringComparison.OrdinalIgnoreCase) < 0 &&
                                displayName.IndexOf("Havit", StringComparison.OrdinalIgnoreCase) < 0)
                            {
                                continue;
                            }

                            string? location = (entry.GetValue("InstallLocation") as string)?.Trim().Trim('"');
                            if (!string.IsNullOrWhiteSpace(location) && Directory.Exists(location) && seen.Add(location))
                            {
                                results.Add(location);
                            }

                            string? icon = (entry.GetValue("DisplayIcon") as string)?.Trim().Trim('"');
                            if (!string.IsNullOrWhiteSpace(icon))
                            {
                                string? dir = Path.GetDirectoryName(icon);
                                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir) && seen.Add(dir))
                                {
                                    results.Add(dir);
                                }
                            }
                        }
                        catch
                        {
                            // Registry entries are best-effort hints only.
                        }
                    }
                }
                catch
                {
                    // Registry access is optional; Program Files and next-to-exe paths still work.
                }
            }
        }

        return results;
    }
}
