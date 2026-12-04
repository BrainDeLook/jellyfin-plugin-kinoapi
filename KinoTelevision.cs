using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Providers;

namespace Jellyfin.Plugin.KinoApi;

public abstract class KinoTelevisionProvider<TItem, TLookup> : IRemoteMetadataProvider<TItem, TLookup>
    where TItem : BaseItem, IHasLookupInfo<TLookup>
    where TLookup : ItemLookupInfo, new()
{
    public string Name => Plugin.ProviderName;

    public abstract Task<MetadataResult<TItem>> GetMetadata(TLookup info, CancellationToken cancellationToken);

    public Task<IEnumerable<RemoteSearchResult>> GetSearchResults(TLookup info, CancellationToken cancellationToken) =>
        Task.FromResult<IEnumerable<RemoteSearchResult>>([]);

    public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken) =>
        KinoClient.ImageResponse(url, cancellationToken);
}

public sealed class KinoSeasonProvider : KinoTelevisionProvider<Season, SeasonInfo>
{
    public override async Task<MetadataResult<Season>> GetMetadata(SeasonInfo info, CancellationToken cancellationToken)
    {
        var result = new MetadataResult<Season>();
        if (info.IndexNumber is not >= 0)
        {
            return result;
        }

        foreach (var id in KinoTitles.Identifiers(info.SeriesProviderIds))
        {
            var season = await KinoClient.Season(id, info.IndexNumber.Value, cancellationToken);
            if (season is null)
            {
                continue;
            }

            var language = KinoClient.Language(info.MetadataLanguage);
            result.Item = new Season
            {
                Name = KinoTitles.LocalText(language, season.NameRu, season.NameEn) ?? info.Name,
                Overview = KinoTitles.LocalText(language, season.OverviewRu, season.OverviewEn),
                PremiereDate = KinoTitles.Date(season.AirDate),
                ProductionYear = season.AirDate?.Year,
                IndexNumber = info.IndexNumber
            };
            result.HasMetadata = true;
            result.ResultLanguage = language;
            break;
        }

        return result;
    }
}

public sealed class KinoEpisodeProvider : KinoTelevisionProvider<Episode, EpisodeInfo>
{
    public override async Task<MetadataResult<Episode>> GetMetadata(EpisodeInfo info, CancellationToken cancellationToken)
    {
        var result = new MetadataResult<Episode>();
        if (info.ParentIndexNumber is not > 0 || info.IndexNumber is not > 0)
        {
            return result;
        }

        foreach (var id in KinoTitles.Identifiers(info.SeriesProviderIds))
        {
            var episode = await KinoClient.Episode(id, info.ParentIndexNumber.Value, info.IndexNumber.Value, cancellationToken);
            if (episode is null)
            {
                continue;
            }

            var language = KinoClient.Language(info.MetadataLanguage);
            result.Item = new Episode
            {
                Name = KinoTitles.LocalText(language, episode.NameRu, episode.NameEn) ?? info.Name,
                Overview = KinoTitles.LocalText(language, episode.OverviewRu, episode.OverviewEn),
                PremiereDate = KinoTitles.Date(episode.AirDate),
                ProductionYear = episode.AirDate?.Year,
                IndexNumber = info.IndexNumber,
                ParentIndexNumber = info.ParentIndexNumber,
                IndexNumberEnd = info.IndexNumberEnd,
                CommunityRating = episode.RatingTmdb ?? episode.RatingImdb
            };
            if (episode.Runtime is > 0 and var runtime)
            {
                result.Item.RunTimeTicks = TimeSpan.FromMinutes(runtime).Ticks;
            }

            result.HasMetadata = true;
            result.ResultLanguage = language;
            break;
        }

        return result;
    }
}
