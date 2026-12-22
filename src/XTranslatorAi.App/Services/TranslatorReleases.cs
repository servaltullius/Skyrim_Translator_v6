using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace XTranslatorAi.App.Services;

/// <summary>The translator's versions on GitHub. A request says nothing of the user: no key, no file, no version in use.</summary>
public sealed class TranslatorReleases
{
    private const string Repository = "servaltullius/Skyrim_Translator_v6";

    private readonly HttpClient _httpClient;

    public TranslatorReleases(HttpClient httpClient) => _httpClient = httpClient;

    /// <summary>The version of this program, as its releases are named (three numbers).</summary>
    public static Version Installed { get; } = typeof(TranslatorReleases).Assembly.GetName().Version is { } version
        ? new Version(version.Major, version.Minor, version.Build)
        : new Version(0, 0, 0);

    /// <summary>Where a version is downloaded, with what changed and how to put it in place.</summary>
    public static string PageOf(Version version) => $"https://github.com/{Repository}/releases/tag/{version}";

    /// <summary>The last version that can be downloaded; null when the last one's files are still being uploaded.</summary>
    /// <exception cref="HttpRequestException">GitHub was not reached or refused.</exception>
    /// <exception cref="JsonException">The answer was not GitHub's (a sign-in page of the network, say).</exception>
    public async Task<Version?> FindLatestAsync(CancellationToken cancellationToken)
    {
        var latest = await GetAsync<Release>("releases/latest", cancellationToken);
        if (latest.TranslatorVersion != null) return latest.DownloadableVersion;

        // The Korean patch is released here too. Out of beta it takes "latest" from the translator, whose own is in the
        // list; that is over 1 MB with its notes, so it is not what is asked for at each start.
        var releases = await GetAsync<Release[]>("releases?per_page=30", cancellationToken);
        return releases.Max(release => release.DownloadableVersion);
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/{path}");
        request.Headers.Add("Accept", "application/vnd.github+json");
        // GitHub refuses a request without one.
        request.Headers.Add("User-Agent", "TulliusTranslator");
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonSerializer.DeserializeAsync<T>(body, cancellationToken: cancellationToken) ?? throw new JsonException("GitHub answered null.");
    }

    private sealed record Release(
        [property: JsonPropertyName("tag_name")] string? Tag,
        [property: JsonPropertyName("draft")] bool IsDraft,
        [property: JsonPropertyName("prerelease")] bool IsPrerelease,
        [property: JsonPropertyName("assets")] Asset[]? Assets)
    {
        /// <summary>Null for a Korean patch ("kopatch-26.10.16-beta39") and anything else that is not three numbers.</summary>
        [JsonIgnore]
        public Version? TranslatorVersion => Version.TryParse(Tag, out var version) && version is { Build: >= 0, Revision: < 0 } && version.ToString() == Tag ? version : null;

        /// <summary>A release is there some minutes before its files: they are built and uploaded, one by one, after it is published.</summary>
        [JsonIgnore]
        public Version? DownloadableVersion => !IsDraft && !IsPrerelease && Has("TulliusTranslator.exe") && Has($"TulliusTranslator-{Tag}.zip")
            ? TranslatorVersion
            : null;

        private bool Has(string file) => Assets?.Any(asset => asset.Name == file && asset.State == "uploaded") == true;
    }

    private sealed record Asset([property: JsonPropertyName("name")] string? Name, [property: JsonPropertyName("state")] string? State);
}
