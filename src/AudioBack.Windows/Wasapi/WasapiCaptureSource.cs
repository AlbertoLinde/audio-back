using System.Runtime.InteropServices;
using AudioBack.Core.Audio;
using AudioBack.Core.Capture;
using AudioBack.Windows.Devices;
using AudioBack.Windows.Interop;

namespace AudioBack.Windows.Wasapi;

public enum SourceState
{
    Stopped,
    Capturing,
    Unavailable,
}

public sealed record SourceStatus(SourceState State, string? DeviceName = null, CaptureFormat? Format = null, string? Message = null);

/// <summary>
/// Shared mode, event driven capture of one endpoint on its own thread. It reopens the device
/// after a disconnection, a format change or a change of the Windows default device.
/// </summary>
public sealed class WasapiCaptureSource : IDisposable
{
    private const long BufferDurationHns = 2_000_000;
    private const int RetryMs = 1000;

    private readonly TrackKind _track;
    private readonly string? _deviceId;
    private readonly Action<CapturePacket> _sink;
    private readonly ManualResetEvent _stop = new(false);
    private Thread? _thread;
    private volatile SourceStatus _status = new(SourceState.Stopped);

    /// <param name="track">Microphone captures an input; System records an output in loopback.</param>
    /// <param name="deviceId">A specific endpoint, or null to follow the Windows default.</param>
    /// <param name="sink">Receives packets on the capture thread. It must not block.</param>
    public WasapiCaptureSource(TrackKind track, string? deviceId, Action<CapturePacket> sink)
    {
        _track = track;
        _deviceId = deviceId;
        _sink = sink;
    }

    public SourceStatus Status => _status;

    public void Start()
    {
        if (_thread is not null) return;
        _stop.Reset();
        _thread = new Thread(Run) { IsBackground = true, Name = $"Capture {_track}" };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    public void Stop()
    {
        _stop.Set();
        _thread?.Join();
        _thread = null;
        _status = new(SourceState.Stopped);
    }

    public void Dispose()
    {
        Stop();
        _stop.Dispose();
    }

    private void Run()
    {
        int taskIndex = 0;
        nint mmcss = CoreAudio.AvSetMmThreadCharacteristics("Audio", ref taskIndex);
        try
        {
            while (!_stop.WaitOne(0))
            {
                try
                {
                    Capture();
                }
                catch (Exception e) when (e is COMException or InvalidCastException or NotSupportedException or UnauthorizedAccessException or ArgumentException)
                {
                    _status = new(SourceState.Unavailable, Message: Describe(e));
                    if (_stop.WaitOne(RetryMs)) break;
                }
            }
        }
        finally
        {
            if (mmcss != 0) CoreAudio.AvRevertMmThreadCharacteristics(mmcss);
        }
    }

    // Returns normally when stopped or when the default device changed.
    private void Capture()
    {
        IMMDeviceEnumerator enumerator = CoreAudio.CreateEnumerator();
        IMMDevice device;
        Check(_deviceId is null
            ? enumerator.GetDefaultAudioEndpoint(AudioDevices.Flow(_track), CoreAudio.RoleConsole, out device)
            : enumerator.GetDevice(_deviceId, out device));
        Check(device.GetState(out int state));
        if (state != CoreAudio.DeviceStateActive) throw new COMException("Device not active", CoreAudio.DeviceInvalidated);
        Check(device.GetId(out string openedId));

        Guid clientId = typeof(IAudioClient).GUID;
        Check(device.Activate(ref clientId, CoreAudio.ClsCtxAll, 0, out object instance));
        var client = (IAudioClient)instance;

        nint formatPointer = 0;
        using var ready = new AutoResetEvent(false);
        try
        {
            Check(client.GetMixFormat(out formatPointer));
            CaptureFormat format = WaveFormat.Parse(formatPointer);
            int flags = CoreAudio.StreamEventCallback | (_track == TrackKind.System ? CoreAudio.StreamLoopback : 0);
            Check(client.Initialize(0, flags, BufferDurationHns, 0, formatPointer, 0));
            Check(client.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle()));

            Guid captureId = typeof(IAudioCaptureClient).GUID;
            Check(client.GetService(ref captureId, out object service));
            var capture = (IAudioCaptureClient)service;

            Check(client.Start());
            _status = new(SourceState.Capturing, AudioDevices.Name(device), format);
            try
            {
                WaitHandle[] handles = [_stop, ready];
                long nextDefaultCheck = Environment.TickCount64 + RetryMs;
                while (WaitHandle.WaitAny(handles, 100) != 0)
                {
                    Read(capture, format);
                    if (_deviceId is null && Environment.TickCount64 >= nextDefaultCheck)
                    {
                        nextDefaultCheck = Environment.TickCount64 + RetryMs;
                        if (AudioDevices.DefaultId(enumerator, _track) != openedId) return;
                    }
                }
            }
            finally
            {
                client.Stop();
                Marshal.ReleaseComObject(service);
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(formatPointer);
            Marshal.ReleaseComObject(client);
        }
    }

    private void Read(IAudioCaptureClient capture, CaptureFormat format)
    {
        while (true)
        {
            Check(capture.GetNextPacketSize(out int size));
            if (size == 0) return;

            int result = capture.GetBuffer(out nint data, out int frames, out int flags, out long position, out long qpc);
            Check(result);
            if (result == CoreAudio.BufferEmpty) return;

            CapturePacket packet = CapturePacket.Rent(_track, format, frames, position, qpc, (PacketFlags)flags, out byte[] buffer);
            if (!packet.Flags.HasFlag(PacketFlags.Silent))
                Marshal.Copy(data, buffer, 0, frames * format.BytesPerFrame);
            Check(capture.ReleaseBuffer(frames));
            _sink(packet);
        }
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    private string Describe(Exception e) => e.HResult switch
    {
        CoreAudio.AccessDenied when _track == TrackKind.Microphone =>
            "Windows is blocking microphone access. Allow it in Settings > Privacy & security > Microphone.",
        CoreAudio.DeviceInUse => "Another application is using the device exclusively.",
        CoreAudio.DeviceInvalidated => "The device is disconnected.",
        unchecked((int)0x80070490) => "No device is available.",
        _ => $"The device cannot be used (0x{e.HResult:X8}).",
    };
}
