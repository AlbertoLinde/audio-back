using System.Globalization;
using AudioBack.Core;
using AudioBack.Core.Audio;
using AudioBack.Core.Capture;
using AudioBack.Core.Configuration;
using AudioBack.Core.Export;
using AudioBack.Core.Synchronization;
using AudioBack.Windows.Devices;
using AudioBack.Windows.Wasapi;

namespace AudioBack.Cli;

internal static class ConsoleApp
{
    public static void PrintDevices()
    {
        foreach (TrackKind track in Enum.GetValues<TrackKind>())
        {
            Console.WriteLine(track == TrackKind.Microphone ? "Microphones:" : "System audio outputs:");
            foreach (AudioDevice device in AudioDevices.List(track))
                Console.WriteLine($"  {(device.IsDefault ? "*" : " ")} {device.Name}");
        }
    }

    public static int RecordOnce(Settings settings, TimeSpan duration)
    {
        using var session = new Session(settings);
        Thread.Sleep(duration);
        foreach (TrackKind track in Enum.GetValues<TrackKind>())
        {
            SourceStatus status = session.StatusOf(track);
            Console.WriteLine($"{track}: {status.State} {status.DeviceName} {status.Format} {status.Message}");
        }

        EngineStatus engine = session.Engine.GetStatus();
        Print("Microphone", engine.Microphone);
        Print("System    ", engine.System);
        Console.WriteLine($"Buffered {engine.Buffered.TotalSeconds:F2} s, {engine.BufferBytes / 1e6:F1} MB, dropped packets {engine.DroppedPackets}");
        Console.WriteLine(session.Save());
        return 0;

        static void Print(string name, TrackStats s) => Console.WriteLine(
            $"{name}: packets {s.Packets}, discontinuities {s.Discontinuities}, resyncs {s.Resyncs}, timestamp errors {s.TimestampErrors}, " +
            $"drift {s.DriftPpm:F0} ppm, phase error {s.PhaseErrorMs:F2} ms");
    }

    public static void Menu(Settings settings)
    {
        while (true)
        {
            Clear();
            Console.WriteLine($"{AppInfo.Name} {AppInfo.Version}");
            Console.WriteLine();
            Console.WriteLine($"  1. Microphone ......... {DeviceLabel(TrackKind.Microphone, settings.MicrophoneEnabled, settings.MicrophoneId)}");
            Console.WriteLine($"  2. System audio ....... {DeviceLabel(TrackKind.System, settings.SystemEnabled, settings.SystemDeviceId)}");
            Console.WriteLine($"  3. Buffer length ...... {TimeSpan.FromSeconds(settings.BufferSeconds):g} (about {settings.BufferSeconds * (double)Internal.BytesPerSecond / 1e6:F0} MB)");
            Console.WriteLine($"  4. Saved tracks ....... {settings.Tracks}");
            Console.WriteLine($"  5. Output folder ...... {Session.OutputDirectory(settings)}");
            Console.WriteLine($"  6. Format ............. {settings.Format}{(settings.Format == AudioFileFormat.Mp3 ? $" {settings.Mp3Kbps} kbps" : "")}");
            Console.WriteLine();
            Console.WriteLine("  Enter. Start listening      Q. Quit");
            Console.WriteLine("  Nothing is recorded until you start.");

            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            Settings previous = settings;
            switch (key.KeyChar)
            {
                case '1': settings = PickDevice(settings, TrackKind.Microphone); break;
                case '2': settings = PickDevice(settings, TrackKind.System); break;
                case '3': settings = PickBuffer(settings); break;
                case '4': settings = settings with { Tracks = (ExportTracks)(((int)settings.Tracks + 1) % 4) }; break;
                case '5': settings = PickFolder(settings); break;
                case '6': settings = settings with { Format = (AudioFileFormat)(((int)settings.Format + 1) % 3) }; break;
                case 'q' or 'Q': return;
                default:
                    if (key.Key == ConsoleKey.Enter) Listen(settings);
                    break;
            }

            if (settings != previous) settings.Save(Settings.DefaultPath);
        }
    }

