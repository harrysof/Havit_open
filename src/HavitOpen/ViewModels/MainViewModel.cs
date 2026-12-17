using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;
using HavitMs967.Config;
using HavitMs967.Diagnostics;
using HavitMs967.Hid;
using HavitMs967.Protocol;
using HavitMs967.Restoration;

namespace HavitOpen.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    public const string AppName = "Havit Open";
    public const string AppVersion = "2.0.0";
    public const string DefaultTemplatePath = @"C:\Program Files (x86)\MS967 Gaming Mouse\SPCP665x005AData_Cfg1.bin";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly RestoreService _restoreService = new();
    private readonly string _backupDirectory;

    private InspectionReport? _report;
    private FactoryTemplateInfo? _template;
    private AppPage _currentPage = AppPage.Device;
    private DeviceState _state = DeviceState.Scanning;
    private bool _isScanning;
    private bool _isRestoring;
    private bool _isRestoreConfirmed;
    private bool _restoreSucceeded;
    private bool _restoreFailed;
    private bool _canReadConfig;
    private bool _canRestoreNow;
    private string _restoreHelperText = "";
    private Brush _restoreHelperBrush = Palette.InkSoft;
    private DateTime _lastRestoreUiUpdate;
    private int _toastVersion;

    public MainViewModel()
    {
        _backupDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HavitOpen", "Backups");
        BackupFolderDisplay = _backupDirectory;
        _template = FactoryTemplateLocator.FindDefault();
        RebuildAllReportUi();
        UpdateStateDependentUi();
    }

    // ---------------------------------------------------------------- navigation / busy
    public AppPage CurrentPage => _currentPage;
    public bool IsDevicePage => _currentPage == AppPage.Device;
    public bool IsSettingsPage => _currentPage == AppPage.Settings;
    public bool IsRestorePage => _currentPage == AppPage.Restore;
    public bool IsHelpPage => _currentPage == AppPage.Help;

    public bool IsScanning => _isScanning;
    public bool IsRestoring => _isRestoring;
    public bool IsBusy => _isScanning || _isRestoring;
    public bool CanInteract => !IsBusy;

    public string VersionText => $"Version {AppVersion}";
    public string BackupFolderDisplay { get; }

    // ---------------------------------------------------------------- title bar / hero
    public DeviceState State => _state;
    public string StatusPillText { get; private set; } = "";
    public Brush StatusDotBrush { get; private set; } = Palette.ScanBlue;
    public Brush StatusPillBackground { get; private set; } = Palette.PrimarySoft;
    public Brush StatusPillForeground { get; private set; } = Palette.Primary;

    public string HeroEyebrow { get; private set; } = "";
    public string HeroTitle { get; private set; } = "";
    public string HeroBody { get; private set; } = "";
    public string HeroActionText { get; private set; } = "";
    public bool HeroActionEnabled { get; private set; }
    public Brush HeroGlowBrush { get; private set; } = Palette.Alpha("#8BC9FF", 0x30);
    public Brush MouseAccentBrush { get; private set; } = Palette.ScanBlue;
    public Brush MouseButtonFillBrush { get; private set; } = Palette.Alpha("#8BC9FF", 0x33);
    public Brush HeroBadgeBackgroundBrush { get; private set; } = Palette.ScanBlue;
    public Brush HeroBadgeForegroundBrush { get; private set; } = Palette.DeepNavyText;
    public string HeroBadgeGlyph { get; private set; } = "…";
    public string LastScannedText { get; private set; } = "Not scanned yet";

    // ---------------------------------------------------------------- stats strip
    public string PollingRateValue { get; private set; } = "—";
    public string PollingRateHint { get; private set; } = "USB report rate";
    public string ActiveDpiValue { get; private set; } = "—";
    public string ActiveDpiHint { get; private set; } = "Active sensitivity";
    public string DpiStagesValue { get; private set; } = "—";
    public string DpiStagesHint { get; private set; } = "Quick-switch levels";
    public string LightingValue { get; private set; } = "—";
    public string LightingHint { get; private set; } = "Lighting effect";

    // ---------------------------------------------------------------- device / health card
    public bool HasReport => _report is not null;
    public bool HasConfig => _report?.Config is not null;
    public IReadOnlyList<DpiStageItem> DpiStages { get; private set; } = Array.Empty<DpiStageItem>();
    public string DpiCardHint { get; private set; } = "";
    public IReadOnlyList<HealthCheckItem> HealthRows { get; private set; } = Array.Empty<HealthCheckItem>();
    public string HealthBadgeText { get; private set; } = "No data";
    public Brush HealthBadgeBackground { get; private set; } = Palette.SurfaceMuted;
    public Brush HealthBadgeForeground { get; private set; } = Palette.InkSoft;
    public string HealthSummary { get; private set; } = "Scan your mouse to check its saved settings.";
    public Brush HealthSummaryBrush { get; private set; } = Palette.InkSoft;

    // ---------------------------------------------------------------- settings page
    public string SettingsProductName { get; private set; } = "—";
    public string SettingsPollingRate { get; private set; } = "—";
    public string SettingsActiveDpi { get; private set; } = "—";
    public string SettingsDpiStagesSummary { get; private set; } = "—";
    public string SettingsRotation { get; private set; } = "—";
    public string SettingsLightingMode { get; private set; } = "—";
    public string SettingsLightingSpeed { get; private set; } = "—";
    public IReadOnlyList<FireKeyItem> FireKeys { get; private set; } = Array.Empty<FireKeyItem>();
    public string MacrosText { get; private set; } = "—";
    public string PatchText { get; private set; } = "—";
    public IReadOnlyList<ColorSwatchItem> PaletteColors { get; private set; } = Array.Empty<ColorSwatchItem>();
    public string PaletteCaption { get; private set; } = "";
    public bool ShowSettingsIssueNote { get; private set; }
    public string SettingsIssueNote { get; private set; } = "";

    // ---------------------------------------------------------------- restore page
    public bool HasTemplate => _template is not null;
    public string TemplateStatusText { get; private set; } = "";
    public Brush TemplateStatusBackground { get; private set; } = Palette.SuccessBg;
    public Brush TemplateStatusForeground { get; private set; } = Palette.SuccessInk;
    public string TemplatePathDisplay { get; private set; } = "";
    public string TemplateFingerprintDisplay { get; private set; } = "—";
    public IReadOnlyList<CompareRowItem> CompareRows { get; private set; } = Array.Empty<CompareRowItem>();
    public bool IsRestoreConfirmed
    {
        get => _isRestoreConfirmed;
        set
        {
            if (SetProperty(ref _isRestoreConfirmed, value))
            {
                UpdateRestoreReadinessFields();
            }
        }
    }
    public bool CanRestoreNow => _canRestoreNow;
    public string RestoreHelperText => _restoreHelperText;
    public Brush RestoreHelperBrush => _restoreHelperBrush;
    public bool ShowRestoreSetup => !_isRestoring && !_restoreSucceeded;
    public bool ShowRestoreProgress => _isRestoring;
    public bool ShowRestoreSuccess => _restoreSucceeded && !_isRestoring;
    public bool RestoreFailed => _restoreFailed;
    public string RestoreErrorTitle { get; private set; } = "";
    public string RestoreErrorDetail { get; private set; } = "";
    public bool HasRestoreErrorDetail => !string.IsNullOrWhiteSpace(RestoreErrorDetail);
    public string RestoreErrorBackupPath { get; private set; } = "";
    public bool HasRestoreErrorBackup => !string.IsNullOrWhiteSpace(RestoreErrorBackupPath);
    public int RestorePercent { get; private set; }
    public string RestoreProgressTitle { get; private set; } = "";
    public string RestoreProgressDetail { get; private set; } = "";
    public IReadOnlyList<RestoreStepItem> RestoreSteps { get; private set; } = Array.Empty<RestoreStepItem>();
    public string RestoreSuccessBackupPath { get; private set; } = "";
    public string RestoreSuccessFingerprint { get; private set; } = "";

    // ---------------------------------------------------------------- help page
    public IReadOnlyList<DetailRowItem> DetailRows { get; private set; } = Array.Empty<DetailRowItem>();
    public bool HasDetailRows => DetailRows.Count > 0;
    public IReadOnlyList<InsightItem> Insights { get; private set; } = Array.Empty<InsightItem>();
    public bool HasInsights => Insights.Count > 0;
    public IReadOnlyList<FindingItem> Findings { get; private set; } = Array.Empty<FindingItem>();
    public bool HasFindings => Findings.Count > 0;

    // ---------------------------------------------------------------- toast
    public bool HasToast { get; private set; }
    public string ToastMessage { get; private set; } = "";
    public Brush ToastBackground { get; private set; } = Palette.Ink;
    public Brush ToastForeground { get; private set; } = Palette.White;
    public string ToastGlyph { get; private set; } = "✓";

    // ---------------------------------------------------------------- navigation / scan
    public void NavigateTo(AppPage page)
    {
        if (IsBusy)
        {
            return;
        }

        if (page == AppPage.Device && (_restoreSucceeded || _restoreFailed))
        {
            ResetRestoreTransient();
            RebuildRestoreUi();
        }

        _currentPage = page;
        OnPropertyChanged(nameof(CurrentPage));
        OnPropertyChanged(nameof(IsDevicePage));
        OnPropertyChanged(nameof(IsSettingsPage));
        OnPropertyChanged(nameof(IsRestorePage));
        OnPropertyChanged(nameof(IsHelpPage));
    }

    public async Task ScanAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ResetRestoreTransient();
        _isScanning = true;
        _state = DeviceState.Scanning;
        UpdateStateDependentUi();
        UpdateRestoreReadinessFields();
        RefreshAll();

        InspectionReport report;
        try
        {
            report = await Task.Run(() => Inspector.Inspect(new InspectionOptions()));
        }
        catch (Exception ex)
        {
            report = new InspectionReport
            {
                Success = false,
                Outcome = "unexpected-error",
                ExitCode = 1,
                Findings =
                {
                    new DiagnosticFinding
                    {
                        Id = "UNEXPECTED",
                        Severity = "error",
                        Title = "The scan stopped unexpectedly",
                        Explanation = ex.Message,
                        Technical = ex.ToString()
                    }
                }
            };
        }

        _isScanning = false;
        ApplyReport(report);
    }

    public async Task RunHeroActionAsync()
    {
        if (IsBusy)
        {
            return;
        }

        switch (_state)
        {
            case DeviceState.Healthy:
                NavigateTo(AppPage.Settings);
                break;
            case DeviceState.NeedsRepair:
                NavigateTo(AppPage.Restore);
                break;
            case DeviceState.NotFound:
            case DeviceState.Error:
                await ScanAsync();
                break;
        }
    }

    private void ApplyReport(InspectionReport report)
    {
        _report = report;
        _state = ComputeState(report);
        RebuildAllReportUi();
        UpdateStateDependentUi();
        UpdateRestoreReadinessFields();
        RefreshAll();
    }

