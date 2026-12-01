using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text;
using Jellyfin.Plugin.SubtitlesOnDemand.Synchronization;

namespace Jellyfin.Plugin.SubtitlesOnDemand;

public sealed class SubtitleSynchronizationService : IDisposable
{
    private readonly ILogger<SubtitleSynchronizationService> _logger;

    private readonly SynchronizationHistory _history;
    private readonly SubtitleFileWriter _writer;
    private readonly SpeechCache _cache;
    private readonly AudioExtractor _extractor;

    private readonly Lazy<SileroVad> _vad;

    private readonly SemaphoreSlim _lock = new(1, 1);

    public SubtitleSynchronizationService(
        IApplicationPaths applicationPaths,
        ILogger<SubtitleSynchronizationService> logger)
    {
        _logger = logger;

        string root = Path.Combine(
            applicationPaths.DataPath,
            "subtitles-on-demand-sync"
        );

        _history = new SynchronizationHistory(
            Path.Combine(root, "history")
        );

        _writer = new SubtitleFileWriter(
            Path.Combine(root, "backups"),
            _history
        );

        _cache = new SpeechCache(
            Path.Combine(root, "speech-cache")
        );

        _extractor = new AudioExtractor(
            "/usr/lib/jellyfin-ffmpeg/ffmpeg",
            "/usr/lib/jellyfin-ffmpeg/ffprobe"
        );

        _vad = new Lazy<SileroVad>(() =>
        {
            using var resource =
                typeof(SubtitleSynchronizationService)
                .Assembly.GetManifestResourceStream(
                    "Jellyfin.Plugin.SubtitlesOnDemand.Assets.silero_vad.onnx"
                );

            if (resource == null)
            {
                throw new InvalidOperationException(
                    "Embedded Silero model not found."
                );
            }

            using var buffer = new MemoryStream();
            resource.CopyTo(buffer);

            var model = new SileroVad(buffer.ToArray());

            _logger.LogInformation(
                "SOD SYNC: Silero ONNX initialized"
            );

            return model;
        });
    }

    private static string GetSource(Video video)
    {
        string path = video.Path
            ?? throw new InvalidOperationException(
                "Media path unavailable."
            );

        if (path.EndsWith(
            ".strm",
            StringComparison.OrdinalIgnoreCase))
        {
            string source = File.ReadAllText(path).Trim();

            if (!Uri.TryCreate(
                    source, UriKind.Absolute, out var uri) ||
                (uri.Scheme != "http" &&
                 uri.Scheme != "https"))
            {
                throw new NotSupportedException(
                    "Unsupported STRM media source."
                );
            }

            return source;
        }

        return path;
    }

