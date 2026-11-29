using MediaBrowser.Common.Configuration;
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
    private readonly ILibraryManager _libraryManager;

    private static readonly ConcurrentDictionary<Guid, byte>
        ActiveJobs = new();


    private readonly string _introPath;

    private static readonly object AssetLock = new();

    private const string IntroResource =
        "Jellyfin.Plugin.SubtitlesOnDemand.Assets.preparing.mp4";

    public string Name => "Subtitles On Demand Preparation";

    public PreparationIntroProvider(
        ILogger<PreparationIntroProvider> logger,
        SubtitleDownloader downloader,
        IApplicationPaths applicationPaths,
        ILibraryManager libraryManager)
    {
        _logger = logger;
        _downloader = downloader;
        _libraryManager = libraryManager;

        _introPath = Path.Combine(
            applicationPaths.DataPath,
            "subtitles-on-demand-assets",
            "preparing.mp4");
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

        if (!EnsurePreparationVideo())
            return NoIntro();

        var intro = EnsureRegisteredVideo();

        if (intro == null)
            return NoIntro();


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
                        timeout.Token,
                        user);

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
                    ItemId = intro.Id
                }
            });
    }



    private Video? EnsureRegisteredVideo()
    {
        lock (AssetLock)
        {
            try
            {
                var id = _libraryManager.GetNewItemId(
                    _introPath, typeof(Video));

                if (_libraryManager.GetItemById(id) is Video existing)
                    return existing;

                var video = new Video
                {
                    Id = id,
                    Name = "Subtitles On Demand - Preparing",
                    Path = _introPath,
                    RunTimeTicks = TimeSpan.FromSeconds(10).Ticks,
                    DateCreated = DateTime.UtcNow,
                    DateModified = File.GetLastWriteTimeUtc(_introPath)
                };

                _libraryManager.CreateItem(video, null);

                var registered =
                    _libraryManager.GetItemById(id) as Video;

                if (registered != null)
                {
                    _logger.LogInformation(
                        "SOD INTRO: Standalone video registered: {Id}",
                        registered.Id);
                }

                return registered;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "SOD INTRO: Standalone registration failed.");

                return null;
            }
        }
    }

    private bool EnsurePreparationVideo()
    {
        lock (AssetLock)
        {
            string? temporaryPath = null;

            try
            {
                using var resource = typeof(PreparationIntroProvider)
                    .Assembly
                    .GetManifestResourceStream(IntroResource);

                if (resource == null)
                {
                    _logger.LogWarning(
                        "SOD INTRO: Embedded preparation video not found.");

                    return false;
                }

                using var buffer = new MemoryStream();
                resource.CopyTo(buffer);
                var content = buffer.ToArray();

                if (File.Exists(_introPath) &&
                    File.ReadAllBytes(_introPath).AsSpan()
                        .SequenceEqual(content))
                {
                    return true;
                }

                Directory.CreateDirectory(
                    Path.GetDirectoryName(_introPath)!);

                temporaryPath = _introPath + "." +
                    Guid.NewGuid().ToString("N") + ".tmp";

                File.WriteAllBytes(temporaryPath, content);
                File.Move(temporaryPath, _introPath, true);

                _logger.LogInformation(
                    "SOD INTRO: Preparation video extracted to {Path}",
                    _introPath);

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "SOD INTRO: Could not install preparation video.");

                return false;
            }
            finally
            {
                if (temporaryPath != null)
                {
                    try
                    {
                        File.Delete(temporaryPath);
                    }
                    catch
                    {
                        // Best-effort temporary file cleanup.
                    }
                }
            }
        }
    }

    private static Task<IEnumerable<IntroInfo>> NoIntro()
    {
        return Task.FromResult<IEnumerable<IntroInfo>>(
            Array.Empty<IntroInfo>());
    }
}
