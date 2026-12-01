using System.Globalization;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.SubtitlesOnDemand.Synchronization;

public readonly record struct SubtitleInterval(
    double Start,
    double End
);

public static class SrtSubtitle
{
    private static readonly Regex Timing = new(
        @"(\d{2}:\d{2}:\d{2}[,.]\d{3})\s*-->\s*" +
        @"(\d{2}:\d{2}:\d{2}[,.]\d{3})",
        RegexOptions.Compiled
    );

    public static double Seconds(string value)
    {
        var parts = value.Split(':', ',', '.');

        return int.Parse(parts[0]) * 3600.0
             + int.Parse(parts[1]) * 60.0
             + int.Parse(parts[2])
             + int.Parse(parts[3]) / 1000.0;
    }

    public static SubtitleInterval[] Parse(string text)
    {
        var intervals = new List<SubtitleInterval>();

        text = text.TrimStart('\uFEFF')
                   .Replace("\r\n", "\n");

        foreach (var block in Regex.Split(
            text.Trim(), @"\n\s*\n"))
        {
            var match = Timing.Match(block);

            if (!match.Success)
                continue;

            string dialogue = block[
                (match.Index + match.Length)..
            ];

            dialogue = Regex.Replace(
                dialogue,
                @"\[[^\]]*\]|\([^)]*\)",
                ""
            );

            dialogue = Regex.Replace(
                dialogue, @"<[^>]+>", ""
            );

            dialogue = Regex.Replace(
                dialogue, @"(?m)^.*[♪♫].*$", ""
            );

            if (!Regex.IsMatch(dialogue, @"\w"))
                continue;

            double start = Seconds(match.Groups[1].Value);
            double end = Seconds(match.Groups[2].Value);

            if (end > start)
            {
                intervals.Add(
                    new SubtitleInterval(start, end)
                );
            }
        }

        var merged = new List<SubtitleInterval>();

        foreach (var interval in intervals
            .OrderBy(x => x.Start)
            .ThenBy(x => x.End))
        {
            if (merged.Count > 0 &&
                interval.Start <= merged[^1].End)
            {
                var previous = merged[^1];

                merged[^1] = previous with
                {
                    End = Math.Max(
                        previous.End, interval.End
                    )
                };
            }
            else
            {
                merged.Add(interval);
            }
        }

        return merged.ToArray();
    }

    public static string Timestamp(double value)
    {
        long ms = Math.Max(
            0L, (long)Math.Round(value * 1000)
        );

        long h = ms / 3600000;
        long m = ms / 60000 % 60;
        long s = ms / 1000 % 60;

        return FormattableString.Invariant(
            $"{h:D2}:{m:D2}:{s:D2},{ms % 1000:D3}"
        );
    }

    public static string Correct(
        string text,
        double offset,
        double drift)
    {
        return Timing.Replace(text, match =>
        {
            double a = Seconds(match.Groups[1].Value);
            double b = Seconds(match.Groups[2].Value);

            return Timestamp(a + offset + drift*a/3600)
                + " --> "
                + Timestamp(b + offset + drift*b/3600);
        });
    }
}
