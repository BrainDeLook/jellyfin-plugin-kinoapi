using System.Globalization;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;

namespace Jellyfin.Plugin.KinoApi;

internal static class KinoTitles
{
    private static readonly (string Key, string Source)[] KnownIds =
        [("Tmdb", "tmdb"), ("Imdb", "imdb"), ("Kinopoisk", "kinopoisk"), ("Tvdb", "tvdb")];

    internal static IEnumerable<KinoId> Identifiers(IReadOnlyDictionary<string, string> ids)
    {
        foreach (var (key, source) in KnownIds)
        {
            if (!ids.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            var id = value.Trim();
            if (source == "imdb")
            {
                if (id.StartsWith("tt", StringComparison.OrdinalIgnoreCase) && id.Length > 2
                    && id.AsSpan(2).IndexOfAnyExceptInRange('0', '9') < 0)
                {
                    yield return new KinoId(source, id.ToLowerInvariant());
                }

                continue;
            }

            if (source == "kinopoisk" && id.StartsWith("kp", StringComparison.OrdinalIgnoreCase))
            {
                id = id[2..];
            }

            if (long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0)
            {
                yield return new KinoId(source, number.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    internal static Dictionary<string, string> ProviderIds(KinoIds? ids)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (ids?.Tmdb is > 0)
        {
            result["Tmdb"] = ids.Tmdb.Value.ToString(CultureInfo.InvariantCulture);
        }

        if (!string.IsNullOrEmpty(ids?.Imdb))
        {
            result["Imdb"] = ids.Imdb;
        }

        if (ids?.Kinopoisk is > 0)
        {
            result["Kinopoisk"] = ids.Kinopoisk.Value.ToString(CultureInfo.InvariantCulture);
        }

        if (ids?.Tvdb is > 0)
        {
            result["Tvdb"] = ids.Tvdb.Value.ToString(CultureInfo.InvariantCulture);
        }

        return result;
    }

    internal static async Task<(KinoTitle Title, KinoId Id)?> ById(
        IReadOnlyDictionary<string, string> ids, string type, string language, CancellationToken token)
    {
        foreach (var id in Identifiers(ids))
        {
            var title = await KinoClient.Title(id, type, language, token);
            if (title?.Type == type)
            {
                return (title, id);
            }
        }

        return null;
    }

    internal static DateTime? Date(DateOnly? date) => date?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    internal static string? LocalText(string language, string? ru, string? en) =>
        language == "ru" ? KinoText.First(ru, en) : KinoText.First(en, ru);

    internal static string? Poster(KinoImages? images) =>
        KinoClient.ImageUri(images?.PosterOriginal)?.AbsoluteUri
        ?? KinoClient.ImageUri(images?.Poster)?.AbsoluteUri
        ?? KinoClient.ImageUri(images?.Kinopoisk?.Poster)?.AbsoluteUri;
}

public abstract class KinoTitleProvider<TItem, TLookup>(string type, ILibraryManager libraryManager) : IRemoteMetadataProvider<TItem, TLookup>
    where TItem : BaseItem, IHasLookupInfo<TLookup>, new()
    where TLookup : ItemLookupInfo, new()
{
    public string Name => Plugin.ProviderName;

    public async Task<MetadataResult<TItem>> GetMetadata(TLookup info, CancellationToken cancellationToken)
    {
        var language = KinoClient.Language(info.MetadataLanguage);
        var match = await KinoTitles.ById(info.ProviderIds, type, language, cancellationToken);
        if (match is null && !KinoTitles.Identifiers(info.ProviderIds).Any() && !string.IsNullOrWhiteSpace(info.Name))
        {
            var parsed = libraryManager.ParseName(info.Name);
            if (parsed.Name.Trim() is { Length: >= 2 } query)
            {
                var candidates = await KinoClient.Search(query, type, info.Year ?? parsed.Year, true, language, cancellationToken);
                if (candidates is [{ } candidate] && candidate.Type == type)
                {
                    match = await KinoTitles.ById(KinoTitles.ProviderIds(candidate.Id), type, language, cancellationToken);
                }
            }
        }

        if (match is not { } found || found.Title.Title?.For(language) is not { } name)
        {
            return new MetadataResult<TItem>();
        }

        var title = found.Title;
        var item = new TItem
        {
            Name = name,
            OriginalTitle = title.Title.Original,
            Overview = title.Description?.For(language),
            Tagline = title.Tagline?.For(language),
            ProductionYear = title.Release?.Year,
            PremiereDate = KinoTitles.Date(title.Release?.Date),
            OfficialRating = title.Release?.AgeRating,
            Genres = title.Genres ?? [],
            ProductionLocations = title.Countries ?? [],
            CommunityRating = title.Ratings?.Tmdb?.Value ?? title.Ratings?.Kinopoisk?.Value ?? title.Ratings?.Imdb?.Value
        };
        if (title.Release?.RuntimeMinutes is > 0 and var runtime)
        {
            item.RunTimeTicks = TimeSpan.FromMinutes(runtime).Ticks;
        }

        foreach (var (provider, id) in KinoTitles.ProviderIds(title.Id))
        {
            item.SetProviderId(provider, id);
        }

        if (title.Trailers?.For(language) is { Length: 11 } video
            && video.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_'))
        {
            item.RemoteTrailers = [new MediaUrl { Url = $"https://www.youtube.com/watch?v={video}" }];
        }

        var result = new MetadataResult<TItem> { Item = item, HasMetadata = true, ResultLanguage = language };
        var credits = await KinoClient.Credits(found.Id, type, cancellationToken);
        foreach (var credit in credits ?? [])
        {
            var personName = KinoTitles.LocalText(language, credit.NameRu, credit.NameEn);
            PersonKind? kind = credit.Profession?.ToLowerInvariant() switch
            {
                "actor" => PersonKind.Actor,
                "director" => PersonKind.Director,
                "writer" or "screenplay" => PersonKind.Writer,
                "producer" => PersonKind.Producer,
                "composer" => PersonKind.Composer,
                _ => null
            };
            if (personName is null || kind is null)
            {
                continue;
            }

            var person = new PersonInfo
            {
                Name = personName,
                Type = kind.Value,
                Role = KinoTitles.LocalText(language, credit.CharacterRu, credit.CharacterEn) ?? string.Empty,
                SortOrder = credit.OrderIndex,
                ImageUrl = KinoClient.ImageUri(credit.ProfilePath)?.AbsoluteUri
            };
            if (credit.Id is > 0 and var personId)
            {
                person.SetProviderId("Tmdb", personId.ToString(CultureInfo.InvariantCulture));
            }

            result.AddPerson(person);
        }

        return result;
    }

    public async Task<IEnumerable<RemoteSearchResult>> GetSearchResults(TLookup info, CancellationToken cancellationToken)
    {
        var language = KinoClient.Language(info.MetadataLanguage);
        KinoTitle[] titles;
        if (KinoTitles.Identifiers(info.ProviderIds).Any())
        {
            var match = await KinoTitles.ById(info.ProviderIds, type, language, cancellationToken);
            titles = match is { } found ? [found.Title] : [];
        }
        else if (info.Name?.Trim() is { Length: >= 2 } query)
        {
            titles = await KinoClient.Search(query, type, info.Year, false, language, cancellationToken) ?? [];
        }
        else
        {
            return [];
        }

        var results = new List<RemoteSearchResult>();
        foreach (var title in titles)
        {
            if (title.Type != type || title.Title?.For(language) is not { } name)
            {
                continue;
            }

            var ids = KinoTitles.ProviderIds(title.Id);
            if (ids.Count == 0)
            {
                continue;
            }

            results.Add(new RemoteSearchResult
            {
                Name = name,
                ProductionYear = title.Release?.Year,
                PremiereDate = KinoTitles.Date(title.Release?.Date),
                ImageUrl = KinoTitles.Poster(title.Images),
                ProviderIds = ids,
                SearchProviderName = Name
            });
        }

        return results;
    }

    public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken) =>
        KinoClient.ImageResponse(url, cancellationToken);
}

public sealed class KinoMovieProvider(ILibraryManager libraryManager) : KinoTitleProvider<Movie, MovieInfo>("movie", libraryManager);
public sealed class KinoSeriesProvider(ILibraryManager libraryManager) : KinoTitleProvider<Series, SeriesInfo>("tv", libraryManager);
