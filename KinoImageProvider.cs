using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;

namespace Jellyfin.Plugin.KinoApi;

public sealed class KinoImageProvider : IRemoteImageProvider
{
    public string Name => Plugin.ProviderName;

    public bool Supports(BaseItem item) => item is Movie or Series or Season or Episode;

    public IEnumerable<ImageType> GetSupportedImages(BaseItem item) => item is Movie or Series
        ? [ImageType.Primary, ImageType.Backdrop, ImageType.Logo, ImageType.Thumb]
        : [ImageType.Primary];

    public async Task<IEnumerable<RemoteImageInfo>> GetImages(BaseItem item, CancellationToken cancellationToken)
    {
        var results = new List<RemoteImageInfo>();
        if (item is Movie or Series)
        {
            var type = item is Movie ? "movie" : "tv";
            var language = KinoClient.Language(item.GetPreferredMetadataLanguage());
            var match = await KinoTitles.ById(item.ProviderIds, type, language, cancellationToken);
            if (match?.Title.Images is not { } images)
            {
                return results;
            }

            var localizedPoster = images.Kinopoisk?.Poster;
            var preferredPosters = language == "ru"
                ? new[] { localizedPoster, images.PosterOriginal, images.Poster }
                : new[] { images.PosterOriginal, images.Poster, localizedPoster };
            Add(results, ImageType.Primary, preferredPosters.Concat(images.Posters ?? []));
            Add(results, ImageType.Backdrop, new[] { images.Backdrop }.Concat(images.Backdrops ?? []));
            Add(results, ImageType.Logo, [images.Logo, images.Kinopoisk?.Logo]);
            Add(results, ImageType.Thumb, [images.Cover, images.Kinopoisk?.Cover]);
            return results;
        }

        if (item is Season { Series: { } series, IndexNumber: >= 0 and var seasonNumber })
        {
            foreach (var id in KinoTitles.Identifiers(series.ProviderIds))
            {
                var season = await KinoClient.Season(id, seasonNumber, cancellationToken);
                Add(results, ImageType.Primary, [season?.PosterPath]);
                if (season is not null)
                {
                    break;
                }
            }
        }
        else if (item is Episode { Series: { } parent, ParentIndexNumber: > 0 and var seasonIndex, IndexNumber: > 0 and var episodeIndex })
        {
            foreach (var id in KinoTitles.Identifiers(parent.ProviderIds))
            {
                var episode = await KinoClient.Episode(id, seasonIndex, episodeIndex, cancellationToken);
                Add(results, ImageType.Primary, [episode?.StillPath]);
                if (episode is not null)
                {
                    break;
                }
            }
        }

        return results;
    }

    public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken) =>
        KinoClient.ImageResponse(url, cancellationToken);

    private static void Add(List<RemoteImageInfo> results, ImageType type, IEnumerable<string?> urls)
    {
        foreach (var address in urls)
        {
            var url = KinoClient.ImageUri(address)?.AbsoluteUri;
            if (url is not null && !results.Any(image => image.Type == type && image.Url == url))
            {
                results.Add(new RemoteImageInfo { ProviderName = Plugin.ProviderName, Type = type, Url = url });
            }
        }
    }
}
