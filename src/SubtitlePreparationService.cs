using System.Collections.Concurrent;
using MediaBrowser.Controller.Entities;
using Jellyfin.Database.Implementations.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SubtitlesOnDemand;

public sealed class SubtitlePreparationService
{
    private readonly SubtitleDownloader _downloader;
    private readonly SubtitleSynchronizationService _synchronizer;
    private readonly ILogger<SubtitlePreparationService> _logger;

    private sealed record PreparationJob(
        CancellationTokenSource Cancellation,
        bool BeforePlayback
    );

    private readonly ConcurrentDictionary<Guid, PreparationJob>
        _activeJobs = new();

    public SubtitlePreparationService(
        SubtitleDownloader downloader,
        SubtitleSynchronizationService synchronizer,
        ILogger<SubtitlePreparationService> logger)
    {
        _downloader = downloader;
        _synchronizer = synchronizer;
        _logger = logger;
    }

    public bool NeedsPreparation(Video video)
    {
        if (_activeJobs.ContainsKey(video.Id))
            return true;

        return _downloader.NeedsPreparation(video)
            || _synchronizer.NeedsSynchronization(video);
    }

    public void CancelPreparation(Guid videoId)
    {
        if (!_activeJobs.TryGetValue(videoId, out var job))
            return;

        if (!job.BeforePlayback)
            return;

        try
        {
            job.Cancellation.Cancel();

            _logger.LogInformation(
                "SOD PREP: Cancellation requested because " +
                "actual playback has started for {Id}",
                videoId
            );
        }
        catch (ObjectDisposedException)
        {
            // Preparation already completed.
        }
    }

    public async Task ProcessAsync(
        Video video,
        CancellationToken cancellationToken,
        User? user = null,
        bool beforePlayback = false)
    {
        using var cancellation =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken
            );

        var job = new PreparationJob(
            cancellation,
            beforePlayback
        );

        if (!_activeJobs.TryAdd(video.Id, job))
            return;

        var token = cancellation.Token;

        try
        {
            Dictionary<string, string>? previousSubtitles = null;

            var config = Plugin.Instance?.Configuration;

            if (beforePlayback &&
                config?.EnableSynchronization == true &&
                !config.SynchronizeExistingSubtitles)
            {
                try
                {
                    previousSubtitles =
                        _synchronizer.SnapshotSubtitles(video);
                }
                catch
                {
                    _logger.LogWarning(
                        "SOD PREP: Could not snapshot existing subtitles"
                    );
                }
            }

            await _downloader.ProcessAsync(
                video,
                token,
                user
            );

            token.ThrowIfCancellationRequested();

            if (beforePlayback)
            {
                await _synchronizer.ProcessAsync(
                    video,
                    token,
                    previousSubtitles
                );
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation(
                "SOD PREP: Preparation cancelled for {Name}",
                video.Name
            );
        }
        finally
        {
            _activeJobs.TryRemove(video.Id, out _);
        }
    }
}
