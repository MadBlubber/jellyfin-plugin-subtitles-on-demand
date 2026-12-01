using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Jellyfin.Plugin.SubtitlesOnDemand.Synchronization;

public sealed class SileroVad : IDisposable
{
    public const int SampleRate = 16000;
    public const int WindowSize = 512;
    public const int ContextSize = 64;

    private readonly InferenceSession _session;

    public SileroVad(byte[] model)
    {
        using var options = new SessionOptions
        {
            IntraOpNumThreads = 1,
            InterOpNumThreads = 1,
            GraphOptimizationLevel =
                GraphOptimizationLevel.ORT_ENABLE_ALL
        };

        _session = new InferenceSession(model, options);
    }

    public float[] Analyze(
        float[] audio,
        CancellationToken cancellationToken = default)
    {
        var state = new float[256];
        var context = new float[ContextSize];
        var input = new float[WindowSize + ContextSize];

        var probabilities = new List<float>(
            (audio.Length + WindowSize - 1) / WindowSize
        );

        for (int position = 0;
             position < audio.Length;
             position += WindowSize)
        {
            cancellationToken.ThrowIfCancellationRequested();

            Array.Clear(input);

            Array.Copy(
                context, 0,
                input, 0,
                ContextSize
            );

            int count = Math.Min(
                WindowSize,
                audio.Length - position
            );

            Array.Copy(
                audio, position,
                input, ContextSize,
                count
            );

            var inputs = new[]
            {
                NamedOnnxValue.CreateFromTensor(
                    "input",
                    new DenseTensor<float>(
                        input,
                        new[] { 1, 576 }
                    )
                ),

                NamedOnnxValue.CreateFromTensor(
                    "state",
                    new DenseTensor<float>(
                        state,
                        new[] { 2, 1, 128 }
                    )
                ),

                NamedOnnxValue.CreateFromTensor(
                    "sr",
                    new DenseTensor<long>(
                        new long[] { SampleRate },
                        Array.Empty<int>()
                    )
                )
            };

            using var results = _session.Run(inputs);

            float probability = results
                .First(r => r.Name == "output")
                .AsTensor<float>()
                .First();

            state = results
                .First(r => r.Name == "stateN")
                .AsTensor<float>()
                .ToArray();

            probabilities.Add(probability);

            Array.Copy(
                input, WindowSize,
                context, 0,
                ContextSize
            );
        }

        return probabilities.ToArray();
    }

    public void Dispose()
    {
        _session.Dispose();
    }
}
