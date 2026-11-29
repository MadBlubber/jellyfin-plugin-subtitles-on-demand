using MediaBrowser.Model.Globalization;
using MediaBrowser.Controller.Library;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Model.Providers;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Subtitles;
using MediaBrowser.Model.Entities;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace Jellyfin.Plugin.SubtitlesOnDemand;

public sealed class SubtitleDownloader
{
    private readonly ISubtitleManager _subtitleManager;
    private readonly ILocalizationManager _localizationManager;
    private readonly ProviderDetection _providerDetection;
    private readonly IMediaSourceManager _mediaSourceManager;
    private readonly ILogger<SubtitleDownloader> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly string _stateFile;

    public sealed class DownloadState
    {
        public string Date { get; set; } = "";
        public int Downloads { get; set; }

        public Dictionary<string, int>? ProviderDownloads
            { get; set; }


        public Dictionary<string, DateTimeOffset> Attempts
            { get; set; } = new();
    }

    public SubtitleDownloader(
        ISubtitleManager subtitleManager,
        ILocalizationManager localizationManager,
        ProviderDetection providerDetection,
        IMediaSourceManager mediaSourceManager,
        IApplicationPaths applicationPaths,
        ILogger<SubtitleDownloader> logger)
    {
        _subtitleManager = subtitleManager;
        _localizationManager = localizationManager;
        _providerDetection = providerDetection;
        _mediaSourceManager = mediaSourceManager;
        _logger = logger;

        _stateFile = Path.Combine(
            applicationPaths.DataPath,
            "subtitles-on-demand.json");
    }

    private DownloadState LoadState()
    {
        if (!File.Exists(_stateFile))
            return new DownloadState();

        return JsonSerializer.Deserialize<DownloadState>(
            File.ReadAllText(_stateFile))
            ?? throw new InvalidOperationException(
                "Invalid subtitle download history");
    }

    private static Dictionary<string, int> GetConfiguredLimits(
        PluginConfiguration config)
    {
        return new Dictionary<string, int>
        {
            ["subdl"] = Math.Max(0, config.SubDlDailyLimit),
            ["subsource"] = Math.Max(0, config.SubSourceDailyLimit),
            ["yify"] = Math.Max(0, config.YifyDailyLimit),
            ["opensubtitles"] = Math.Max(0, config.DailyDownloadLimit)
        };
    }

    private Dictionary<string, int> GetLimits(
        PluginConfiguration config)
    {
        var limits = GetConfiguredLimits(config);

        foreach (var provider in _providerDetection.GetStatuses())
        {
            if (!provider.Available)
                limits[provider.Provider] = 0;
        }

        return limits;
    }

    private DownloadState GetTodayState()
    {
        var state = LoadState();
        var today = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd");

        if (state.Date != today)
        {
            state.Date = today;
            state.Downloads = 0;
            state.ProviderDownloads = new();
        }

        // Conservatively migrate legacy usage to OpenSubtitles.
        state.ProviderDownloads ??= new Dictionary<string, int>
        {
            ["opensubtitles"] = state.Downloads
        };

        return state;
    }

    private static int ProviderUsed(
        DownloadState state, string provider)
    {
        return state.ProviderDownloads!
            .GetValueOrDefault(provider, 0);
    }

    private static string IdentifyProvider(
        RemoteSubtitleInfo candidate)
    {
        var provider = candidate.ProviderName ?? "";
        var comment = candidate.Comment ?? "";

        if (provider.Equals("Open Subtitles",
            StringComparison.OrdinalIgnoreCase))
            return "opensubtitles";

        if (!provider.Equals("subbuzz",
            StringComparison.OrdinalIgnoreCase))
            return "";

        if (comment.StartsWith("[subdl.com]",
            StringComparison.OrdinalIgnoreCase))
            return "subdl";

        if (comment.StartsWith("[subsource.net]",
            StringComparison.OrdinalIgnoreCase))
            return "subsource";

        if (comment.StartsWith("[YIFY Subtitles]",
            StringComparison.OrdinalIgnoreCase))
            return "yify";

        return "";
    }

