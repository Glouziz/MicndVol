using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

internal enum Flow { Render, Capture }

internal sealed class Device
{
    public readonly string Id;
    public readonly string Name;

    public Device(string id, string name) { Id = id; Name = name; }
    public override string ToString() { return Name; }
}

internal sealed class Audio : IDisposable
{
    // Share the COM activation type with NAudio to avoid duplicate RCW casts.
    private readonly IDeviceEnumerator enumerator = (IDeviceEnumerator)Activator.CreateInstance(typeof(NAudio.CoreAudioApi.MMDeviceEnumerator).Assembly.GetType("NAudio.CoreAudioApi.Interfaces.MMDeviceEnumeratorComObject"));

    public string DefaultId(Flow flow, int role = 0)
    {
        IDevice device;
        int result = enumerator.GetDefaultAudioEndpoint(flow, role, out device);
        if (result == unchecked((int)0x80070490)) return null;
        Marshal.ThrowExceptionForHR(result);
        try { return device.GetId(); }
        finally { Marshal.ReleaseComObject(device); }
    }

    public List<Device> Devices(Flow flow)
    {
        IDeviceCollection collection = enumerator.EnumAudioEndpoints(flow, 1);
        try
        {
            var devices = new List<Device>();
            uint count = collection.GetCount();
            for (uint i = 0; i < count; i++)
            {
                IDevice device = collection.Item(i);
                try { devices.Add(new Device(device.GetId(), Name(device))); }
                finally { Marshal.ReleaseComObject(device); }
            }
            return devices;
        }
        finally { Marshal.ReleaseComObject(collection); }
    }

    private static string Name(IDevice device)
    {
        IPropertyStore store = device.OpenPropertyStore(0);
        try
        {
            var key = new PropertyKey { Format = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 };
            PropVariant value;
            store.GetValue(ref key, out value);
            try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) : device.GetId(); }
            finally { PropVariantClear(ref value); }
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    public int Volume(string id, int? percent)
    {
        return AccessVolume(id, percent, true);
    }

    public void SetVolume(string id, int percent)
    {
        AccessVolume(id, percent, false);
    }

    private int AccessVolume(string id, int? percent, bool readBack)
    {
        IDevice device = enumerator.GetDevice(id);
        try
        {
            Guid iid = typeof(IEndpointVolume).GUID;
            var endpoint = (IEndpointVolume)device.Activate(ref iid, 23, IntPtr.Zero);
            try
            {
                if (percent.HasValue) endpoint.SetMasterVolumeLevelScalar(percent.Value / 100f, IntPtr.Zero);
                return readBack ? (int)Math.Round(endpoint.GetMasterVolumeLevelScalar() * 100) : 0;
            }
            finally { Marshal.ReleaseComObject(endpoint); }
        }
        finally { Marshal.ReleaseComObject(device); }
    }

    public void RenameMicrophone(string id, string label)
    {
        SetEndpointText(id, new PropertyKey { Format = new Guid("B3F8FA53-0004-438E-9003-51A46E139BFC"), Id = 6 }, "MicndVol");
        SetEndpointText(id, new PropertyKey { Format = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 2 }, label);
    }

    private static void SetEndpointText(string id, PropertyKey key, string name)
    {
        var policy = (IPolicyConfig)new PolicyConfig();

        var value = new PropVariant { Type = 31, Pointer = Marshal.StringToCoTaskMemUni(name) };
        try { policy.SetPropertyValue(id, 0, ref key, ref value); }
        finally
        {
            PropVariantClear(ref value);
            Marshal.ReleaseComObject(policy);
        }
    }

    public void SetDefault(string id, int? onlyRole = null)
    {
        var policy = (IPolicyConfig)new PolicyConfig();
        try
        {
            // Console, multimedia and communications are separate Windows defaults.
            for (int role = 0; role < 3; role++)
                if (!onlyRole.HasValue || onlyRole.Value == role) policy.SetDefaultEndpoint(id, role);
        }
        finally { Marshal.ReleaseComObject(policy); }
    }

    public void Dispose() { Marshal.ReleaseComObject(enumerator); }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);
}

[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey
{
    public Guid Format;
    public uint Id;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PropVariant
{
    public ushort Type;
    private ushort reserved1, reserved2, reserved3;
    public IntPtr Pointer;
    private IntPtr unionPadding;
}



[ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
internal class PolicyConfig { }

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDeviceEnumerator
{
    IDeviceCollection EnumAudioEndpoints(Flow flow, uint mask);
    [PreserveSig] int GetDefaultAudioEndpoint(Flow flow, int role, out IDevice endpoint);
    IDevice GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDeviceCollection
{
    uint GetCount();
    IDevice Item(uint index);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDevice
{
    [return: MarshalAs(UnmanagedType.IUnknown)]
    object Activate(ref Guid iid, uint clsctx, IntPtr parameters);
    IPropertyStore OpenPropertyStore(uint access);
    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetId();
}

[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPropertyStore
{
    uint GetCount();
    void GetAt(uint index, out PropertyKey key);
    void GetValue(ref PropertyKey key, out PropVariant value);
}

[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IEndpointVolume
{
    void RegisterControlChangeNotify(IntPtr callback);
    void UnregisterControlChangeNotify(IntPtr callback);
    uint GetChannelCount();
    void SetMasterVolumeLevel(float decibels, IntPtr context);
    void SetMasterVolumeLevelScalar(float scalar, IntPtr context);
    float GetMasterVolumeLevel();
    float GetMasterVolumeLevelScalar();
}

// The leading methods reserve the vtable slots before SetDefaultEndpoint.
[ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPolicyConfig
{
    void GetMixFormat();
    void GetDeviceFormat();
    void ResetDeviceFormat();
    void SetDeviceFormat();
    void GetProcessingPeriod();
    void SetProcessingPeriod();
    void GetShareMode();
    void SetShareMode();
    void GetPropertyValue();
    void SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int effectsStore, ref PropertyKey key, ref PropVariant value);
    void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
}
