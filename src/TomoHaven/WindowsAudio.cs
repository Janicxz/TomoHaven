using System;
using System.Runtime.InteropServices;

namespace TomoHaven;

internal sealed record AudioEndpoint(string Id, string Name, bool? Muted);
internal sealed record AudioReading(AudioEndpoint? Microphone, AudioEndpoint? Output);

internal static class WindowsAudio
{
    private static readonly Guid EnumeratorClass = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    internal static AudioReading Read()
    {
        IDeviceEnumerator? enumerator = null;
        try
        {
            enumerator = Open();
            return new(ReadEndpoint(enumerator, 1, capture: true), ReadEndpoint(enumerator, 0, capture: false));
        }
        catch (Exception ex) when (Unavailable(ex)) { return new(null, null); }
        finally { Release(enumerator); }
    }

    internal static bool SetMute(string expectedId, bool expectedMute)
    {
        IDeviceEnumerator? enumerator = null;
        IDevice? device = null;
        IEndpointVolume? volume = null;
        try
        {
            enumerator = Open();
            if (enumerator.GetDefaultAudioEndpoint(1, 0, out device) < 0 ||
                device.GetId(out string id) < 0 || !id.Equals(expectedId, StringComparison.Ordinal)) return false;
            volume = GetVolume(device);
            if (volume is null || volume.GetMute(out int before) < 0 || (before != 0) != expectedMute) return false;
            return volume.SetMute(expectedMute ? 0 : 1, IntPtr.Zero) >= 0 &&
                volume.GetMute(out int after) >= 0 && (after != 0) != expectedMute;
        }
        catch (Exception ex) when (Unavailable(ex)) { return false; }
        finally { Release(volume); Release(device); Release(enumerator); }
    }

    private static IDeviceEnumerator Open() =>
        (IDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(EnumeratorClass, throwOnError: true)!)!;

    private static AudioEndpoint? ReadEndpoint(IDeviceEnumerator enumerator, int flow, bool capture)
    {
        IDevice? device = null;
        IEndpointVolume? volume = null;
        try
        {
            // Console role matches the default device shown by Windows Sound for ordinary desktop apps.
            if (enumerator.GetDefaultAudioEndpoint(flow, 0, out device) < 0 || device.GetId(out string id) < 0 ||
                string.IsNullOrEmpty(id)) return null;
            var description = DeviceName(device) ?? (capture ? "Windows default microphone" : "Windows default output");
            bool? muted = null;
            if (capture && (volume = GetVolume(device)) is not null && volume.GetMute(out int mute) >= 0) muted = mute != 0;
            return new(id, description, muted);
        }
        catch (Exception ex) when (Unavailable(ex)) { return null; }
        finally { Release(volume); Release(device); }
    }

    private static IEndpointVolume? GetVolume(IDevice device)
    {
        Guid iid = typeof(IEndpointVolume).GUID;
        if (device.Activate(ref iid, 23, IntPtr.Zero, out object instance) < 0) return null;
        if (instance is IEndpointVolume volume) return volume;
        Release(instance);
        return null;
    }

    private static string? DeviceName(IDevice device)
    {
        IPropertyStore? store = null;
        PropVariant value = default;
        try
        {
            if (device.OpenPropertyStore(0, out store) < 0) return null;
            var key = new PropertyKey { Format = new("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 };
            if (store.GetValue(ref key, out value) < 0 || value.Type != 31 || value.Value == IntPtr.Zero) return null;
            return Marshal.PtrToStringUni(value.Value);
        }
        finally { if (value.Type != 0) PropVariantClear(ref value); Release(store); }
    }

    internal static bool Unavailable(Exception ex) => ex is COMException or InvalidCastException or UnauthorizedAccessException
        or TypeLoadException or NotSupportedException;

    private static void Release(object? obj)
    {
        if (obj is not null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj);
    }

    [StructLayout(LayoutKind.Sequential)] private struct PropertyKey { public Guid Format; public uint Id; }
    // PROPVARIANT union is 16 bytes at offset 8 on x64; only VT_LPWSTR is interpreted.
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public IntPtr Value;
    }
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant variant);

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, uint mask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice endpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint clsCtx, IntPtr activation, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(uint flags, out IPropertyStore properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint channels);
        [PreserveSig] int SetMasterVolumeLevel(float db, IntPtr context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float volume, IntPtr context);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float volume);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float db, IntPtr context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float volume, IntPtr context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float volume);
        [PreserveSig] int SetMute(int mute, IntPtr context);
        [PreserveSig] int GetMute(out int mute);
    }
}
