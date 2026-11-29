using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SubtitlesOnDemand;

public sealed class PlaybackMonitor : IHostedService
{
    private readonly ISessionManager _sessionManager;
    private readonly SubtitleDownloader _downloader;
    private readonly ILogger<PlaybackMonitor> _logger;

    public PlaybackMonitor(
        ISessionManager sessionManager,
        ILogger<PlaybackMonitor> logger,
        SubtitleDownloader downloader)
    {
        _sessionManager = sessionManager;
        _logger = logger;
        _downloader = downloader;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _sessionManager.PlaybackStart += OnPlaybackStart;

        _logger.LogInformation(
            "Subtitles On Demand: Playback monitor started");

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _sessionManager.PlaybackStart -= OnPlaybackStart;

        _logger.LogInformation(
            "Subtitles On Demand: Playback monitor stopped");

        return Task.CompletedTask;
    }

    private async void OnPlaybackStart(
        object? sender,
        PlaybackProgressEventArgs e)
    {
        try
        {
            var config = Plugin.Instance?.Configuration;

            if (config == null || !config.Enabled)
                return;

            var item = e.Item;

            if (item == null)
                return;

            if (item is Movie && !config.EnableMovies)
                return;

            if (item is Episode && !config.EnableSeries)
                return;

            if (item is not Movie && item is not Episode)
                return;

            _logger.LogInformation(
                "Subtitles On Demand: Playback detected: {Name}, " +
                "ID: {Id}, Languages: {Languages}, DryRun: {DryRun}",
                item.Name,
                item.Id,
                string.Join(", ", config.PreferredLanguages),
                config.DryRun);

            if (item is Video video)
            {
                using var timeout = new CancellationTokenSource(
                    TimeSpan.FromMinutes(2));
                await Task.Run(() => _downloader.ProcessAsync(
                    video, timeout.Token));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Subtitles On Demand: Playback event failed");
        }
    }
}