#if DEBUG
    private bool _devPreviewMode;

    /// <summary>Debug-build-only entry point for UI previews from saved configuration dumps.</summary>
    public void LoadPreviewReport(InspectionReport report)
    {
        _devPreviewMode = true;
        _isScanning = false;
        ApplyReport(report);
    }
#endif

    private static DeviceState ComputeState(InspectionReport report)
    {
        if (report.ConfigRead is { Succeeded: true } && report.Config is not null)
        {
            ParsedConfig cfg = report.Config;
            bool checksFailed = report.Checksums is { AllOk: false };
            bool corruptName = cfg.ProductStringLooksCorrupt;
            int stages = Math.Clamp(cfg.DpiStageCountRaw, 1, 8);
            bool badDpi = cfg.DpiStageCountRaw > 8 || cfg.ActiveDpiStageRaw < 1 || cfg.ActiveDpiStageRaw > stages;
            if (checksFailed || corruptName || badDpi)
            {
                return DeviceState.NeedsRepair;
            }
            return report.Success ? DeviceState.Healthy : DeviceState.Error;
        }

        return report.ExitCode is 2 or 3 ? DeviceState.NotFound : DeviceState.Error;
    }

    // ---------------------------------------------------------------- state-dependent hero / title bar
    private void UpdateStateDependentUi()
    {
        string accentHex;
        switch (_state)
        {
            case DeviceState.Healthy:
                StatusPillText = "Connected";
                StatusDotBrush = Palette.Success;
                StatusPillBackground = Palette.SuccessBg;
                StatusPillForeground = Palette.SuccessInk;
                HeroEyebrow = "Havit MS967 Gaming Mouse";
                HeroTitle = "Everything checks out";
                HeroBody = "Your mouse connected, replied correctly, and its saved settings passed all four integrity checks.";
                HeroActionText = "View mouse settings";
                HeroBadgeGlyph = "✓";
                HeroBadgeBackgroundBrush = Palette.Teal;
                HeroBadgeForegroundBrush = Palette.DeepNavyText;
                accentHex = "#5BE6D0";
                break;
            case DeviceState.NeedsRepair:
                StatusPillText = "Needs restore";
                StatusDotBrush = Palette.Warning;
                StatusPillBackground = Palette.WarningBg;
                StatusPillForeground = Palette.WarningInk;
                HeroEyebrow = "Havit MS967 Gaming Mouse";
                HeroTitle = "Your mouse needs a fresh start";
                HeroBody = "Its saved settings didn't pass the built-in checks. That can leave the buttons unresponsive even though the pointer and lights still work. A factory restore can rebuild them.";
                HeroActionText = "Go to factory restore";
                HeroBadgeGlyph = "!";
                HeroBadgeBackgroundBrush = Palette.Amber;
                HeroBadgeForegroundBrush = Palette.Brush("#2B1C05");
                accentHex = "#FFB65C";
                break;
            case DeviceState.NotFound:
                StatusPillText = "Not connected";
                StatusDotBrush = Palette.InkFaint;
                StatusPillBackground = Palette.Brush("#EDF1F6");
                StatusPillForeground = Palette.Brush("#536175");
                HeroEyebrow = "Havit MS967 Gaming Mouse";
                HeroTitle = "We couldn't find your mouse";
                HeroBody = "Connect your Havit MS967 with a USB cable (or turn it on), close the official MS967 app if it is open, then scan again.";
                HeroActionText = "Scan again";
                HeroBadgeGlyph = "?";
                HeroBadgeBackgroundBrush = Palette.SlateBadge;
                HeroBadgeForegroundBrush = Palette.Brush("#172638");
                accentHex = "#9FB3CB";
                break;
            case DeviceState.Error:
                StatusPillText = "Check failed";
                StatusDotBrush = Palette.InkFaint;
                StatusPillBackground = Palette.Brush("#EDF1F6");
                StatusPillForeground = Palette.Brush("#536175");
                HeroEyebrow = "Havit MS967 Gaming Mouse";
                HeroTitle = "We couldn't finish the check";
                HeroBody = ErrorBodyFor(_report);
                HeroActionText = "Scan again";
                HeroBadgeGlyph = "!";
                HeroBadgeBackgroundBrush = Palette.SlateBadge;
                HeroBadgeForegroundBrush = Palette.Brush("#172638");
                accentHex = "#9FB3CB";
                break;
            default:
                StatusPillText = "Checking…";
                StatusDotBrush = Palette.Primary;
                StatusPillBackground = Palette.PrimarySoft;
                StatusPillForeground = Palette.Primary;
                HeroEyebrow = "Havit MS967 Gaming Mouse";
                HeroTitle = "Checking your mouse…";
                HeroBody = "Reading its settings and running the built-in integrity checks. This only takes a moment.";
                HeroActionText = "Scanning…";
                HeroBadgeGlyph = "…";
                HeroBadgeBackgroundBrush = Palette.ScanBlue;
                HeroBadgeForegroundBrush = Palette.DeepNavyText;
                accentHex = "#8BC9FF";
                break;
        }

        MouseAccentBrush = Palette.Brush(accentHex);
        MouseButtonFillBrush = Palette.Alpha(accentHex, 0x33);
        HeroGlowBrush = Palette.Alpha(accentHex, 0x30);
        HeroActionEnabled = !IsBusy && _state != DeviceState.Scanning;
    }

    private static string ErrorBodyFor(InspectionReport? report)
    {
        int code = report?.ExitCode ?? 0;
        return code switch
        {
            4 => "Windows found the mouse, but another program may be holding it open. Close the official MS967 app, reconnect the mouse and scan again.",
            5 or 6 or 7 => "The mouse was found, but it didn't finish the startup handshake. Close the official MS967 app, try another USB port and scan again.",
            8 or 9 => "The mouse started answering, but the settings read was interrupted. Unplug it for 30 seconds, reconnect it and scan again.",
            _ => "Something interrupted the scan before it could finish. Reconnect the mouse and scan again."
        };
    }

    // ---------------------------------------------------------------- rebuild everything from report/template
    private void RebuildAllReportUi()
    {
        BuildDeviceUi();
        BuildSettingsUi();
        RebuildRestoreUi();
        BuildHelpUi();
    }

    private void BuildDeviceUi()
    {
        InspectionReport? report = _report;
        ParsedConfig? cfg = report?.Config;

        if (report is null)
        {
            LastScannedText = "Not scanned yet";
        }
        else
        {
            TimeSpan age = DateTimeOffset.Now - report.Timestamp;
            LastScannedText = age.TotalSeconds < 90
                ? "Scanned just now"
                : $"Scanned at {report.Timestamp.ToLocalTime():HH:mm}";
        }

        if (cfg is null)
        {
            PollingRateValue = "—";
            PollingRateHint = "USB report rate";
            ActiveDpiValue = "—";
            ActiveDpiHint = "Active sensitivity";
            DpiStagesValue = "—";
            DpiStagesHint = "Quick-switch levels";
            LightingValue = "—";
            LightingHint = "Lighting effect";
            DpiStages = Array.Empty<DpiStageItem>();
            DpiCardHint = "Scan your mouse to see its DPI stages.";
            HealthRows = Array.Empty<HealthCheckItem>();
            HealthBadgeText = report is null ? "No data" : "Unavailable";
            HealthBadgeBackground = Palette.SurfaceMuted;
            HealthBadgeForeground = Palette.InkSoft;
            HealthSummary = report is null ? "Scan your mouse to check its saved settings." : "The saved settings could not be read, so there is nothing to check yet.";
            HealthSummaryBrush = Palette.InkSoft;
            return;
        }

        int stageCount = Math.Clamp(cfg.DpiStageCountRaw, 1, 8);
        int activeStage = Math.Clamp(cfg.ActiveDpiStageRaw, 1, 8);
        var stages = new List<DpiStageItem>();
        foreach (DpiStageInfo s in cfg.DpiStages.Where(s => s.Active))
        {
            bool active = s.Stage == activeStage;
            Brush dot = s.Color is not null ? Palette.FromRgb(s.Color.R, s.Color.G, s.Color.B) : Palette.Ink;
            stages.Add(new DpiStageItem
            {
                Number = s.Stage,
                DpiText = $"{s.Dpi:N0}",
                Caption = active ? $"Stage {s.Stage} · Active" : $"Stage {s.Stage}",
                IsActive = active,
                DotBrush = dot,
                DotRingBrush = active ? Palette.Alpha("#FFFFFF", 0x66) : Palette.Line,
                Background = active ? Palette.DarkCard : Palette.SurfaceMuted,
                BorderBrush = active ? Palette.DarkCard : Palette.Line,
                ValueBrush = active ? Palette.White : Palette.Ink,
                CaptionBrush = active ? Palette.DarkCardMuted : Palette.InkSoft
            });
        }
        DpiStages = stages;
        DpiCardHint = $"{stageCount} configured stage{(stageCount == 1 ? "" : "s")} · switch with the DPI button";

        PollingRateValue = ShortRate(cfg.ReportRateIndex);
        PollingRateHint = "USB report rate";
        ActiveDpiValue = $"{cfg.ActiveDpi?.Dpi ?? 0:N0}";
        ActiveDpiHint = $"Stage {activeStage} of {stageCount}";
        DpiStagesValue = stageCount.ToString();
        DpiStagesHint = "Quick-switch levels";
        LightingValue = cfg.LedModeName;
        LightingHint = $"Speed level {cfg.LightingSpeedLevel}";

        var rows = new List<HealthCheckItem>();
        if (report?.Checksums is { Blocks.Count: > 0 } checks)
        {
            (string Title, string Subtitle)[] labels =
            {
                ("Core settings", "Polling, DPI, lighting & name"),
                ("Lighting & profiles", "Modes and rapid-fire setup"),
                ("Button map A", "Saved button assignments"),
                ("Button map B", "Saved button assignments")
            };

            for (int i = 0; i < checks.Blocks.Count; i++)
            {
                ChecksumBlockResult b = checks.Blocks[i];
                (string title, string subtitle) = i < labels.Length ? labels[i] : (b.Name, $"Block at 0x{b.Start:X3}");
                rows.Add(MakeHealthRow(title, subtitle, b.Ok, b.Ok ? "OK" : "Check failed"));
            }
        }

        rows.Add(MakeHealthRow("Saved device name",
            cfg.ProductStringLooksCorrupt ? "Unexpected bytes detected" : $"\"{cfg.ProductString}\"",
            !cfg.ProductStringLooksCorrupt,
            cfg.ProductStringLooksCorrupt ? "Damaged" : "OK"));
        HealthRows = rows;

        bool blocksOk = report?.Checksums?.AllOk == true;
        int badCount = report?.Checksums?.FailedCount ?? 0;
        int blockCount = report?.Checksums?.Blocks.Count ?? 4;
        int rawStageCount = cfg.DpiStageCountRaw;
        bool dpiOk = rawStageCount >= 1 && rawStageCount <= 8 && cfg.ActiveDpiStageRaw >= 1 && cfg.ActiveDpiStageRaw <= rawStageCount;
        bool nameOk = !cfg.ProductStringLooksCorrupt;
        bool framed = report?.Handshake?.ReplyFormat == HandshakeReplyFormat.Framed;

        if (!blocksOk)
        {
            HealthBadgeText = "Needs restore";
            HealthBadgeBackground = Palette.WarningBg;
            HealthBadgeForeground = Palette.WarningInk;
            HealthSummary = $"{badCount} of {blockCount} saved-setting checks failed. A factory restore rebuilds these settings.";
            HealthSummaryBrush = Palette.WarningInk;
        }
        else if (!nameOk)
        {
            HealthBadgeText = "Needs attention";
            HealthBadgeBackground = Palette.WarningBg;
            HealthBadgeForeground = Palette.WarningInk;
            HealthSummary = "The integrity checks passed, but the saved device name is damaged. Factory restore can fix it.";
            HealthSummaryBrush = Palette.WarningInk;
        }
        else if (!dpiOk)
        {
            HealthBadgeText = "Needs restore";
            HealthBadgeBackground = Palette.WarningBg;
            HealthBadgeForeground = Palette.WarningInk;
            HealthSummary = "The saved DPI stage setup is out of range. A factory restore rebuilds it.";
            HealthSummaryBrush = Palette.WarningInk;
        }
        else
        {
            HealthBadgeText = "All checks passed";
            HealthBadgeBackground = Palette.SuccessBg;
            HealthBadgeForeground = Palette.SuccessInk;
            if (framed)
            {
                HealthSummary = "All four checks passed. Newer firmware may confuse the official app, but Havit Open handles it.";
            }
            else
            {
                HealthSummary = "All four checks passed. Your saved settings are intact.";
            }
            HealthSummaryBrush = Palette.InkSoft;
        }
    }

    private static HealthCheckItem MakeHealthRow(string title, string subtitle, bool ok, string stateText)
    {
        return new HealthCheckItem
        {
            Title = title,
            Subtitle = subtitle,
            StateText = stateText,
            Ok = ok,
            Glyph = ok ? "✓" : "!",
            GlyphBrush = ok ? Palette.Success : Palette.Warning,
            BadgeBackground = ok ? Palette.SuccessBg : Palette.WarningBg,
            BadgeForeground = ok ? Palette.SuccessInk : Palette.WarningInk,
            StateBackground = ok ? Palette.SuccessBg : Palette.WarningBg,
            StateForeground = ok ? Palette.SuccessInk : Palette.WarningInk
        };
    }

    private void BuildSettingsUi()
    {
        ParsedConfig? cfg = _report?.Config;
        if (cfg is null)
        {
            SettingsProductName = "—";
            SettingsPollingRate = "—";
            SettingsActiveDpi = "—";
            SettingsDpiStagesSummary = "—";
            SettingsRotation = "—";
            SettingsLightingMode = "—";
            SettingsLightingSpeed = "—";
            FireKeys = Array.Empty<FireKeyItem>();
            MacrosText = "—";
            PatchText = "—";
            PaletteColors = Array.Empty<ColorSwatchItem>();
            PaletteCaption = "";
            ShowSettingsIssueNote = false;
            SettingsIssueNote = "";
            return;
        }

        SettingsProductName = cfg.ProductStringLooksCorrupt
            ? $"\"{EscapeVisible(cfg.ProductString)}\" (damaged)"
            : $"\"{cfg.ProductString}\"";
        SettingsPollingRate = ShortRate(cfg.ReportRateIndex);
        SettingsActiveDpi = $"{cfg.ActiveDpi?.Dpi ?? 0:N0} DPI";
        int stageCount = Math.Clamp(cfg.DpiStageCountRaw, 1, 8);
        SettingsDpiStagesSummary = $"{stageCount} stage{(stageCount == 1 ? "" : "s")}";
        SettingsRotation = $"{cfg.SensorRotationDegrees}°";
        SettingsLightingMode = cfg.LedModeName;
        SettingsLightingSpeed = $"Level {cfg.LightingSpeedLevel}";
        FireKeys = cfg.FireKeys.Select(k => new FireKeyItem
        {
            Name = $"Rapid-fire {k.Index}",
            Detail = $"{k.BurstCount} shot{(k.BurstCount == 1 ? "" : "s")} · {k.DelayMs} ms"
        }).ToList();
        MacrosText = cfg.MacroTablePresent ? "Saved macro data is present" : "No macros stored";
        PatchText = cfg.PatchCodePresent ? "Firmware patch code is present" : "No patch code";
        PaletteColors = cfg.UserColors.Select(c => new ColorSwatchItem
        {
            Name = $"Color {c.Index}",
            Hex = c.Hex,
            Swatch = Palette.FromRgb(c.R, c.G, c.B),
            Ring = Palette.Line
        }).ToList();
        PaletteCaption = $"{cfg.UserColors.Count} saved colors";

        bool checksOk = cfg.Checksums.AllOk;
        ShowSettingsIssueNote = !checksOk || cfg.ProductStringLooksCorrupt;
        SettingsIssueNote = !checksOk
            ? "Some of these values came from settings that failed the integrity check. Treat them as unreliable until you restore."
            : cfg.ProductStringLooksCorrupt
                ? "Most settings look valid, but the saved device name contains damaged bytes."
                : "";
    }

    private void RebuildRestoreUi()
    {
        FactoryTemplateInfo? tpl = _template;
        ParsedConfig? current = _report?.Config;
        ParsedConfig? factory = tpl?.Config;

        if (tpl is not null)
        {
            TemplateStatusText = "Ready";
            TemplateStatusBackground = Palette.SuccessBg;
            TemplateStatusForeground = Palette.SuccessInk;
            TemplatePathDisplay = tpl.Path;
            TemplateFingerprintDisplay = $"Fingerprint  {ShortSha(tpl.Sha256)}";
        }
        else
        {
            TemplateStatusText = "Not found";
            TemplateStatusBackground = Palette.WarningBg;
            TemplateStatusForeground = Palette.WarningInk;
            TemplatePathDisplay = "No factory template found yet. Locate SPCP665x005AData_Cfg1.bin from the official MS967 installation.";
            TemplateFingerprintDisplay = "Fingerprint  —";
        }

        var rows = new List<CompareRowItem>();
        AddCompare(rows, "Polling rate",
            current is null ? "—" : ShortRate(current.ReportRateIndex),
            factory is null ? "—" : ShortRate(factory.ReportRateIndex));
        AddCompare(rows, "Active DPI",
            current is null ? "—" : $"{current.ActiveDpi?.Dpi ?? 0:N0} DPI",
            factory is null ? "—" : $"{factory.ActiveDpi?.Dpi ?? 0:N0} DPI");
        AddCompare(rows, "DPI stages",
            current is null ? "—" : FormatDpiList(current),
            factory is null ? "—" : FormatDpiList(factory));
        AddCompare(rows, "Lighting",
            current is null ? "—" : current.LedModeName,
            factory is null ? "—" : factory.LedModeName);
        AddCompare(rows, "Device name",
            current is null ? "—" : current.ProductStringLooksCorrupt ? "(damaged)" : $"\"{current.ProductString}\"",
            factory is null ? "—" : $"\"{factory.ProductString}\"");
        CompareRows = rows;

        _canReadConfig = _report?.SelectedInterface is not null &&
                         _report.ConfigRead is { Succeeded: true } read &&
                         _report.Config is not null &&
                         read.Data.Length == ProtocolConstants.ConfigLength;

        UpdateRestoreReadinessFields();
    }

    private static void AddCompare(List<CompareRowItem> rows, string label, string before, string after)
    {
        bool changes = !string.Equals(before, after, StringComparison.Ordinal);
        rows.Add(new CompareRowItem
        {
            Label = label,
            Before = before,
            After = after,
            Changes = changes,
            AfterForeground = changes ? Palette.Primary : Palette.InkSoft
        });
    }

    private void UpdateRestoreReadinessFields()
    {
        _canRestoreNow = !IsBusy && !_restoreSucceeded && !_restoreFailed && _canReadConfig && _template is not null && _isRestoreConfirmed;
        if (_restoreSucceeded)
        {
            _restoreHelperText = "";
            _restoreHelperBrush = Palette.InkSoft;
        }
        else if (_isRestoring)
        {
            _restoreHelperText = "Restore in progress — keep the mouse connected.";
            _restoreHelperBrush = Palette.InkSoft;
        }
        else if (_isScanning)
        {
            _restoreHelperText = "Checking your mouse…";
            _restoreHelperBrush = Palette.InkSoft;
        }
        else if (!_canReadConfig)
        {
            _restoreHelperText = _report is null
                ? "Scan your mouse first. A complete read is needed before restoring."
                : "Scan your mouse first. A complete read is needed before restoring.";
            _restoreHelperBrush = Palette.WarningInk;
        }
        else if (_template is null)
        {
            _restoreHelperText = "Locate the official factory template to continue.";
            _restoreHelperBrush = Palette.WarningInk;
        }
        else if (_restoreFailed)
        {
            _restoreHelperText = "Scan again before retrying.";
            _restoreHelperBrush = Palette.WarningInk;
        }
        else if (!_isRestoreConfirmed)
        {
            _restoreHelperText = "Tick the confirmation box to enable the restore button.";
            _restoreHelperBrush = Palette.InkSoft;
        }
        else
        {
            _restoreHelperText = "Ready. Havit Open will back up your current settings first.";
            _restoreHelperBrush = Palette.SuccessInk;
        }

        OnPropertyChanged(nameof(CanRestoreNow));
        OnPropertyChanged(nameof(RestoreHelperText));
        OnPropertyChanged(nameof(RestoreHelperBrush));
    }

    private void ResetRestoreTransient()
    {
        _restoreSucceeded = false;
        _restoreFailed = false;
        _isRestoreConfirmed = false;
        RestoreErrorTitle = "";
        RestoreErrorDetail = "";
        RestoreErrorBackupPath = "";
        RestoreSuccessBackupPath = "";
        RestoreSuccessFingerprint = "";
        RestorePercent = 0;
        RestoreProgressTitle = "";
        RestoreProgressDetail = "";
        RestoreSteps = Array.Empty<RestoreStepItem>();
        OnPropertyChanged(nameof(IsRestoreConfirmed));
    }

    // ---------------------------------------------------------------- template selection
    public bool SelectTemplate(string path, out string error)
    {
        if (IsBusy)
        {
            error = "Wait for the current operation to finish.";
            return false;
        }

        if (!FactoryTemplateValidator.TryLoad(path, out FactoryTemplateInfo? info, out error) || info is null)
        {
            return false;
        }

        _template = info;
        RebuildRestoreUi();
        BuildHelpUi();
        UpdateRestoreReadinessFields();
        RefreshAll();
        ShowToast("Factory template loaded.");
        return true;
    }

    // ---------------------------------------------------------------- restore flow
    public async Task RestoreFactoryAsync()
    {
        if (!CanRestoreNow || _template is null || _report is null || IsBusy)
        {
            return;
        }

        FactoryTemplateInfo template = _template;
        InspectionReport current = _report;

        _isRestoring = true;
        _restoreFailed = false;
        _restoreSucceeded = false;
        RestoreErrorTitle = "";
        RestoreErrorDetail = "";
        RestoreErrorBackupPath = "";
        RestoreSuccessBackupPath = "";
        RestorePercent = 0;
        RestoreProgressTitle = "Checking everything first";
        RestoreProgressDetail = "This only takes a few seconds. Keep the mouse connected.";
        UpdateRestoreSteps(RestoreStage.Validating);
        UpdateStateDependentUi();
        UpdateRestoreReadinessFields();
        RefreshAll();

        RestoreResult result;
#if DEBUG
        if (_devPreviewMode)
        {
            result = await SimulatePreviewRestoreAsync(template);
        }
        else
#endif
        {
            var progress = new Progress<RestoreProgress>(OnRestoreProgress);
            try
            {
                result = await Task.Run(() => _restoreService.Restore(template, current, _backupDirectory, progress));
            }
            catch (Exception ex)
            {
                result = new RestoreResult
                {
                    Success = false,
                    FinalStage = RestoreStage.Failed,
                    Message = "Something unexpected interrupted the restore.",
                    Detail = ex.Message,
                    TemplatePath = template.Path,
                    TemplateSha256 = template.Sha256,
                    ChunksTotal = 293
                };
            }
        }

        if (result.Success && result.VerificationReport is not null)
        {
            _report = result.VerificationReport;
            _state = ComputeState(result.VerificationReport);
            _isRestoreConfirmed = false;
            RestoreSuccessBackupPath = result.BackupPath;
            RestoreSuccessFingerprint = ShortSha(template.Sha256);
            _restoreSucceeded = true;
            _restoreFailed = false;
            _isRestoring = false;
            RestorePercent = 100;
            UpdateRestoreSteps(RestoreStage.Completed);
            RebuildAllReportUi();
            UpdateStateDependentUi();
            UpdateRestoreReadinessFields();
            OnPropertyChanged(nameof(IsRestoreConfirmed));
            RefreshAll();
            ShowToast("Factory settings restored and verified.");
        }
        else
        {
            _restoreFailed = true;
            _restoreSucceeded = false;
            _isRestoring = false;
            RestoreErrorTitle = result.Message;
            RestoreErrorDetail = result.Detail ?? "";
            RestoreErrorBackupPath = result.BackupPath;
            RestorePercent = 0;
            RebuildRestoreUi();
            UpdateStateDependentUi();
            UpdateRestoreReadinessFields();
            RefreshAll();
            ShowToast(result.Message, isError: true);
        }
    }

