namespace Jellyfin.Plugin.SubtitlesOnDemand.Synchronization;

public readonly record struct SpeechSegment(
    int Start,
    int End
);

public static class SpeechPostProcessor
{
    private const int WindowSize = 512;
    private const int MinSpeechSamples = 1600;
    private const int MinSilenceSamples = 1600;
    private const int PaddingSamples = 480;

    private const float Threshold = 0.5f;
    private const float NegativeThreshold = 0.35f;

    public static SpeechSegment[] Process(
        float[] probabilities,
        int audioLength)
    {
        var segments = new List<SpeechSegment>();

        bool triggered = false;
        int speechStart = 0;
        int tempEnd = 0;

        for (int i = 0; i < probabilities.Length; i++)
        {
            float probability = probabilities[i];
            int currentSample = i * WindowSize;

            if (probability >= Threshold && tempEnd != 0)
            {
                tempEnd = 0;
            }

            if (probability >= Threshold && !triggered)
            {
                triggered = true;
                speechStart = currentSample;
                continue;
            }

            if (probability < NegativeThreshold && triggered)
            {
                if (tempEnd == 0)
                {
                    tempEnd = currentSample;
                }

                int silenceDuration = currentSample - tempEnd;

                if (silenceDuration < MinSilenceSamples)
                {
                    continue;
                }

                if (tempEnd - speechStart > MinSpeechSamples)
                {
                    segments.Add(
                        new SpeechSegment(speechStart, tempEnd)
                    );
                }

                triggered = false;
                tempEnd = 0;
            }
        }

        if (triggered &&
            audioLength - speechStart > MinSpeechSamples)
        {
            segments.Add(
                new SpeechSegment(speechStart, audioLength)
            );
        }

        for (int i = 0; i < segments.Count; i++)
        {
            var current = segments[i];

            if (i == 0)
            {
                current = current with
                {
                    Start = Math.Max(
                        0, current.Start - PaddingSamples
                    )
                };
            }

            if (i < segments.Count - 1)
            {
                var next = segments[i + 1];

                int silence = next.Start - current.End;

                if (silence < 2 * PaddingSamples)
                {
                    int half = silence / 2;

                    current = current with
                    {
                        End = current.End + half
                    };

                    next = next with
                    {
                        Start = Math.Max(0, next.Start - half)
                    };
                }
                else
                {
                    current = current with
                    {
                        End = Math.Min(
                            audioLength,
                            current.End + PaddingSamples
                        )
                    };

                    next = next with
                    {
                        Start = Math.Max(
                            0, next.Start - PaddingSamples
                        )
                    };
                }

                segments[i + 1] = next;
            }
            else
            {
                current = current with
                {
                    End = Math.Min(
                        audioLength,
                        current.End + PaddingSamples
                    )
                };
            }

            segments[i] = current;
        }

        return segments.ToArray();
    }
}
