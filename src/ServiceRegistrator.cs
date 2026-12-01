using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SubtitlesOnDemand;

public sealed class ServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(
        IServiceCollection serviceCollection,
        IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<ProviderDetection>();
        serviceCollection.AddSingleton<SubtitleDownloader>();
        serviceCollection.AddSingleton<SubtitleSynchronizationService>();
        serviceCollection.AddSingleton<SubtitlePreparationService>();
        serviceCollection.AddHostedService<PlaybackMonitor>();
    }
}