#if DEBUG
    /// <summary>Debug-only animation of the restore flow; never touches hardware.</summary>
    private async Task<RestoreResult> SimulatePreviewRestoreAsync(FactoryTemplateInfo template)
    {
        void Step(RestoreStage stage, string message, int chunk = 0) =>
            OnRestoreProgress(new RestoreProgress { Stage = stage, Message = message, ChunkIndex = chunk, ChunkTotal = 293 });

        Step(RestoreStage.Validating, "Checking everything first");
        await Task.Delay(300);
        Step(RestoreStage.BackingUp, "Saving a backup of the current settings");
        await Task.Delay(450);
        Step(RestoreStage.Connecting, "Connecting to the mouse for the restore");
        await Task.Delay(350);
        for (int i = 0; i <= 293; i++)
        {
            Step(RestoreStage.Writing, "Writing factory settings", i);
            await Task.Delay(6);
        }
        Step(RestoreStage.Committing, "Saving and reloading the configuration", 293);
        await Task.Delay(900);
        Step(RestoreStage.Verifying, "Reading the mouse again to verify the factory settings", 293);
        await Task.Delay(900);
        Step(RestoreStage.Completed, "Factory settings restored and verified", 293);

        return new RestoreResult
        {
            Success = true,
            FinalStage = RestoreStage.Completed,
            Message = "Factory settings restored and verified (preview)",
            BackupPath = Path.Combine(_backupDirectory, "preview-backup.bin"),
            TemplatePath = template.Path,
            TemplateSha256 = template.Sha256,
            ChunksWritten = 293,
            ChunksTotal = 293,
            VerificationReport = DevPreview.Build(template.Path)
        };
    }
