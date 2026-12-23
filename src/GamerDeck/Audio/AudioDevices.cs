using System.Runtime.InteropServices;

namespace GamerDeck.Audio;

/// <param name="IsDesktop">True for an output (speakers/headphones): we record what it plays.</param>
public record AudioDevice(string Id, string Name, bool IsDesktop)
{
    public string Label => IsDesktop ? $"Desktop sound: {Name}" : Name;
}

public static class AudioDevices
{
    private const int Render = 0, Capture = 1, Active = 1;

    public static List<AudioDevice> List()
    {
        var result = new List<AudioDevice>();
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorClass();
        foreach (int flow in new[] { Capture, Render })
        {
            enumerator.EnumAudioEndpoints(flow, Active, out var devices);
            devices.GetCount(out uint count);
            for (uint i = 0; i < count; i++)
            {
                devices.Item(i, out var device);
                device.GetId(out string id);
                result.Add(new AudioDevice(id, FriendlyName(device), flow == Render));
            }
        }
        return result;
    }

    private static string FriendlyName(IMMDevice device)
    {
        device.OpenPropertyStore(0, out var store);
        var key = new PropertyKey { FormatId = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), PropertyId = 14 };
        store.GetValue(ref key, out var value);
        try
        {
            const ushort unicodeString = 31;
            return value.Type == unicodeString ? Marshal.PtrToStringUni(value.Value) ?? "Unknown" : "Unknown";
        }
        finally { Native.PropVariantClear(ref value); }
    }
}