    private static bool HasBudget(
        DownloadState state,
        Dictionary<string, int> limits)
    {
        return limits.Any(p =>
            ProviderUsed(state, p.Key) < p.Value);
    }

    public object GetDailyStatistics()
    {
        var config = Plugin.Instance?.Configuration
            ?? new PluginConfiguration();

        var state = GetTodayState();
        var configured = GetConfiguredLimits(config);

        var providers = _providerDetection.GetStatuses()
            .Select(p =>
            {
                var limit = p.Available
                    ? configured[p.Provider] : 0;

                var used = ProviderUsed(state, p.Provider);

                return new
                {
                    p.Provider,
                    p.Status,
                    p.Available,
                    ConfiguredLimit = configured[p.Provider],
                    Used = used,
                    Limit = limit,
                    Remaining = Math.Max(0, limit - used)
                };
            }).ToArray();

        return new
        {
            Date = state.Date,
            Used = providers.Where(p => p.Available)
                .Sum(p => p.Used),
            TotalUsed = providers.Sum(p => p.Used),
            Limit = providers.Sum(p => p.Limit),
            Remaining = providers.Sum(p => p.Remaining),
            Providers = providers,
            ResetUtc = DateTime.UtcNow.Date.AddDays(1)
        };
    }

    private void SaveState(DownloadState state)
    {
        File.WriteAllText(
            _stateFile + ".tmp",
            JsonSerializer.Serialize(state));

        File.Move(
            _stateFile + ".tmp",
            _stateFile,
            true);
    }

    private string NormalizeLanguage(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
            return "";

        var code = language.Trim()
            .ToLowerInvariant()
            .Replace('_', '-');

        // Preserve our existing Norwegian language grouping.
        if (code is "no" or "nor" or "nb" or "nob"
            or "nn" or "nno" or "nb-no" or "nn-no"
            or "no-no" or "norwegian")
        {
            return "nor";
        }

        // Try the complete language code first,
        // preserving supported regional variants.
        var culture = _localizationManager.FindLanguageInfo(code);

        if (culture?.ThreeLetterISOLanguageName is string iso &&
            !string.IsNullOrWhiteSpace(iso))
        {
            return iso.ToLowerInvariant();
        }

        // Fall back to the base language.
        var baseCode = code.Split('-')[0];

        culture = _localizationManager.FindLanguageInfo(baseCode);

        return culture?.ThreeLetterISOLanguageName
            ?.ToLowerInvariant() ?? baseCode;
    }

