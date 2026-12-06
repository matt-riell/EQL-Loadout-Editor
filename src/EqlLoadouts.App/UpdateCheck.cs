using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using EqlLoadouts.Core;

namespace EqlLoadouts.App;

/// <summary>
/// Asks GitHub for the latest release when the user has turned the check on. Nothing is sent but the
/// request itself, with a generic client name.
/// </summary>
internal static class UpdateCheck
{
    public const string ReleasesPage = "https://github.com/matt-riell/EQL-Loadout-Editor/releases/latest";

    private const string LatestRelease = "https://api.github.com/repos/matt-riell/EQL-Loadout-Editor/releases/latest";

    /// <summary>The newer release's tag, or null when this is the latest or the check failed.</summary>
    public static async Task<string?> NewerReleaseAsync(CancellationToken cancel)
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("EqlLoadoutEditor");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            using var response = await client.GetAsync(LatestRelease, cancel).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var body = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
            using var json = await JsonDocument.ParseAsync(body, cancellationToken: cancel).ConfigureAwait(false);
            if (!json.RootElement.TryGetProperty("tag_name", out var tagElement) || tagElement.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var tag = tagElement.GetString();
            return ReleaseVersion.IsNewer(tag, CurrentVersion()) ? tag : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException)
        {
            return null;
        }
    }

    /// <summary>The version in the project file, from the informational version the build stamps.</summary>
    public static Version CurrentVersion()
    {
        var assembly = typeof(UpdateCheck).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (ReleaseVersion.TryParseTag(informational, out var version))
        {
            return version;
        }

        return assembly.GetName().Version ?? new Version(0, 0, 0);
    }
}
