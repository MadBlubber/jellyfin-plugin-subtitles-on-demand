using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.SubtitlesOnDemand;

public class Plugin :
    BasePlugin<PluginConfiguration>, IHasWebPages
{
    public static Plugin? Instance { get; private set; }

    public override string Name => "Subtitles On Demand";

    public override string Description =>
        "Automatically downloads missing preferred subtitles on playback.";

    public override Guid Id =>
        Guid.Parse("a315ec72-8e90-4b89-a51f-65eb09f3e237");

    public Plugin(
        IApplicationPaths applicationPaths,
        IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    public IEnumerable<PluginPageInfo> GetPages()
    {
        return new[]
        {
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath =
                    "Jellyfin.Plugin.SubtitlesOnDemand.Configuration.configPage.html"
            }
        };
    }
}
