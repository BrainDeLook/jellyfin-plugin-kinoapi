using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.KinoApi;

public sealed class KinoConfiguration : BasePluginConfiguration
{
    public string ApiKey { get; set; } = string.Empty;
}

public sealed class Plugin : BasePlugin<KinoConfiguration>, IHasWebPages
{
    public const string ProviderName = "KinoAPI";
    public static readonly Guid PluginId = new("dfbd3df8-2024-4ca9-9d06-16854a90ee2a");

    public Plugin(IApplicationPaths paths, IXmlSerializer serializer) : base(paths, serializer)
    {
        Instance = this;
    }

    internal static Plugin? Instance { get; private set; }
    public override string Name => ProviderName;
    public override Guid Id => PluginId;
    public override string Description => "Movie, series, season and episode metadata from KinoAPI.";

    public IEnumerable<PluginPageInfo> GetPages() =>
        [new() { Name = ProviderName, EmbeddedResourcePath = "Jellyfin.Plugin.KinoApi.config.html" }];
}
