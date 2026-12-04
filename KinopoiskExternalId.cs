using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;

namespace Jellyfin.Plugin.KinoApi;

public sealed class KinopoiskExternalId : IExternalId
{
    public string ProviderName => "Кинопоиск";
    public string Key => "Kinopoisk";
    public ExternalIdMediaType? Type => null;
    public string UrlFormatString => "https://www.kinopoisk.ru/film/{0}/";
    public bool Supports(IHasProviderIds item) => item is Movie or Series;
}
