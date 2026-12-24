using AudioBack.Core.Audio;
using AudioBack.Core.Buffering;
using AudioBack.Core.Configuration;
using AudioBack.Core.Export;
using AudioBack.Core.Library;
using Xunit;

namespace AudioBack.Core.Tests;

public class AppSupportTests
{
    [Fact]
    public void Saved_replays_are_listed_with_their_duration_and_never_collide()
    {
        string directory = Directory.CreateTempSubdirectory("audioback-").FullName;
        try
        {
            using var buffer = new RollingBuffer(Internal.SampleRate * 10);
            buffer.Commit(TrackKind.Microphone, Internal.SampleRate * 2);
            using var snapshot = buffer.CreateSnapshot(buffer.EndFrame);
            var settings = new Settings { OutputDirectory = directory, Format = AudioFileFormat.Wav };
            var now = new DateTime(2026, 1, 2, 3, 4, 5);

            ClipSaver.Save(snapshot, settings, now, null!);
            ClipSaver.Save(snapshot, settings, now, null!);
            File.WriteAllText(Path.Combine(directory, "broken.wav"), "nope");

            var clips = ClipFiles.Recent(directory, 5);
            Assert.Equal(2, clips.Count);
            Assert.All(clips, c => Assert.Equal(2, c.Duration.TotalSeconds));
            Assert.Contains(clips, c => c.Name == "Replay 2026-01-02 03.04.05 (2)");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Shortcuts_need_a_modifier_unless_they_are_function_keys()
    {
        Assert.Equal(["Ctrl", "Shift", "F9"], Hotkey.Default.Parts);
        Assert.True(new Hotkey(HotkeyModifiers.None, 0x70).IsValid);
        Assert.False(new Hotkey(HotkeyModifiers.Shift, 'A').IsValid);
        Assert.True(new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt, 'R').IsValid);
    }
}

public class ShortcutSettingsTests
{
    [Fact]
    public void Having_no_shortcut_is_remembered()
    {
        string path = Path.GetTempFileName();
        try
        {
            new Settings { Shortcut = Hotkey.None, OnboardingDone = true }.Save(path);
            var loaded = Settings.Load(path);
            Assert.Equal(Hotkey.None, loaded.Shortcut);
            Assert.True(loaded.OnboardingDone);
            Assert.Empty(loaded.Shortcut.Parts);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public class UpdateCheckTests
{
    private const string Page = "https://github.com/AlbertoLinde/audio-back/releases/tag/";

    [Fact]
    public void Picks_the_highest_published_version()
    {
        var release = AudioBack.Core.Updates.UpdateCheck.Parse($$"""
            [
              { "tag_name": "v0.2.0", "html_url": "{{Page}}v0.2.0", "prerelease": true },
              { "tag_name": "v0.10.0", "html_url": "{{Page}}v0.10.0" },
              { "tag_name": "v9.0.0", "html_url": "{{Page}}v9.0.0", "draft": true },
              { "tag_name": "v8.0.0", "html_url": "https://example.com/v8.0.0" },
              { "tag_name": "nightly", "html_url": "{{Page}}nightly" }
            ]
            """);

        Assert.Equal(new Version(0, 10, 0), release!.Version);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""{ "message": "rate limited" }""")]
    public void Answers_nothing_without_releases(string json) =>
        Assert.Null(AudioBack.Core.Updates.UpdateCheck.Parse(json));
}
