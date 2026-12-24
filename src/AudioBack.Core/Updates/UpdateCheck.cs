using System.Text.Json;

namespace AudioBack.Core.Updates;

public sealed record Release(Version Version, Uri Page);

/// <summary>
/// Asks GitHub for the newest release. Nothing about the user or the PC is sent beyond
/// what any web request carries, and nothing is downloaded or installed.
/// </summary>
public static class UpdateCheck
{
    private const string ReleasesPage = "https://github.com/AlbertoLinde/audio-back/releases/";
    private const string Api = "https://api.github.com/repos/AlbertoLinde/audio-back/releases";

    /// <returns>The newest published release, or null when the list holds none.</returns>
    /// <exception cref="HttpRequestException">GitHub could not be reached.</exception>
    public static async Task<Release?> LatestAsync(CancellationToken cancellation = default)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("AudioBack");
        return Parse(await client.GetStringAsync(Api, cancellation).ConfigureAwait(false));
    }

    public static Release? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array) return null;

        Release? newest = null;
        foreach (JsonElement release in document.RootElement.EnumerateArray())
        {
            if (release.TryGetProperty("draft", out JsonElement draft) && draft.ValueKind == JsonValueKind.True) continue;
            if (!release.TryGetProperty("tag_name", out JsonElement tag)
                || !Version.TryParse(tag.GetString()?.TrimStart('v'), out Version? version)) continue;

            // Only pages of this project are ever opened.
            if (!release.TryGetProperty("html_url", out JsonElement url)
                || url.GetString() is not { } page
                || !page.StartsWith(ReleasesPage, StringComparison.Ordinal)) continue;

            if (newest is null || version > newest.Version) newest = new Release(version, new Uri(page));
        }

        return newest;
    }
}
