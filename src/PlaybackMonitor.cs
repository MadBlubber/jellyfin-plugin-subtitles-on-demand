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
    private readonly SubtitlePreparationService _preparation;
    private readonly ILogger<PlaybackMonitor> _logger;

    public PlaybackMonitor(
        ISessionManager sessionManager,
        ILogger<PlaybackMonitor> logger,
        SubtitlePreparationService preparation)
    {
        _sessionManager = sessionManager;
        _logger = logger;
        _preparation = preparation;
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
            // Automatically advance our preparation videos
            // when subtitle preparation has finished.
            if ((e.Item?.Name ==
                    "Subtitles On Demand - Synchronizing" ||
                 e.Item?.Name ==
                    "Subtitles On Demand - Preparing") &&
                e.Session != null)
            {
                var session = e.Session;
                var introId = e.Item.Id;
                var playSessionId = e.PlaySessionId;

                if (!session.SupportsRemoteControl)
                {
                    _logger.LogInformation(
                        "SOD ADVANCE: Remote control unavailable; " +
                        "using normal intro duration"
                    );

                    return;
                }

                _logger.LogInformation(
                    "SOD ADVANCE: Waiting for preparation completion"
                );

                var deadline = DateTime.UtcNow.AddSeconds(38);

                // Allow the playback session to initialize.
                await Task.Delay(500);

                while (PreparationIntroProvider.IsPreparationRunning)
                {
                    if (DateTime.UtcNow >= deadline ||
                        session.NowPlayingItem?.Id != introId)
                        return;

                    await Task.Delay(250);
                }

                if (session.SupportsRemoteControl &&
                    session.NowPlayingItem?.Id == introId &&
                    DateTime.UtcNow < deadline)
                {
                    _logger.LogInformation(
                        "SOD ADVANCE: Preparation finished; " +
                        "sending NextTrack"
                    );

                    await _sessionManager.SendPlaystateCommand(
                        session.Id,
                        session.Id,
                        new MediaBrowser.Model.Session.PlaystateRequest
                        {
                            Command = MediaBrowser.Model.Session
                                .PlaystateCommand.NextTrack
                        },
                        CancellationToken.None
                    );
                }

                return;
            }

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
                // Stop outstanding preparation before
                // allowing further background work.
                _preparation.CancelPreparation(video.Id);

                using var timeout = new CancellationTokenSource(
                    TimeSpan.FromMinutes(2));
                await Task.Run(() => _preparation.ProcessAsync(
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
