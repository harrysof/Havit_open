using System.Runtime.InteropServices;
using HavitMs967.Protocol;
using Microsoft.Win32.SafeHandles;

namespace HavitMs967.Hid;

/// <summary>
/// An open HID control handle. Implements the two feature-report operations the
/// SunplusIT 6662 protocol uses.
/// </summary>
public sealed class HidDevice : IFeatureTransport, IDisposable
{
    private readonly SafeFileHandle _handle;
    private bool _disposed;

    private HidDevice(SafeFileHandle handle)
    {
        _handle = handle;
    }

    public static bool TryOpen(string devicePath, out HidDevice? device, out int win32Error)
    {
        SafeFileHandle handle = NativeHid.CreateFileW(
            devicePath,
            NativeHid.GenericReadWrite,
            NativeHid.FileShareReadWrite,
            IntPtr.Zero,
            NativeHid.OpenExisting,
            0,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            win32Error = Marshal.GetLastWin32Error();
            handle.Dispose();
            device = null;
            return false;
        }

        win32Error = 0;
        device = new HidDevice(handle);
        return true;
    }

    public bool SetFeature(byte[] report, out int win32Error)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        bool ok = NativeHid.HidD_SetFeature(_handle.DangerousGetHandle(), report, (uint)report.Length);
        win32Error = ok ? 0 : Marshal.GetLastWin32Error();
        return ok;
    }

    public bool GetFeature(byte[] report, out int win32Error)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        bool ok = NativeHid.HidD_GetFeature(_handle.DangerousGetHandle(), report, (uint)report.Length);
        win32Error = ok ? 0 : Marshal.GetLastWin32Error();
        return ok;
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _handle.Dispose();
        }
    }
}
