using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.Win32.SafeHandles;

namespace HavitMs967.Hid;

/// <summary>
/// One present HID interface (one HID collection) discovered through SetupAPI.
/// </summary>
public sealed class HidInterfaceInfo
{
    public int Index { get; set; }
    public string DevicePath { get; set; } = "";
    public ushort VendorId { get; set; }
    public ushort ProductId { get; set; }
    public ushort VersionNumber { get; set; }
    public ushort UsagePage { get; set; }
    public ushort Usage { get; set; }
    public ushort InputReportByteLength { get; set; }
    public ushort OutputReportByteLength { get; set; }
    public ushort FeatureReportByteLength { get; set; }
    public string? Manufacturer { get; set; }
    public string? Product { get; set; }
    public string? SerialNumber { get; set; }

    /// <summary>Error from opening the interface with GENERIC_READ|GENERIC_WRITE, if that failed.</summary>
    public int? ReadWriteOpenError { get; set; }
    public string? ReadWriteOpenErrorName { get; set; }

    /// <summary>True when metadata could only be read through a zero-access handle.</summary>
    public bool MetadataOnlyZeroAccess { get; set; }

    public bool IsVendorDefined => UsagePage >= 0xFF00;

    public bool HasMs967ControlShape(ushort vid, ushort pid) =>
        VendorId == vid && ProductId == pid && FeatureReportByteLength == 8;

    [JsonIgnore]
    public string Id => $"{VendorId:X4}:{ProductId:X4}";

    public string DescribeShort()
    {
        var name = string.IsNullOrWhiteSpace(Product) ? "(no product string)" : Product;
        return $"VID_{VendorId:X4}&PID_{ProductId:X4}  usage {UsagePage:X4}:{Usage:X4}  feature {FeatureReportByteLength}  {name}";
    }
}

public static class HidEnumerator
{
    private const int MaxInterfaces = 256;
    private const int StringBufferChars = 256;

