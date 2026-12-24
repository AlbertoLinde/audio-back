using System.Runtime.InteropServices;
using AudioBack.Core.Audio;
using AudioBack.Windows.Interop;

namespace AudioBack.Windows.Devices;

public sealed record AudioDevice(string Id, string Name, bool IsDefault);

/// <summary>Active endpoints: inputs for the microphone, outputs for system audio.</summary>
public static class AudioDevices
{
    public static IReadOnlyList<AudioDevice> List(TrackKind track)
    {
        IMMDeviceEnumerator enumerator = CoreAudio.CreateEnumerator();
        Marshal.ThrowExceptionForHR(enumerator.EnumAudioEndpoints(Flow(track), CoreAudio.DeviceStateActive, out var collection));
        Marshal.ThrowExceptionForHR(collection.GetCount(out int count));

        string? defaultId = DefaultId(enumerator, track);
        var devices = new List<AudioDevice>(count);
        for (int i = 0; i < count; i++)
        {
            if (collection.Item(i, out IMMDevice device) < 0 || device.GetId(out string id) < 0) continue;
            devices.Add(new AudioDevice(id, Name(device), id == defaultId));
        }

        return devices;
    }

    internal static EDataFlow Flow(TrackKind track) => track == TrackKind.Microphone ? EDataFlow.Capture : EDataFlow.Render;

    internal static string? DefaultId(IMMDeviceEnumerator enumerator, TrackKind track) =>
        enumerator.GetDefaultAudioEndpoint(Flow(track), CoreAudio.RoleConsole, out IMMDevice device) >= 0 && device.GetId(out string id) >= 0
            ? id
            : null;

    internal static string Name(IMMDevice device)
    {
        if (device.OpenPropertyStore(0, out IPropertyStore store) < 0) return "Unknown device";
        PropertyKey key = PropertyKey.FriendlyName;
        if (store.GetValue(ref key, out PropVariant value) < 0) return "Unknown device";
        try
        {
            const ushort lpwstr = 31;
            return value.Type == lpwstr ? Marshal.PtrToStringUni(value.Value) ?? "Unknown device" : "Unknown device";
        }
        finally
        {
            _ = CoreAudio.PropVariantClear(ref value);
        }
    }
}
