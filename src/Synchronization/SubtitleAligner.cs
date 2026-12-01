namespace Jellyfin.Plugin.SubtitlesOnDemand.Synchronization;

public sealed class SpeechSample
{
    public double Position { get; }
    public double Duration { get; }
    public int[] Prefix { get; }

    public int FrameCount => Prefix.Length - 1;
    public int SpeechCount => Prefix[^1];

    public SpeechSample(
        double position,
        int audioLength,
        SpeechSegment[] segments)
    {
        Position = position;
        Duration = audioLength / 16000.0;

        const int frameSamples = 480;

        int frames = audioLength / frameSamples;
        var mask = new bool[frames];

        foreach (var segment in segments)
        {
            int first = Math.Clamp(
                segment.Start / frameSamples,
                0, frames
            );

            int last = Math.Clamp(
                (segment.End + frameSamples - 1)
                    / frameSamples,
                0, frames
            );

            for (int i = first; i < last; i++)
                mask[i] = true;
        }

        Prefix = new int[frames + 1];

        for (int i = 0; i < frames; i++)
        {
            Prefix[i+1] = Prefix[i]
                + (mask[i] ? 1 : 0);
        }
    }
}

public sealed record AlignmentResult(
    double Offset,
    double Drift,
    double Correlation,
    double Margin,
    int Support,
    int Samples,
    double MaxCorrection,
    bool Confident,
    bool NeedsCorrection
);

public static class SubtitleAligner
{
    private const int OffsetCount = 1201;
    private const int Center = 600;
    private const double Resolution = 0.03;

    private static double OffsetAt(int index)
        => (index - Center) / 10.0;

    private static int ArgMax(double[] values)
    {
        int best = 0;

        for (int i = 1; i < values.Length; i++)
        {
            if (values[i] > values[best])
                best = i;
        }

        return best;
    }

    private static double[] Scores(
        SubtitleInterval[] cues,
        SpeechSample sample,
        CancellationToken cancellationToken)
    {
        double start = sample.Position;
        int n = sample.FrameCount;
        int sa = sample.SpeechCount;

        var relevant = cues.Where(c =>
            c.End >= start - 60 &&
            c.Start <= start + 120
        ).ToArray();

        var result = new double[OffsetCount];

        for (int i = 0; i < OffsetCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            double offset = OffsetAt(i);

            int sb = 0;
            int sab = 0;
            int previous = 0;

            foreach (var cue in relevant)
            {
                int first = Math.Max(
                    previous,
                    Math.Max(
                        0,
                        (int)Math.Floor(
                            (cue.Start + offset - start)
                                / Resolution
                        )
                    )
                );

                int last = Math.Min(
                    n,
                    (int)Math.Ceiling(
                        (cue.End + offset - start)
                            / Resolution
                    )
                );

                if (last > first)
                {
                    sb += last - first;

                    sab += sample.Prefix[last]
                         - sample.Prefix[first];

                    previous = last;
                }
            }

            double denominator = Math.Sqrt(
                (double)sa * (n-sa) * sb * (n-sb)
            );

            if (denominator > 0)
            {
                result[i] = (
                    (double)n*sab - (double)sa*sb
                ) / denominator;
            }
        }

        return result;
    }

    public static AlignmentResult Align(
        SubtitleInterval[] cues,
        IReadOnlyList<SpeechSample> samples,
        CancellationToken cancellationToken = default)
    {
        if (samples.Count < 3)
        {
            throw new ArgumentException(
                "At least three samples are required."
            );
        }

        var curves = samples.Select(s =>
            Scores(cues, s, cancellationToken)
        ).ToArray();

        var combined = new double[OffsetCount];

        for (int i = 0; i < OffsetCount; i++)
        {
            combined[i] = curves.Average(c => c[i]);
        }

        int best = ArgMax(combined);

        double offset = OffsetAt(best);
        double drift = 0;
        double bestScore = combined[best];
        double constantScore = bestScore;

        double[] positions = samples.Select(s =>
            (s.Position + 30) / 3600.0
        ).ToArray();

        var models = new List<(
            double Rate,
            double[] Values
        )>();

        for (int d = -100; d <= 100; d++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            double rate = d / 10.0;

            int[] adjustments = positions.Select(p =>
                (int)Math.Round(rate*p*10)
            ).ToArray();

            var values = new double[OffsetCount];

            for (int i = 0; i < OffsetCount; i++)
            {
                double sum = 0;
                bool valid = true;

                for (int s = 0; s < curves.Length; s++)
                {
                    int location = i + adjustments[s];

                    if (location < 0 ||
                        location >= OffsetCount)
                    {
                        valid = false;
                        break;
                    }

                    sum += curves[s][location];
                }

                values[i] = valid
                    ? sum / curves.Length
                    : -2;
            }

            models.Add((rate, values));

            int candidate = ArgMax(values);

            if (values[candidate] > bestScore)
            {
                offset = OffsetAt(candidate);
                drift = rate;
                bestScore = values[candidate];
            }
        }

        if (bestScore - constantScore < 0.025)
        {
            offset = OffsetAt(best);
            drift = 0;
            bestScore = constantScore;
        }

        double[] predicted = positions.Select(p =>
            offset + drift*p
        ).ToArray();

        int support = 0;

        for (int s = 0; s < curves.Length; s++)
        {
            double peak = OffsetAt(ArgMax(curves[s]));

            if (Math.Abs(peak - predicted[s]) <= 0.75)
                support++;
        }

        double alternative = -2;

        foreach (var model in models)
        {
            cancellationToken.ThrowIfCancellationRequested();

            for (int i = 0; i < OffsetCount; i++)
            {
                bool distinct = false;

                for (int s = 0; s < positions.Length; s++)
                {
                    double correction =
                        OffsetAt(i) + model.Rate*positions[s];

                    if (Math.Abs(
                        correction-predicted[s]) >= 2.0)
                    {
                        distinct = true;
                        break;
                    }
                }

                if (distinct)
                {
                    alternative = Math.Max(
                        alternative, model.Values[i]
                    );
                }
            }
        }

        double margin = bestScore - alternative;

        bool confident =
            bestScore >= 0.20 &&
            margin >= 0.03 &&
            support >= 3;

        double maxCorrection = predicted.Max(
            p => Math.Abs(p)
        );

        return new AlignmentResult(
            offset,
            drift,
            bestScore,
            margin,
            support,
            samples.Count,
            maxCorrection,
            confident,
            confident && maxCorrection >= 0.5
        );
    }
}