    private static void Listen(Settings settings)
    {
        using var session = new Session(settings);
        string message = "";
        Clear();
        while (true)
        {
            if (Console.KeyAvailable)
            {
                switch (Console.ReadKey(intercept: true).Key)
                {
                    case ConsoleKey.S:
                        try { message = session.Save(); }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
                        {
                            message = "Could not save: " + e.Message;
                        }

                        Clear();
                        break;
                    case ConsoleKey.P:
                        if (session.Engine.IsPaused) session.Engine.Resume();
                        else session.Engine.Pause();
                        break;
                    case ConsoleKey.C:
                        session.Engine.Clear();
                        message = "Buffer cleared.";
                        Clear();
                        break;
                    case ConsoleKey.Q:
                        return;
                }
            }

            EngineStatus status = session.Engine.GetStatus();
            if (!Console.IsOutputRedirected) Console.SetCursorPosition(0, 0);
            Line(status.Paused ? "PAUSED (nothing new is recorded)" : "LISTENING");
            Line("");
            Line(Meter(session, TrackKind.Microphone, settings.MicrophoneEnabled));
            Line(Meter(session, TrackKind.System, settings.SystemEnabled));
            Line("");
            Line($"Buffered {status.Buffered:hh\\:mm\\:ss} of {status.Capacity:hh\\:mm\\:ss}, {status.BufferBytes / 1e6:F1} MB, dropped packets {status.DroppedPackets}");
            Line($"Drift: mic {status.Microphone.DriftPpm:F0} ppm, system {status.System.DriftPpm:F0} ppm");
            Line("");
            Line("S save   P pause/resume   C clear buffer   Q back to menu");
            Line(message);
            Thread.Sleep(150);
        }
    }

    private static string Meter(Session session, TrackKind track, bool enabled)
    {
        string name = track == TrackKind.Microphone ? "Microphone  " : "System audio";
        float peak = session.Engine.TakePeak(track);
        if (!enabled) return $"{name}  off";

        SourceStatus status = session.StatusOf(track);
        if (status.State != SourceState.Capturing) return $"{name}  {status.Message ?? "starting..."}";

        double db = Math.Max(-60, 20 * Math.Log10(Math.Max(peak, 1e-6)));
        int width = (int)Math.Round((db + 60) / 60 * 30);
        return $"{name}  [{new string('#', Math.Clamp(width, 0, 30)),-30}] {db,4:F0} dB  {status.DeviceName}";
    }

    private static string DeviceLabel(TrackKind track, bool enabled, string? id)
    {
        if (!enabled) return "off";
        IReadOnlyList<AudioDevice> devices = AudioDevices.List(track);
        if (id is null) return $"Windows default ({devices.FirstOrDefault(d => d.IsDefault)?.Name ?? "none"})";
        return devices.FirstOrDefault(d => d.Id == id)?.Name ?? "selected device (not connected)";
    }

    private static Settings PickDevice(Settings settings, TrackKind track)
    {
        IReadOnlyList<AudioDevice> devices = AudioDevices.List(track);
        Clear();
        Console.WriteLine("  0. Off");
        Console.WriteLine("  1. Follow the Windows default");
        for (int i = 0; i < devices.Count; i++) Console.WriteLine($"  {i + 2}. {devices[i].Name}");
        Console.Write("Choice (Enter to keep): ");
        if (!int.TryParse(Console.ReadLine(), out int choice) || choice < 0 || choice > devices.Count + 1) return settings;

        bool enabled = choice != 0;
        string? id = choice >= 2 ? devices[choice - 2].Id : null;
        return track == TrackKind.Microphone
            ? settings with { MicrophoneEnabled = enabled, MicrophoneId = id }
            : settings with { SystemEnabled = enabled, SystemDeviceId = id };
    }

    private static Settings PickBuffer(Settings settings)
    {
        Console.Write("\nMinutes, from 0.25 to 120 (Enter to keep): ");
        string text = (Console.ReadLine() ?? "").Replace(',', '.');
        if (!double.TryParse(text, CultureInfo.InvariantCulture, out double minutes)) return settings;
        double seconds = Math.Clamp(minutes * 60, Settings.MinimumBuffer.TotalSeconds, Settings.MaximumBuffer.TotalSeconds);
        return settings with { BufferSeconds = (int)Math.Round(seconds) };
    }

    private static Settings PickFolder(Settings settings)
    {
        Console.Write("\nFolder (Enter to keep, - for the default): ");
        string text = (Console.ReadLine() ?? "").Trim().Trim('"');
        return text switch
        {
            "" => settings,
            "-" => settings with { OutputDirectory = null },
            _ when Path.IsPathFullyQualified(text) => settings with { OutputDirectory = text },
            _ => settings,
        };
    }

    private static void Clear()
    {
        if (!Console.IsOutputRedirected) Console.Clear();
    }

    private static void Line(string text)
    {
        int width = Console.IsOutputRedirected ? 100 : Math.Max(20, Console.WindowWidth - 1);
        Console.WriteLine(text.Length >= width ? text : text.PadRight(width));
    }
}
