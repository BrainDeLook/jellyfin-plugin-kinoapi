using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;

namespace Jellyfin.Plugin.KinoApi;

internal readonly record struct KinoId(string Source, string Value)
{
    internal string Route => $"{Source}/{Uri.EscapeDataString(Value)}";
}

internal static class KinoClient
{
    private static readonly HttpClient Api = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        BaseAddress = new Uri("https://kinoapi.lampac.dev/api/v1/"),
        Timeout = TimeSpan.FromSeconds(15)
    };

    private static readonly HttpClient Artwork = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    private static readonly MemoryCache Cache = new(new MemoryCacheOptions { SizeLimit = 384 });
    private static readonly SemaphoreSlim Requests = new(1, 1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private static long _nextRequest;

    internal static string Language(string? requested) =>
        string.IsNullOrWhiteSpace(requested) || requested.Equals("ru", StringComparison.OrdinalIgnoreCase)
            || requested.StartsWith("ru-", StringComparison.OrdinalIgnoreCase) ? "ru" : "en";

    internal static Uri? ImageUri(string? address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var url)
            || url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort || url.UserInfo.Length != 0)
        {
            return null;
        }

        return url.IdnHost is "image.tmdb.org" or "avatars.mds.yandex.net" or "kinopoiskapiunofficial.tech"
            ? url
            : null;
    }

    internal static Task<HttpResponseMessage> ImageResponse(string url, CancellationToken token) =>
        ImageUri(url) is { } address
            ? Artwork.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, token)
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

    internal static Task<KinoTitle[]?> Search(string name, string type, int? year, bool exact, string language, CancellationToken token)
    {
        var yearParameter = year is >= 1870 and <= 2200 ? $"&year={year.Value.ToString(CultureInfo.InvariantCulture)}" : "";
        var exactParameter = exact ? "&exact=true" : "";
        return Get<KinoTitle[]>($"titles/search?q={Uri.EscapeDataString(name)}&type={type}{yearParameter}{exactParameter}&view=compact&limit=20", token, language);
    }

    internal static Task<KinoTitle?> Title(KinoId id, string type, string language, CancellationToken token) =>
        Get<KinoTitle>($"titles/by/{id.Route}?type={type}&include=images", token, language);

    internal static Task<KinoCredit[]?> Credits(KinoId id, string type, CancellationToken token) =>
        Get<KinoCredit[]>($"titles/by/{id.Route}/credits?type={type}", token);

    internal static async Task<KinoSeason?> Season(KinoId id, int number, CancellationToken token)
    {
        var seasons = await Get<KinoSeason[]>($"tv/by/{id.Route}/seasons", token);
        return seasons?.FirstOrDefault(season => season.Number == number);
    }

    internal static async Task<KinoEpisode?> Episode(KinoId id, int season, int episode, CancellationToken token)
    {
        var path = $"tv/by/{id.Route}/seasons/{season.ToString(CultureInfo.InvariantCulture)}/episodes";
        var episodes = await Get<KinoEpisode[]>(path, token);
        return episodes?.FirstOrDefault(item => item.Number == episode);
    }

    private static async Task<T?> Get<T>(string path, CancellationToken token, string? language = null) where T : class
    {
        var key = Plugin.Instance?.Configuration.ApiKey?.Trim();
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        var keyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        var cacheKey = (keyHash, path, language);
        if (Cache.TryGetValue<T>(cacheKey, out var cached))
        {
            return cached;
        }

        await Requests.WaitAsync(token);
        try
        {
            if (Cache.TryGetValue<T>(cacheKey, out cached))
            {
                return cached;
            }

            for (var attempt = 0; ; attempt++)
            {
                var delay = _nextRequest - Environment.TickCount64;
                if (delay > 0)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(delay), token);
                }

                _nextRequest = Environment.TickCount64 + 130;
                using var request = new HttpRequestMessage(HttpMethod.Get, path);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                if (language is not null)
                {
                    request.Headers.AcceptLanguage.ParseAdd(language);
                }

                using var response = await Api.SendAsync(request, token);
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    var retryAfter = response.Headers.RetryAfter;
                    var wait = retryAfter?.Delta ?? (retryAfter?.Date - DateTimeOffset.UtcNow) ?? TimeSpan.FromSeconds(1);
                    _nextRequest = Environment.TickCount64 + (long)Math.Clamp(wait.TotalMilliseconds, 130, 86_400_000);
                    if (attempt == 0 && wait <= TimeSpan.FromSeconds(5))
                    {
                        continue;
                    }
                }

                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    Cache.Set<T?>(cacheKey, null, new MemoryCacheEntryOptions().SetSize(1).SetAbsoluteExpiration(TimeSpan.FromMinutes(2)));
                    return null;
                }

                if (!response.IsSuccessStatusCode)
                {
                    response.Headers.TryGetValues("X-Request-Id", out var ids);
                    throw new HttpRequestException($"KinoAPI returned HTTP {(int)response.StatusCode} for {path.Split('?')[0]}. Request ID: {ids?.FirstOrDefault() ?? "unknown"}.", null, response.StatusCode);
                }

                var body = await response.Content.ReadFromJsonAsync<Envelope<T>>(Json, token);
                if (body?.Data is not { } data)
                {
                    throw new JsonException("KinoAPI response did not contain data.");
                }

                Cache.Set(cacheKey, data, new MemoryCacheEntryOptions().SetSize(1).SetAbsoluteExpiration(TimeSpan.FromMinutes(15)));
                return data;
            }
        }
        finally
        {
            Requests.Release();
        }
    }
}
