using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.KinoApi;

internal sealed record Envelope<T>(T? Data);
internal sealed record Localized(string? Ru, string? En, string? Original)
{
    internal string? For(string language) => language == "ru"
        ? KinoText.First(Ru, En, Original)
        : KinoText.First(En, Ru, Original);
}

internal static class KinoText
{
    internal static string? First(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();
}

internal sealed record KinoIds(long? Tmdb, long? Kinopoisk, string? Imdb, long? Tvdb);
internal sealed record KinoRelease(int? Year, DateOnly? Date, int? RuntimeMinutes, string? AgeRating, string? Status);
internal sealed record KinoRating(float? Value);
internal sealed record KinoRatings(KinoRating? Tmdb, KinoRating? Imdb, KinoRating? Kinopoisk);
internal sealed record KinoStills(string? Url);
internal sealed record KinoImages(
    string? Poster, string? PosterOriginal, string? Backdrop, string? Cover, string? Logo,
    string[]? Posters, string[]? Backdrops, KinoImages? Kinopoisk, KinoStills[]? Stills);

internal sealed record KinoTitle(
    KinoIds? Id, string? Type, Localized? Title, Localized? Description, Localized? Tagline,
    KinoRelease? Release, string[]? Genres, string[]? Countries, KinoRatings? Ratings,
    KinoImages? Images, Localized? Trailers);

internal sealed record KinoCredit(
    long? Id,
    [property: JsonPropertyName("name_ru")] string? NameRu,
    [property: JsonPropertyName("name_en")] string? NameEn,
    [property: JsonPropertyName("profile_path")] string? ProfilePath,
    string? Profession,
    [property: JsonPropertyName("character_ru")] string? CharacterRu,
    [property: JsonPropertyName("character_en")] string? CharacterEn,
    [property: JsonPropertyName("order_index")] int? OrderIndex);

internal sealed record KinoSeason(
    [property: JsonPropertyName("season_number")] int? Number,
    [property: JsonPropertyName("name_ru")] string? NameRu,
    [property: JsonPropertyName("name_en")] string? NameEn,
    [property: JsonPropertyName("overview_ru")] string? OverviewRu,
    [property: JsonPropertyName("overview_en")] string? OverviewEn,
    [property: JsonPropertyName("air_date")] DateOnly? AirDate,
    [property: JsonPropertyName("poster_path")] string? PosterPath);

internal sealed record KinoEpisode(
    [property: JsonPropertyName("episode_number")] int? Number,
    [property: JsonPropertyName("name_ru")] string? NameRu,
    [property: JsonPropertyName("name_en")] string? NameEn,
    [property: JsonPropertyName("overview_ru")] string? OverviewRu,
    [property: JsonPropertyName("overview_en")] string? OverviewEn,
    [property: JsonPropertyName("air_date")] DateOnly? AirDate,
    int? Runtime,
    [property: JsonPropertyName("rating_tmdb")] float? RatingTmdb,
    [property: JsonPropertyName("rating_imdb")] float? RatingImdb,
    [property: JsonPropertyName("still_path")] string? StillPath);