#endif

    private void OnRestoreProgress(RestoreProgress p)
    {
        if (p.Stage == RestoreStage.Failed)
        {
            return;
        }

        DateTime now = DateTime.UtcNow;
        bool important = p.Stage != RestoreStage.Writing ||
                         p.ChunkIndex <= 1 ||
                         p.ChunkIndex >= p.ChunkTotal ||
                         (now - _lastRestoreUiUpdate).TotalMilliseconds >= 30;
        if (!important)
        {
            return;
        }
        _lastRestoreUiUpdate = now;

        RestorePercent = p.Stage switch
        {
            RestoreStage.Validating => 3,
            RestoreStage.BackingUp => 8,
            RestoreStage.Connecting => 14,
            RestoreStage.Writing => 14 + (int)Math.Round(60.0 * p.ChunkIndex / Math.Max(1, p.ChunkTotal)),
            RestoreStage.Committing => 84,
            RestoreStage.Verifying => 90,
            RestoreStage.Completed => 100,
            _ => RestorePercent
        };

        RestoreProgressTitle = p.Stage switch
        {
            RestoreStage.Validating => "Checking everything first",
            RestoreStage.BackingUp => "Backing up your current settings",
            RestoreStage.Connecting => "Connecting to your mouse",
            RestoreStage.Writing => p.ChunkIndex == 0 ? "Starting the factory settings write" : "Writing factory settings",
            RestoreStage.Committing => "Saving and reloading",
            RestoreStage.Verifying => "Verifying the read-back",
            RestoreStage.Completed => "Restore complete",
            _ => RestoreProgressTitle
        };

        RestoreProgressDetail = p.Stage switch
        {
            RestoreStage.Validating => "Confirming the template and the current read.",
            RestoreStage.BackingUp => "Saving a copy of your current settings that you can keep.",
            RestoreStage.Connecting => "Opening a fresh connection for the restore.",
            RestoreStage.Writing => p.ChunkIndex == 0
                ? "Preparing the 293 data chunks."
                : $"{p.ChunkIndex} of {p.ChunkTotal} chunks written",
            RestoreStage.Committing => "Keep the mouse connected — this takes about two seconds.",
            RestoreStage.Verifying => "Reading the mouse again to confirm a byte-for-byte match.",
            RestoreStage.Completed => "Factory settings restored and verified.",
            _ => RestoreProgressDetail
        };

        UpdateRestoreSteps(p.Stage);
        RefreshAll();
    }

    private void UpdateRestoreSteps(RestoreStage stage)
    {
        int active = stage switch
        {
            RestoreStage.Validating => 0,
            RestoreStage.BackingUp => 0,
            RestoreStage.Connecting => 1,
            RestoreStage.Writing => 1,
            RestoreStage.Committing => 2,
            RestoreStage.Verifying => 3,
            RestoreStage.Completed => 4,
            _ => 0
        };

        string[] labels = { "Back up", "Write", "Save & reload", "Verify" };
        var steps = new List<RestoreStepItem>(4);
        for (int i = 0; i < labels.Length; i++)
        {
            bool done = active == 4 || i < active;
            bool isActive = active < 4 && i == active;
            steps.Add(new RestoreStepItem
            {
                Label = labels[i],
                Glyph = done ? "✓" : (i + 1).ToString(),
                CircleBackground = done ? Palette.Success : isActive ? Palette.Primary : Palette.Brush("#EDF1F6"),
                CircleForeground = done || isActive ? Palette.White : Palette.InkFaint,
                LabelForeground = done || isActive ? Palette.Ink : Palette.InkFaint,
                LineBrush = done ? Palette.Success : Palette.Line,
                ShowLine = i < labels.Length - 1
            });
        }
        RestoreSteps = steps;
    }

    // ---------------------------------------------------------------- help page
    private void BuildHelpUi()
    {
        InspectionReport? report = _report;
        ParsedConfig? cfg = report?.Config;
        FactoryTemplateInfo? tpl = _template;

        var details = new List<DetailRowItem>();
        if (report is not null)
        {
            string deviceText = report.SelectedInterface is { } iface
                ? $"{iface.VendorId:X4}:{iface.ProductId:X4} · {iface.Product ?? "HID device"}"
                : $"{report.Target.VendorIdHex}:{report.Target.ProductIdHex} · not connected";

            string connectionText;
            if (report.Handshake is { Acknowledged: true } hs)
            {
                string transport = hs.Mode switch
                {
                    TransportMode.I2C => "I2C",
                    TransportMode.Flash => "Flash",
                    _ => $"mode 0x{hs.ModeByte:X2}"
                };
                connectionText = hs.ReplyFormat == HandshakeReplyFormat.Framed
                    ? $"{transport} · newer framed reply"
                    : $"{transport} · legacy reply";
            }
            else
            {
                connectionText = "Not established";
            }

            string handshakeHex = report.Handshake is { GetFeatureOk: true } hs2
                ? Convert.ToHexString(hs2.Response)
                : "—";

            string readText = report.ConfigRead is { } read
                ? read.Succeeded
                    ? $"{read.BytesRead:N0} of {read.RequestedLength:N0} bytes · {read.ChunksCompleted} of {read.ChunksRequested} chunks"
                    : $"{read.BytesRead:N0} of {read.RequestedLength:N0} bytes read before stopping"
                : "Not read";

            string checksText = report.Checksums is { Blocks.Count: > 0 } chk
                ? $"{chk.Blocks.Count - chk.FailedCount} of {chk.Blocks.Count} passed"
                : "Not checked";

            string nameText = cfg is null
                ? "—"
                : cfg.ProductStringLooksCorrupt
                    ? $"Damaged bytes ({cfg.ProductStringRawHex})"
                    : $"\"{cfg.ProductString}\"";

            string hashText = cfg?.RawConfigSha256 ?? "—";
            string templateText = tpl is null
                ? "Not found"
                : $"{tpl.FileName} · SHA-256 {tpl.Sha256}";

            details.Add(new DetailRowItem { Label = "Device", Value = deviceText });
            details.Add(new DetailRowItem { Label = "Connection", Value = connectionText });
            details.Add(new DetailRowItem { Label = "Handshake reply", Value = handshakeHex, IsMono = true });
            details.Add(new DetailRowItem { Label = "Settings read", Value = readText });
            details.Add(new DetailRowItem { Label = "Integrity checks", Value = checksText });
            details.Add(new DetailRowItem { Label = "Saved name", Value = nameText, IsMono = cfg?.ProductStringLooksCorrupt == true });
            details.Add(new DetailRowItem { Label = "Fingerprint", Value = hashText, IsMono = true });
            details.Add(new DetailRowItem { Label = "Factory template", Value = templateText, IsMono = true });
        }
        DetailRows = details;

        Insights = report is null ? Array.Empty<InsightItem>() : BuildInsights(report);
        Findings = report is null
            ? Array.Empty<FindingItem>()
            : report.Findings.Select(ToFindingItem).ToList();
    }

    private static IReadOnlyList<InsightItem> BuildInsights(InspectionReport report)
    {
        var items = new List<InsightItem>();
        ParsedConfig? cfg = report.Config;
        bool framed = report.Handshake?.ReplyFormat == HandshakeReplyFormat.Framed;

        if (cfg is not null)
        {
            bool checksOk = report.Checksums?.AllOk == true;
            int bad = report.Checksums?.FailedCount ?? 0;
            int total = report.Checksums?.Blocks.Count ?? 4;
            bool nameBad = cfg.ProductStringLooksCorrupt;

            if (!checksOk)
            {
                items.Add(new InsightItem
                {
                    Title = $"{bad} of {total} saved-setting checks failed",
                    Body = "The mouse's saved settings are damaged. This can make the buttons stop responding while the sensor, wheel and lights keep working. Factory restore writes a clean copy back.",
                    BadgeText = "Needs restore",
                    Glyph = "!",
                    GlyphBrush = Palette.Warning,
                    BadgeBackground = Palette.WarningBg,
                    BadgeForeground = Palette.WarningInk,
                    Background = Palette.Brush("#FFFBF4"),
                    BorderBrush = Palette.Brush("#F5DFC0")
                });
            }

            if (nameBad)
            {
                items.Add(new InsightItem
                {
                    Title = "The saved device name contains damaged bytes",
                    Body = "Part of the saved name was overwritten with unexpected characters. That points to a corrupted configuration rather than a hardware fault, and a factory restore replaces it with the original name.",
                    BadgeText = "Damaged name",
                    Glyph = "!",
                    GlyphBrush = Palette.Warning,
                    BadgeBackground = Palette.WarningBg,
                    BadgeForeground = Palette.WarningInk,
                    Background = Palette.Brush("#FFFBF4"),
                    BorderBrush = Palette.Brush("#F5DFC0")
                });
            }

            if (checksOk && !nameBad)
            {
                items.Add(new InsightItem
                {
                    Title = "Your mouse is responding normally",
                    Body = "It connected, completed the handshake, and all four saved-setting checks passed. Nothing needs to be repaired.",
                    BadgeText = "Healthy",
                    Glyph = "✓",
                    GlyphBrush = Palette.Success,
                    BadgeBackground = Palette.SuccessBg,
                    BadgeForeground = Palette.SuccessInk,
                    Background = Palette.Brush("#F6FBF9"),
                    BorderBrush = Palette.Brush("#D5EDE3")
                });
            }
        }
        else if (report.ExitCode is 2 or 3)
        {
            items.Add(new InsightItem
            {
                Title = "We couldn't find the Havit MS967",
                Body = "Windows didn't report a matching USB device (1BCF:08B8). Connect it directly with a USB cable, avoid unpowered hubs, and close the official MS967 app before scanning again.",
                BadgeText = "Not found",
                Glyph = "?",
                GlyphBrush = Palette.InkSoft,
                BadgeBackground = Palette.Brush("#EDF1F6"),
                BadgeForeground = Palette.Brush("#536175"),
                Background = Palette.SurfaceMuted,
                BorderBrush = Palette.Line
            });
        }
        else
        {
            items.Add(new InsightItem
            {
                Title = "The check stopped before it could finish",
                Body = ErrorBodyFor(report),
                BadgeText = "Interrupted",
                Glyph = "!",
                GlyphBrush = Palette.InkSoft,
                BadgeBackground = Palette.Brush("#EDF1F6"),
                BadgeForeground = Palette.Brush("#536175"),
                Background = Palette.SurfaceMuted,
                BorderBrush = Palette.Line
            });
        }

        if (framed)
        {
            items.Add(new InsightItem
            {
                Title = "The official MS967 app may show Connect Error",
                Body = "Your mouse uses a newer reply format. The installed Havit app only knows the older format, so it can fail to connect even when the mouse is fine. Havit Open understands both formats.",
                BadgeText = "Good to know",
                Glyph = "i",
                GlyphBrush = Palette.Primary,
                BadgeBackground = Palette.PrimarySoft,
                BadgeForeground = Palette.Primary,
                Background = Palette.Brush("#F7F9FF"),
                BorderBrush = Palette.Brush("#DCE5FB")
            });
        }

        return items;
    }

    private static FindingItem ToFindingItem(DiagnosticFinding finding)
    {
        string severity = finding.Severity.ToLowerInvariant();
        Brush bg = severity switch
        {
            "error" => Palette.DangerBg,
            "warning" => Palette.WarningBg,
            _ => Palette.PrimarySoft
        };
        Brush fg = severity switch
        {
            "error" => Palette.DangerInk,
            "warning" => Palette.WarningInk,
            _ => Palette.Primary
        };
        string label = severity switch
        {
            "error" => "Problem",
            "warning" => "Notice",
            _ => "Details"
        };
        string next = finding.NextSteps.Count > 0
            ? "• " + string.Join("\n• ", finding.NextSteps)
            : "";
        return new FindingItem
        {
            Title = finding.Title,
            Explanation = finding.Explanation,
            NextStepsText = next,
            HasNextSteps = next.Length > 0,
            Technical = finding.Technical ?? "",
            HasTechnical = !string.IsNullOrWhiteSpace(finding.Technical),
            SeverityLabel = label,
            BadgeBackground = bg,
            BadgeForeground = fg
        };
    }

    // ---------------------------------------------------------------- exports / summary
    public bool SaveBackupTo(string path, out string error)
    {
        byte[]? data = _report?.ConfigRead is { Succeeded: true } read ? read.Data : null;
        if (data is null || data.Length != ProtocolConstants.ConfigLength)
        {
            error = "There is no complete settings read to save yet. Scan your mouse first.";
            return false;
        }

        try
        {
            string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllBytes(path, data);
            error = "";
            ShowToast("Settings backup saved.");
            return true;
        }
        catch (Exception ex)
        {
            error = "The backup could not be saved: " + ex.Message;
            return false;
        }
    }

    public bool SaveReportTo(string path, out string error)
    {
        if (_report is null)
        {
            error = "Scan your mouse first so there is a report to save.";
            return false;
        }

        try
        {
            var payload = new
            {
                tool = $"{AppName} {AppVersion}",
                exportedAt = DateTimeOffset.Now,
                factoryTemplate = _template is null
                    ? null
                    : new { path = _template.Path, sha256 = _template.Sha256 },
                report = _report
            };
            string json = JsonSerializer.Serialize(payload, JsonOptions);
            string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(path, json, new UTF8Encoding(false));
            error = "";
            ShowToast("Scan report saved.");
            return true;
        }
        catch (Exception ex)
        {
            error = "The report could not be saved: " + ex.Message;
            return false;
        }
    }

    public string BuildCopySummary()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{AppName} {AppVersion} — scan summary");
        if (_report is not null)
        {
            sb.AppendLine($"Scanned: {_report.Timestamp:yyyy-MM-dd HH:mm:ss zzz}");
        }
        sb.AppendLine("Mouse: Havit MS967 Gaming Mouse (USB 1BCF:08B8)");
        sb.AppendLine($"Status: {HeroTitle}");
        sb.AppendLine();
        foreach (DetailRowItem row in DetailRows)
        {
            sb.AppendLine($"{row.Label}: {row.Value}");
        }
        if (Insights.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("What we found:");
            foreach (InsightItem item in Insights)
            {
                sb.AppendLine($"- {item.Title}: {item.Body}");
            }
        }
        return sb.ToString().TrimEnd();
    }

    public void NotifyError(string message) => ShowToast(message, isError: true);
    public void Notify(string message) => ShowToast(message);

    public void ShowToast(string message, bool isError = false)
    {
        ToastMessage = message;
        ToastBackground = isError ? Palette.DangerInk : Palette.Ink;
        ToastForeground = Palette.White;
        ToastGlyph = isError ? "!" : "✓";
        HasToast = true;
        OnPropertyChanged(nameof(HasToast));
        OnPropertyChanged(nameof(ToastMessage));
        OnPropertyChanged(nameof(ToastBackground));
        OnPropertyChanged(nameof(ToastForeground));
        OnPropertyChanged(nameof(ToastGlyph));

        int version = ++_toastVersion;
        _ = HideToastLaterAsync(version);
    }

    private async Task HideToastLaterAsync(int version)
    {
        await Task.Delay(3800);
        if (version == _toastVersion)
        {
            HasToast = false;
            OnPropertyChanged(nameof(HasToast));
        }
    }

    // ---------------------------------------------------------------- helpers / formatting
    private void RefreshAll() => OnPropertyChanged(string.Empty);

    private static string ShortRate(int index) => index switch
    {
        0 => "125 Hz",
        1 => "250 Hz",
        2 => "500 Hz",
        3 => "1,000 Hz",
        _ => $"Rate {index}"
    };

    private static string FormatDpiList(ParsedConfig cfg)
    {
        int count = Math.Clamp(cfg.DpiStageCountRaw, 1, 8);
        return string.Join(" / ", cfg.DpiStages.Take(count).Select(s => $"{s.Dpi:N0}"));
    }

    private static string ShortSha(string sha) => sha.Length <= 16 ? sha : $"{sha[..16]}…{sha[^8..]}";

    private static string EscapeVisible(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            sb.Append(c < 0x20 || c == 0x7F ? ' ' : c);
        }
        return sb.ToString();
    }
}