    /// <summary>
    /// Enumerates all present HID interfaces. Mirrors the vendor DLL's enumeration
    /// (HidD_GetHidGuid + SetupDiGetClassDevsW + SetupDiEnumDeviceInterfaces).
    /// </summary>
    public static List<HidInterfaceInfo> EnumeratePresent()
    {
        var result = new List<HidInterfaceInfo>();
        NativeHid.HidD_GetHidGuid(out var hidGuid);

        IntPtr set = NativeHid.SetupDiGetClassDevsW(
            ref hidGuid, IntPtr.Zero, IntPtr.Zero,
            NativeHid.DigcfPresent | NativeHid.DigcfDeviceInterface);
        if (set == IntPtr.Zero || set == new IntPtr(-1))
        {
            return result;
        }

        try
        {
            for (uint index = 0; index < MaxInterfaces; index++)
            {
                var iface = new NativeHid.SpDeviceInterfaceData
                {
                    Size = (uint)Marshal.SizeOf<NativeHid.SpDeviceInterfaceData>()
                };

                if (!NativeHid.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, index, ref iface))
                {
                    break;
                }

                string? path = GetInterfacePath(set, ref iface);
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }

                var info = InspectInterface((int)index, path);
                result.Add(info);
            }
        }
        finally
        {
            NativeHid.SetupDiDestroyDeviceInfoList(set);
        }

        return result;
    }

    private static string? GetInterfacePath(IntPtr set, ref NativeHid.SpDeviceInterfaceData iface)
    {
        NativeHid.SetupDiGetDeviceInterfaceDetailW(
            set, ref iface, IntPtr.Zero, 0, out uint requiredSize, IntPtr.Zero);

        if (requiredSize == 0)
        {
            return null;
        }

        IntPtr detail = Marshal.AllocHGlobal((int)requiredSize);
        try
        {
            // SP_DEVICE_INTERFACE_DETAIL_DATA_W.cbSize is 8 on x64 and 6 on x86.
            Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
            if (!NativeHid.SetupDiGetDeviceInterfaceDetailW(
                    set, ref iface, detail, requiredSize, out _, IntPtr.Zero))
            {
                return null;
            }

            return Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
        }
        finally
        {
            Marshal.FreeHGlobal(detail);
        }
    }

    private static HidInterfaceInfo InspectInterface(int index, string path)
    {
        var info = new HidInterfaceInfo { Index = index, DevicePath = path };

        // First attempt the same access mode the vendor DLL uses.
        SafeFileHandle handle = NativeHid.CreateFileW(
            path, NativeHid.GenericReadWrite, NativeHid.FileShareReadWrite,
            IntPtr.Zero, NativeHid.OpenExisting, 0, IntPtr.Zero);

        int rwError = 0;
        if (handle.IsInvalid)
        {
            rwError = Marshal.GetLastWin32Error();
            info.ReadWriteOpenError = rwError;
            handle.Dispose();

            // A zero-access open still lets us read descriptors and strings.
            handle = NativeHid.CreateFileW(
                path, 0, NativeHid.FileShareReadWrite,
                IntPtr.Zero, NativeHid.OpenExisting, 0, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int zeroError = Marshal.GetLastWin32Error();
                info.ReadWriteOpenError ??= zeroError;
                handle.Dispose();
                info.ReadWriteOpenErrorName = NativeWin32.GetName(info.ReadWriteOpenError.Value);
                return info;
            }

            info.MetadataOnlyZeroAccess = true;
        }

        try
        {
            ReadMetadata(handle, info);
        }
        catch
        {
            // Metadata is best-effort; the interface still appears in the inventory.
        }
        finally
        {
            handle.Dispose();
        }

        info.ReadWriteOpenErrorName = info.ReadWriteOpenError is int e ? NativeWin32.GetName(e) : null;
        return info;
    }

    private static void ReadMetadata(SafeFileHandle handle, HidInterfaceInfo info)
    {
        IntPtr h = handle.DangerousGetHandle();

        var attrs = new NativeHid.HiddAttributes { Size = (uint)Marshal.SizeOf<NativeHid.HiddAttributes>() };
        if (NativeHid.HidD_GetAttributes(h, out attrs))
        {
            info.VendorId = attrs.VendorID;
            info.ProductId = attrs.ProductID;
            info.VersionNumber = attrs.VersionNumber;
        }

        if (NativeHid.HidD_GetPreparsedData(h, out IntPtr preparsed) && preparsed != IntPtr.Zero)
        {
            try
            {
                if ((NativeHid.HidP_GetCaps(preparsed, out var caps) & unchecked((int)0xFFFF0000)) == NativeHid.HidpStatusSuccess)
                {
                    info.UsagePage = caps.UsagePage;
                    info.Usage = caps.Usage;
                    info.InputReportByteLength = caps.InputReportByteLength;
                    info.OutputReportByteLength = caps.OutputReportByteLength;
                    info.FeatureReportByteLength = caps.FeatureReportByteLength;
                }
            }
            finally
            {
                NativeHid.HidD_FreePreparsedData(preparsed);
            }
        }

        info.Manufacturer = ReadHidString(NativeHid.HidD_GetManufacturerString, h);
        info.Product = ReadHidString(NativeHid.HidD_GetProductString, h);
        info.SerialNumber = ReadHidString(NativeHid.HidD_GetSerialNumberString, h);
    }

    private delegate bool HidStringReader(IntPtr handle, byte[] buffer, uint bufferLength);

    private static string? ReadHidString(HidStringReader reader, IntPtr handle)
    {
        var buffer = new byte[StringBufferChars * 2];
        if (!reader(handle, buffer, (uint)buffer.Length))
        {
            return null;
        }

        string value = Encoding.Unicode.GetString(buffer);
        int nul = value.IndexOf('\0');
        if (nul >= 0)
        {
            value = value[..nul];
        }

        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}

/// <summary>
/// Minimal Win32 error lookup so the output remains useful even with a trimmed runtime.
/// </summary>
public static class NativeWin32
{
    public static string GetName(int error) => error switch
    {
        0 => "ERROR_SUCCESS",
        1 => "ERROR_INVALID_FUNCTION",
        2 => "ERROR_FILE_NOT_FOUND",
        3 => "ERROR_PATH_NOT_FOUND",
        5 => "ERROR_ACCESS_DENIED",
        6 => "ERROR_INVALID_HANDLE",
        13 => "ERROR_INVALID_DATA",
        18 => "ERROR_NO_MORE_FILES",
        21 => "ERROR_NOT_READY",
        23 => "ERROR_CRC",
        31 => "ERROR_GEN_FAILURE",
        32 => "ERROR_SHARING_VIOLATION",
        50 => "ERROR_NOT_SUPPORTED",
        57 => "ERROR_DEVICE_REMOVED",
        87 => "ERROR_INVALID_PARAMETER",
        1167 => "ERROR_DEVICE_NOT_CONNECTED",
        1168 => "ERROR_NOT_FOUND",
        121 => "ERROR_SEM_TIMEOUT",
        122 => "ERROR_INSUFFICIENT_BUFFER",
        123 => "ERROR_INVALID_NAME",
        _ => $"Win32 error {error}"
    };
}
