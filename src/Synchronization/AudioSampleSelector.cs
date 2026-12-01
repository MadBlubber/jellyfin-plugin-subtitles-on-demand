namespace Jellyfin.Plugin.SubtitlesOnDemand.Synchronization;

public static class AudioSampleSelector
{
    public const int SampleDuration = 60;
    public const int InitialSamples = 3;
    public const int MaximumSamples = 5;

    private const int MinimumSeparation = 180;

    private static double Score(
        SubtitleInterval[] cues,
        int position)
    {
        double end = position + SampleDuration;
        double overlap = 0;
        int transitions = 0;

        foreach (var cue in cues)
        {
            if (cue.End <= position)
                continue;

            if (cue.Start >= end)
                break;

            overlap += Math.Min(cue.End, end)
                     - Math.Max(cue.Start, position);

            transitions++;
        }

        double coverage = overlap / SampleDuration;

        double transitionScore = Math.Min(
            transitions / 15.0, 1.0
        );

        double balance = Math.Max(
            0,
            1 - Math.Abs(coverage - 0.45) / 0.55
        );

        return transitionScore * balance;
    }

    public static int[] Select(
        IReadOnlyList<SubtitleInterval[]> tracks,
        double duration,
        CancellationToken cancellationToken = default)
    {
        if (tracks.Count == 0)
            return Array.Empty<int>();

        var selected = new List<int>();

        var candidates = new List<(
            double Score,
            int Position
        )>();

        for (int region = 0; region < 3; region++)
        {
            int low = Math.Max(
                120,
                (int)(duration * region / 3) + 60
            );

            int high = Math.Min(
                (int)duration - 180,
                (int)(duration * (region + 1) / 3) - 60
            );

            double bestScore = double.NegativeInfinity;
            int bestPosition = -1;

            for (int position = low;
                 position < high;
                 position += 5)
            {
                cancellationToken.ThrowIfCancellationRequested();

                double score = tracks.Min(
                    track => Score(track, position)
                );

                candidates.Add((score, position));

                if (score > bestScore)
                {
                    bestScore = score;
                    bestPosition = position;
                }
            }

            if (bestPosition < 0)
            {
                throw new InvalidOperationException(
                    "Insufficient duration for sampling."
                );
            }

            selected.Add(bestPosition);
        }

        foreach (var candidate in candidates
            .OrderByDescending(c => c.Score)
            .ThenByDescending(c => c.Position))
        {
            if (selected.All(p =>
                Math.Abs(p - candidate.Position)
                    >= MinimumSeparation))
            {
                selected.Add(candidate.Position);
            }

            if (selected.Count >= MaximumSamples)
                break;
        }

        return selected.ToArray();
    }
}
