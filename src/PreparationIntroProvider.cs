using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using Jellyfin.Database.Implementations.Entities;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace Jellyfin.Plugin.SubtitlesOnDemand;

public sealed class PreparationIntroProvider : IIntroProvider
{
    private readonly ILogger<PreparationIntroProvider> _logger;
    private readonly SubtitleDownloader _downloader;

    private static readonly ConcurrentDictionary<Guid, byte>
        ActiveJobs = new();


    private const string IntroPath =
        "/config/data/sod-intros/preparing.mp4";

    public string Name => "Subtitles On Demand Preparation";

    public PreparationIntroProvider(
        ILogger<PreparationIntroProvider> logger,
        SubtitleDownloader downloader)
    {
        _logger = logger;
        _downloader = downloader;
    }

    public Task<IEnumerable<IntroInfo>> GetIntros(
        BaseItem item,
        User user)
    {
        _logger.LogInformation(
            "SOD INTRO: Requested intros for {Name}, ID: {Id}",
            item.Name,
            item.Id);

        var config = Plugin.Instance?.Configuration;

        if (config == null ||
            !config.Enabled ||
            !config.EnableMovies ||
            !config.EnablePreparationVideo ||
            config.DryRun)
        {
            return NoIntro();
        }

        if (item is not Movie video)
            return NoIntro();

        if (config.RestrictPreparationToTestMovie &&
            !string.Equals(
                item.Name,
                config.PreparationTestMovie?.Trim(),
                StringComparison.OrdinalIgnoreCase))
        {
            return NoIntro();
        }

        try
        {
            if (!ActiveJobs.ContainsKey(video.Id) &&
                !_downloader.NeedsPreparation(video))
            {
                _logger.LogInformation(
                    "SOD INTRO: No preparation needed for {Name}",
                    video.Name);

                return NoIntro();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "SOD INTRO: Preparation check failed for {Name}",
                video.Name);

            return NoIntro();
        }

        if (!File.Exists(IntroPath))
        {
            _logger.LogWarning(
                "SOD INTRO: Preparation video not found.");

            return NoIntro();
        }

        if (ActiveJobs.TryAdd(video.Id, 0))
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    using var timeout =
                        new CancellationTokenSource(
                            TimeSpan.FromMinutes(2));

                    _logger.LogInformation(
                        "SOD INTRO: Starting subtitle preparation for {Name}",
                        video.Name);

                    await _downloader.ProcessAsync(
                        video,
                        timeout.Token);

                    _logger.LogInformation(
                        "SOD INTRO: Subtitle preparation completed for {Name}",
                        video.Name);
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "SOD INTRO: Subtitle preparation failed for {Name}",
                        video.Name);
                }
                finally
                {
                    ActiveJobs.TryRemove(video.Id, out _);
                }
            });
        }
        else
        {
            _logger.LogInformation(
                "SOD INTRO: Preparation already running for {Name}",
                video.Name);
        }

        _logger.LogInformation(
            "SOD INTRO: Returning preparation video for {Name}",
            item.Name);

        return Task.FromResult<IEnumerable<IntroInfo>>(
            new[]
            {
                new IntroInfo
                {
                    Path = IntroPath
                }
            });
    }

    private static Task<IEnumerable<IntroInfo>> NoIntro()
    {
        return Task.FromResult<IEnumerable<IntroInfo>>(
            Array.Empty<IntroInfo>());
    }
}
