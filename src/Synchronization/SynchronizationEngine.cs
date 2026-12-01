namespace Jellyfin.Plugin.SubtitlesOnDemand.Synchronization;

public sealed record SubtitleTrack(
    string Name,
    string Text
);

public sealed record TrackAlignment(
    string Name,
    AlignmentResult Result
);

public sealed record SynchronizationResult(
    double Duration,
    int[] Positions,
    SpeechSample[] Samples,
    TrackAlignment[] Tracks
);

public sealed class SynchronizationEngine
{
    private readonly AudioExtractor _extractor;
    private readonly SileroVad _vad;
    private readonly SpeechCache? _cache;

    private readonly SemaphoreSlim _jobLock = new(1, 1);

    public SynchronizationEngine(
        AudioExtractor extractor,
        SileroVad vad,
        SpeechCache? cache = null)
    {
        _extractor = extractor;
        _vad = vad;
        _cache = cache;
    }

    public async Task<SynchronizationResult> SynchronizeAsync(
        string source,
        IReadOnlyList<SubtitleTrack> tracks,
        double duration = 0,
        Action<string>? progress = null,
        CancellationToken cancellationToken = default,
        string? mediaIdentity = null)
    {
        await _jobLock.WaitAsync(cancellationToken);

        try
        {
            return await RunAsync(
                source,
                tracks,
                duration,
                progress,
                cancellationToken,
                mediaIdentity
            );
        }
        finally
        {
            _jobLock.Release();
        }
    }

    private async Task<SynchronizationResult> RunAsync(
        string source,
        IReadOnlyList<SubtitleTrack> tracks,
        double duration,
        Action<string>? progress,
        CancellationToken token,
        string? mediaIdentity)
    {
        if (tracks.Count == 0)
        {
            throw new ArgumentException(
                "No subtitle tracks supplied."
            );
        }

        var parsed = tracks.Select(t => (
            Track: t,
            Cues: SrtSubtitle.Parse(t.Text)
        )).Where(t => t.Cues.Length > 0).ToArray();

        if (parsed.Length == 0)
        {
            throw new InvalidOperationException(
                "No usable subtitle dialogue."
            );
        }

        if (!double.IsFinite(duration) || duration <= 0)
        {
            progress?.Invoke("Probing media duration");

            duration = await _extractor.ProbeDurationAsync(
                source, token
            );
        }

        progress?.Invoke(
            $"Media duration: {duration:F2}s"
        );

        int[] positions = AudioSampleSelector.Select(
            parsed.Select(t => t.Cues).ToArray(),
            duration,
            token
        );


        if (_cache != null && mediaIdentity != null)
        {
            var cachedPositions = _cache
                .GetAvailablePositions(mediaIdentity)
                .Where(p => p + 60 <= duration)
                .ToArray();

            var prioritized = new List<int>();

            // Prefer a cached sample from each third.
            for (int region = 0; region < 3; region++)
            {
                double low = duration * region / 3;
                double high = duration * (region + 1) / 3;

                var candidates = cachedPositions
                    .Where(p => p >= low && p < high)
                    .OrderBy(p => Math.Abs(
                        p - positions[region]))
                    .ToArray();

                prioritized.Add(
                    candidates.Length > 0
                        ? candidates[0]
                        : positions[region]
                );
            }

            // Prefer additional cached samples.
            foreach (int position in cachedPositions
                .Concat(positions))
            {
                if (prioritized.Count >=
                    AudioSampleSelector.MaximumSamples)
                    break;

                if (prioritized.All(p =>
                    Math.Abs(p - position) >= 180))
                {
                    prioritized.Add(position);
                }
            }

            positions = prioritized.ToArray();

            progress?.Invoke(
                $"Available cached samples: " +
                $"{cachedPositions.Length}"
            );
        }

        progress?.Invoke(
            $"Selected positions: " +
            string.Join(", ", positions)
        );

        var samples = new List<SpeechSample>();

        TrackAlignment[] results =
            Array.Empty<TrackAlignment>();

        Task<SpeechSample>? pending = null;

        try
        {
            for (int i = 0; i < positions.Length; i++)
            {
                token.ThrowIfCancellationRequested();

                int position = positions[i];

                var timer = System.Diagnostics.Stopwatch
                    .StartNew();

                progress?.Invoke(
                    $"Extracting audio at {position}s"
                );

                var cached = mediaIdentity != null
                    ? _cache?.Load(mediaIdentity, position)
                    : null;

                if (cached != null)
                {
                    progress?.Invoke(
                        $"Speech cache HIT: {position}s"
                    );

                    if (pending != null)
                    {
                        samples.Add(await pending);
                        pending = null;
                    }

                    pending = Task.FromResult(cached);
                }
                else
                {
                    progress?.Invoke(
                        $"Speech cache MISS: {position}s"
                    );

                    float[] audio = await _extractor.ExtractAsync(
                        source, position, token
                    );

                progress?.Invoke(
                    $"Extracted {audio.Length/16000.0:F3}s " +
                    $"in {timer.Elapsed.TotalSeconds:F3}s"
                );

                if (pending != null)
                {
                    samples.Add(await pending);
                    pending = null;
                }

                pending = Task.Run(() =>
                {
                    var analysisTimer =
                        System.Diagnostics.Stopwatch.StartNew();

                    var probabilities = _vad.Analyze(
                        audio, token
                    );

                    var segments = SpeechPostProcessor.Process(
                        probabilities, audio.Length
                    );

                    var sample = new SpeechSample(
                        position,
                        audio.Length,
                        segments
                    );

                    progress?.Invoke(
                        $"Analyzed {position}s | " +
                        $"Speech: " +
                        $"{100.0*sample.SpeechCount/sample.FrameCount:F2}% | " +
                        $"{analysisTimer.Elapsed.TotalSeconds:F3}s"
                    );

                    if (_cache != null &&
                        mediaIdentity != null)
                    {
                        try
                        {
                            _cache.Save(mediaIdentity, sample);
                        }
                        catch (Exception ex) when (
                            ex is IOException ||
                            ex is UnauthorizedAccessException)
                        {
                            progress?.Invoke(
                                "Could not save speech cache."
                            );
                        }
                    }

                    return sample;

                }, token);
                }

                if (i < AudioSampleSelector.InitialSamples - 1)
                    continue;

                samples.Add(await pending);
                pending = null;

                results = parsed.Select(t =>
                    new TrackAlignment(
                        t.Track.Name,
                        SubtitleAligner.Align(
                            t.Cues,
                            samples,
                            token
                        )
                    )
                ).ToArray();

                if (results.All(r => r.Result.Confident))
                    break;

                if (i < positions.Length - 1)
                {
                    progress?.Invoke(
                        "Low confidence; adding sample."
                    );
                }
            }

            return new SynchronizationResult(
                duration,
                positions,
                samples.ToArray(),
                results
            );
        }
        finally
        {
            if (pending != null)
                await pending;
        }
    }
}