    private static string GetMediaIdentity(
        Video video,
        string source)
    {
        var file = new FileInfo(video.Path!);

        string identity =
            $"{video.Id:N}\n" +
            $"{source}\n" +
            $"{file.Length}\n" +
            $"{file.LastWriteTimeUtc.Ticks}\n" +
            "audio-track:0";

        return Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(identity)
            )
        );
    }

    private static string[] GetSubtitlePaths(Video video)
    {
        if (string.IsNullOrWhiteSpace(video.Path))
            return Array.Empty<string>();

        string? directory = Path.GetDirectoryName(video.Path);

        if (directory == null ||
            !Directory.Exists(directory))
            return Array.Empty<string>();

        string stem = Path.GetFileNameWithoutExtension(
            video.Path
        );

        return Directory.EnumerateFiles(directory)
            .Where(path =>
                path.EndsWith(
                    ".srt",
                    StringComparison.OrdinalIgnoreCase
                ) &&
                (
                    Path.GetFileNameWithoutExtension(path)
                        .Equals(
                            stem,
                            StringComparison.OrdinalIgnoreCase
                        ) ||
                    Path.GetFileName(path).StartsWith(
                        stem + ".",
                        StringComparison.OrdinalIgnoreCase
                    )
                ) &&
                !Path.GetFileName(path)
                    .Split('.')
                    .Contains(
                        "forced",
                        StringComparer.OrdinalIgnoreCase
                    ) &&
                !Path.GetFileName(path)
                    .Split('.')
                    .Contains(
                        "AudioSynced",
                        StringComparer.OrdinalIgnoreCase
                    ) &&
                new FileInfo(path).Length <= 4 * 1024 * 1024
            )
            .ToArray();
    }

    public Dictionary<string, string> SnapshotSubtitles(Video video)
    {
        var snapshot = new Dictionary<string, string>(
            StringComparer.Ordinal
        );

        foreach (string path in GetSubtitlePaths(video))
        {
            snapshot[path] = SynchronizationHistory.Hash(
                File.ReadAllBytes(path)
            );
        }

        return snapshot;
    }

    public bool NeedsSynchronization(
        Video video,
        bool includeExistingOverride = false)
    {
        var config = Plugin.Instance?.Configuration;

        if (config == null ||
            !config.Enabled ||
            !config.EnableSynchronization ||
            !config.SavePermanently ||
            config.DryRun)
        {
            return false;
        }

        if (!config.SynchronizeExistingSubtitles &&
            !includeExistingOverride)
            return false;

        try
        {
            string identity = GetMediaIdentity(
                video, GetSource(video)
            );

            return GetSubtitlePaths(video).Any(path =>
                _history.NeedsSynchronization(
                    path,
                    identity,
                    config.SynchronizationRetryCooldownHours
                )
            );
        }
        catch
        {
            return false;
        }
    }

    public async Task ProcessAsync(
        Video video,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? previousSubtitles = null)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            var config = Plugin.Instance?.Configuration;

            if (config == null ||
                !config.Enabled ||
                !config.EnableSynchronization ||
                !config.SavePermanently ||
                config.DryRun)
                return;

            if (!NeedsSynchronization(
                    video,
                    includeExistingOverride: previousSubtitles != null))
                return;

            using var timeout =
                CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken
                );

            timeout.CancelAfter(
                TimeSpan.FromSeconds(
                    Math.Clamp(
                        config.SynchronizationTimeoutSeconds,
                        5, 120
                    )
                )
            );

            var token = timeout.Token;

            string source = GetSource(video);
            string identity = GetMediaIdentity(video, source);

            var originals = new Dictionary<string, byte[]>();
            var tracks = new List<SubtitleTrack>();

            foreach (string path in GetSubtitlePaths(video))
            {
                token.ThrowIfCancellationRequested();

                byte[] bytes = File.ReadAllBytes(path);

                if (!config.SynchronizeExistingSubtitles)
                {
                    if (previousSubtitles == null)
                        continue;

                    if (previousSubtitles.TryGetValue(
                            path, out string? previousHash) &&
                        previousHash ==
                            SynchronizationHistory.Hash(bytes))
                        continue;
                }

                if (!_history.NeedsSynchronization(
                    path,
                    identity,
                    config.SynchronizationRetryCooldownHours))
                    continue;

                try
                {
                    string text = new UTF8Encoding(false, true)
                        .GetString(bytes)
                        .TrimStart('\uFEFF');

                    if (SrtSubtitle.Parse(text).Length == 0)
                        continue;

                    originals[path] = bytes;

                    tracks.Add(
                        new SubtitleTrack(path, text)
                    );
                }
                catch (DecoderFallbackException)
                {
                    _logger.LogWarning(
                        "SOD SYNC: Unsupported subtitle encoding"
                    );
                }
            }

            if (tracks.Count == 0)
                return;

            var engine = new SynchronizationEngine(
                _extractor,
                _vad.Value,
                config.EnableSpeechCache ? _cache : null
            );

            double duration =
                (video.RunTimeTicks ?? 0) /
                (double)TimeSpan.TicksPerSecond;

            var result = await engine.SynchronizeAsync(
                source,
                tracks,
                duration,
                progress: message =>
                    _logger.LogInformation(
                        "SOD SYNC: {Message}", message
                    ),
                cancellationToken: token,
                mediaIdentity: identity
            );

            foreach (var track in result.Tracks)
            {
                token.ThrowIfCancellationRequested();

                if (GetMediaIdentity(
                        video, GetSource(video)) != identity)
                {
                    throw new InvalidOperationException(
                        "Media changed during synchronization."
                    );
                }

                var r = track.Result;

                _logger.LogInformation(
                    "SOD SYNC: {Subtitle} | Offset: {Offset:F2}s | " +
                    "Drift: {Drift:F2}s/h | Correlation: {Correlation:F3} | " +
                    "Margin: {Margin:F3} | Support: {Support}/{Samples}",
                    Path.GetFileName(track.Name),
                    r.Offset,
                    r.Drift,
                    r.Correlation,
                    r.Margin,
                    r.Support,
                    r.Samples
                );

                string status = _writer.Apply(
                    track.Name,
                    identity,
                    originals[track.Name],
                    r
                );

                _logger.LogInformation(
                    "SOD SYNC: {Status}", status
                );
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation(
                "SOD SYNC: Synchronization cancelled or timed out"
            );
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "SOD SYNC: Synchronization failed ({ErrorType})",
                ex.GetType().Name
            );
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose()
    {
        if (_vad.IsValueCreated)
            _vad.Value.Dispose();
    }
}