    private HashSet<string> GetExistingSubtitleLanguages(
        Video video,
        PluginConfiguration config)
    {
        var streams = video.GetMediaStreams().ToArray();

        _logger.LogInformation(
            "SOD STREAMS: {Name}, {Count} known media streams",
            video.Name,
            streams.Length);

        foreach (var stream in streams.Where(
            s => s.Type == MediaStreamType.Subtitle))
        {
            _logger.LogInformation(
                "SOD STREAMS: {Name} | Language={Language} | Normalized={Normalized} | External={External} | Forced={Forced}",
                video.Name,
                stream.Language,
                NormalizeLanguage(stream.Language),
                stream.IsExternal,
                stream.IsForced);
        }

        var existing = streams
            .Where(s =>
                s.Type == MediaStreamType.Subtitle &&
                !s.IsForced &&
                (config.CheckEmbeddedSubtitles || s.IsExternal))
            .Select(s => NormalizeLanguage(s.Language))
            .ToHashSet();

        try
        {
            var directory = Path.GetDirectoryName(video.Path);
            var basename = Path.GetFileNameWithoutExtension(video.Path);

            if (string.IsNullOrWhiteSpace(directory) ||
                string.IsNullOrWhiteSpace(basename) ||
                !Directory.Exists(directory))
                return existing;

            var extensions = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase)
            {
                ".srt", ".ass", ".ssa", ".vtt"
            };

            var languages = config.PreferredLanguages
                .Select(NormalizeLanguage)
                .ToHashSet();

            foreach (var file in Directory.EnumerateFiles(directory))
            {
                if (!extensions.Contains(Path.GetExtension(file)))
                    continue;

                var name = Path.GetFileNameWithoutExtension(file);
                var prefix = basename + ".";

                if (!name.StartsWith(
                    prefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                var tags = name.Substring(prefix.Length)
                    .Split('.', StringSplitOptions.RemoveEmptyEntries);

                if (tags.Any(t => t.Equals(
                    "forced", StringComparison.OrdinalIgnoreCase)))
                    continue;

                foreach (var tag in tags)
                {
                    var language = NormalizeLanguage(tag);

                    if (languages.Contains(language))
                        existing.Add(language);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "SOD: Could not inspect local subtitles for {Name}",
                video.Name);
        }

        return existing;
    }

    public bool NeedsPreparation(Video video)
    {
        var config = Plugin.Instance?.Configuration;

        if (config == null ||
            !config.Enabled ||
            config.DryRun ||
            !config.SavePermanently)
            return false;

        var now = DateTimeOffset.UtcNow;
        var state = GetTodayState();

        if (!HasBudget(state, GetLimits(config)))
            return false;

        var existing = GetExistingSubtitleLanguages(video, config);

        var languages = config.PreferredLanguages
            .Select(NormalizeLanguage)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Distinct()
            .ToArray();

        if (!config.DownloadMissingLanguagesIndependently &&
            languages.Any(existing.Contains))
            return false;

        var audio = video.GetMediaStreams()
            .Where(s => s.Type == MediaStreamType.Audio)
            .Select(s => NormalizeLanguage(s.Language))
            .ToHashSet();

        foreach (var language in languages)
        {
            if (existing.Contains(language))
                continue;

            if (config.SkipMatchingAudioLanguage &&
                audio.Contains(language))
                continue;

            var key = $"{video.Id:N}:{language}";

            if (state.Attempts.TryGetValue(key, out var previous) &&
                previous > now.AddHours(-config.RetryCooldownHours))
                continue;

            return true;
        }

        return false;
    }

    public async Task ProcessAsync(
        Video video,
        CancellationToken cancellationToken,
        User? user = null)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            var config = Plugin.Instance?.Configuration;

            if (config == null || !config.Enabled)
                return;

            var state = GetTodayState();
            var now = DateTimeOffset.UtcNow;
            var limits = GetLimits(config);

            foreach (var key in state.Attempts
                .Where(x => x.Value < now.AddDays(-7))
                .Select(x => x.Key).ToArray())
            {
                state.Attempts.Remove(key);
            }

            var streams = video.GetMediaStreams().ToArray();

            var existing =
                GetExistingSubtitleLanguages(video, config);

            var languages = config.PreferredLanguages
                .Select(NormalizeLanguage)
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Distinct()
                .ToArray();

            if (languages.All(existing.Contains))
                return;

            if (!config.DownloadMissingLanguagesIndependently &&
                languages.Any(existing.Contains))
                return;

            // Only probe before playback, when necessary.
            if ((config.CheckEmbeddedSubtitles ||
                 config.SkipMatchingAudioLanguage) &&
                !config.DryRun &&
                config.SavePermanently &&
                HasBudget(state, limits) &&
                !streams.Any(s => s.Type == MediaStreamType.Video))
            {
                if (user == null)
                {
                    _logger.LogInformation(
                        "SOD PROBE: Media information unavailable for {Name}; deferring download.",
                        video.Name);

                    return;
                }

                var stopwatch = System.Diagnostics.Stopwatch.StartNew();

                try
                {
                    using var probeTimeout =
                        CancellationTokenSource.CreateLinkedTokenSource(
                            cancellationToken);

                    probeTimeout.CancelAfter(TimeSpan.FromSeconds(10));

                    _logger.LogInformation(
                        "SOD PROBE: Starting media probe for {Name}",
                        video.Name);

                    var sources =
                        await _mediaSourceManager.GetPlaybackMediaSources(
                            video,
                            user,
                            true,
                            false,
                            probeTimeout.Token);

                    var source = sources.FirstOrDefault(
                        s => s.Id == video.Id.ToString("N") ||
                             s.Id == video.Id.ToString());

                    if (source == null && sources.Count == 1)
                        source = sources[0];

                    if (source == null)
                    {
                        _logger.LogWarning(
                            "SOD PROBE: Could not identify media source for {Name}",
                            video.Name);

                        return;
                    }

                    streams = source.MediaStreams.ToArray();

                    _logger.LogInformation(
                        "SOD PROBE: Found {Count} streams in {Elapsed} ms for {Name}",
                        streams.Length,
                        stopwatch.ElapsedMilliseconds,
                        video.Name);

                    if (!streams.Any(s => s.Type == MediaStreamType.Video))
                    {
                        _logger.LogWarning(
                            "SOD PROBE: Incomplete media information for {Name}",
                            video.Name);

                        return;
                    }

                    foreach (var stream in streams.Where(s =>
                        s.Type == MediaStreamType.Subtitle &&
                        !s.IsForced &&
                        (config.CheckEmbeddedSubtitles || s.IsExternal)))
                    {
                        var language = NormalizeLanguage(stream.Language);

                        existing.Add(language);

                        _logger.LogInformation(
                            "SOD PROBE: Existing subtitle {Language}, External={External}",
                            language,
                            stream.IsExternal);
                    }
                }
                catch (Exception ex)
                    when (!cancellationToken.IsCancellationRequested)
                {
                    _logger.LogWarning(
                        ex,
                        "SOD PROBE: Probe failed or timed out for {Name}; deferring download.",
                        video.Name);

                    return;
                }
            }

            var audio = streams
                .Where(s => s.Type == MediaStreamType.Audio)
                .Select(s => NormalizeLanguage(s.Language))
                .ToHashSet();

            if (!config.DownloadMissingLanguagesIndependently &&
                languages.Any(existing.Contains))
                return;

            foreach (var language in languages)
            {
                if (existing.Contains(language))
                {
                    _logger.LogInformation(
                        "SOD: {Name} already has {Language} subtitles",
                        video.Name, language);

                    continue;
                }

                if (config.SkipMatchingAudioLanguage &&
                    audio.Contains(language))
                    continue;

                _logger.LogInformation(
                    "SOD: {Name} is missing {Language} subtitles",
                    video.Name, language);

                if (config.DryRun)
                {
                    _logger.LogInformation(
                        "SOD: DRY RUN - would search for {Language} " +
                        "subtitles for {Name}",
                        language, video.Name);

                    continue;
                }

                if (!config.SavePermanently)
                    continue;

                if (!HasBudget(state, limits))
                {
                    _logger.LogInformation(
                        "SOD: All local provider budgets exhausted");

                    break;
                }

                var attemptKey = $"{video.Id:N}:{language}";

                if (state.Attempts.TryGetValue(
                    attemptKey, out var previousAttempt) &&
                    previousAttempt >
                        now.AddHours(-config.RetryCooldownHours))
                {
                    continue;
                }

                state.Attempts[attemptKey] = now;
                SaveState(state);

                try
                {
                    var results =
                        await _subtitleManager.SearchSubtitles(
                            video,
                            language,
                            config.RequirePerfectMatch,
                            false,
                            cancellationToken);

                    foreach (var candidate in results)
                    {
                        _logger.LogInformation(
                            "SOD CANDIDATE: Provider={Provider} | " +
                            "Name={Name} | Comment={Comment} | " +
                            "FPS={FPS} | HashMatch={HashMatch} | " +
                            "Downloads={Downloads} | Rating={Rating} | " +
                            "AI={AI} | Machine={Machine} | " +
                            "Forced={Forced} | SDH={SDH}",
                            candidate.ProviderName,
                            candidate.Name,
                            candidate.Comment,
                            candidate.FrameRate,
                            candidate.IsHashMatch,
                            candidate.DownloadCount,
                            candidate.CommunityRating,
                            candidate.AiTranslated,
                            candidate.MachineTranslated,
                            candidate.Forced,
                            candidate.HearingImpaired);
                    }

                    foreach (var candidate in results)
                    {
                        var reportedLanguage = NormalizeLanguage(
                            candidate.ThreeLetterISOLanguageName);

                        if (reportedLanguage != language)
                        {
                            _logger.LogWarning(
                                "SOD: Rejecting subtitle {Name} from {Provider}: requested {Requested}, reported {Reported}",
                                candidate.Name,
                                candidate.ProviderName,
                                language,
                                reportedLanguage);
                        }
                    }

                    var candidates = results
                        .Where(c =>
                            NormalizeLanguage(
                                c.ThreeLetterISOLanguageName) == language)
                        .Where(c =>
                            !string.IsNullOrWhiteSpace(c.Id) &&
                            c.Forced != true)
                        .Select(c => new
                        {
                            Subtitle = c,
                            Provider = IdentifyProvider(c)
                        })
                        .Where(c => limits.ContainsKey(c.Provider))
                        .OrderByDescending(c =>
                            c.Subtitle.IsHashMatch == true)
                        .ThenBy(c =>
                            c.Subtitle.MachineTranslated == true ||
                            c.Subtitle.AiTranslated == true)
                        .ThenBy(c => c.Provider switch
                        {
                            "subdl" => 0,
                            "subsource" => 1,
                            "yify" => 2,
                            "opensubtitles" => 3,
                            _ => 99
                        })
                        .ThenBy(c =>
                            c.Subtitle.HearingImpaired == true)
                        .ThenByDescending(c =>
                            c.Subtitle.DownloadCount)
                        .GroupBy(c => c.Provider)
                        .Select(g => g.First())
                        .ToArray();

                    var downloaded = false;

                    foreach (var candidate in candidates)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        var provider = candidate.Provider;

                        if (ProviderUsed(state, provider) >=
                            limits[provider])
                        {
                            _logger.LogInformation(
                                "SOD: Skipping exhausted provider {Provider}",
                                provider);
                            continue;
                        }

                        _logger.LogInformation(
                            "SOD SELECTED: {Provider} | {Name} | {Language}",
                            provider,
                            candidate.Subtitle.Name,
                            language);

                        // Reserve quota before attempting download.
                        state.ProviderDownloads![provider] =
                            ProviderUsed(state, provider) + 1;

                        state.Downloads++;
                        SaveState(state);

                        try
                        {
                            await _subtitleManager.DownloadSubtitles(
                                video,
                                candidate.Subtitle.Id,
                                cancellationToken);

                            downloaded = true;

                            _logger.LogInformation(
                                "SOD: Download completed for {Name}, " +
                                "{Language}, provider {Provider}, " +
                                "usage {Used}/{Limit}",
                                video.Name,
                                language,
                                provider,
                                ProviderUsed(state, provider),
                                limits[provider]);

                            break;
                        }
                        catch (Exception ex)
                            when (ex is not OperationCanceledException)
                        {
                            _logger.LogWarning(
                                ex,
                                "SOD: Provider {Provider} failed. " +
                                "Trying next eligible provider.",
                                provider);
                        }
                    }

                    if (!downloaded)
                    {
                        _logger.LogInformation(
                            "SOD: No eligible {Language} subtitles " +
                            "downloaded for {Name}",
                            language,
                            video.Name);
                    }
                }
                catch (Exception ex)
                    when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex,
                        "SOD: Subtitle download failed for {Name}",
                        video.Name);
                }
            }
        }
        finally
        {
            _lock.Release();
        }
    }
}
