using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;

namespace Jellyfin.Plugin.SubtitlesOnDemand.Synchronization;

public sealed class AudioExtractor
{
    private readonly string _ffmpeg;
    private readonly string _ffprobe;

    private readonly SemaphoreSlim _connectionLock = new(1, 1);

    private long _lastCompletion;

    public AudioExtractor(
        string ffmpeg,
        string ffprobe)
    {
        _ffmpeg = ffmpeg;
        _ffprobe = ffprobe;
    }

    private async Task<byte[]> RunAsync(
        string executable,
        IEnumerable<string> arguments,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        using var timeout =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken
            );

        timeout.CancelAfter(TimeSpan.FromSeconds(20));

        var token = timeout.Token;

        var info = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);

        using var process = new Process
        {
            StartInfo = info
        };

        if (!process.Start())
            throw new InvalidOperationException(
                "Could not start media extraction."
            );

        try
        {
            var stderr = process.StandardError.ReadToEndAsync(
                token
            );

            using var output = new MemoryStream();

            var buffer = new byte[32768];

            while (true)
            {
                int count = await process.StandardOutput
                    .BaseStream.ReadAsync(
                        buffer.AsMemory(), token
                    );

                if (count == 0)
                    break;

                if (output.Length + count > maximumBytes)
                {
                    throw new InvalidOperationException(
                        "Media extraction exceeded output limit."
                    );
                }

                output.Write(buffer, 0, count);
            }

            await process.WaitForExitAsync(token);
            await stderr;

            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    $"Media process exited with code " +
                    $"{process.ExitCode}."
                );
            }

            return output.ToArray();
        }
        catch
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                }
            }

            await process.WaitForExitAsync(
                CancellationToken.None
            );

            throw;
        }
    }

    private async Task<T> WithRetryAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        await _connectionLock.WaitAsync(
            cancellationToken
        );

        try
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                double requiredDelay =
                    attempt == 0 ? 0.5 : 3.0;

                if (_lastCompletion != 0)
                {
                    double elapsed = Stopwatch
                        .GetElapsedTime(_lastCompletion)
                        .TotalSeconds;

                    double remaining =
                        requiredDelay - elapsed;

                    if (remaining > 0)
                    {
                        await Task.Delay(
                            TimeSpan.FromSeconds(remaining),
                            cancellationToken
                        );
                    }
                }

                try
                {
                    return await operation(
                        cancellationToken
                    );
                }
                catch (Exception ex) when (
                    attempt == 0 &&
                    !cancellationToken.IsCancellationRequested &&
                    (ex is InvalidOperationException ||
                     ex is OperationCanceledException ||
                     ex is IOException))
                {
                    // Retry once after connection cleanup.
                }
                finally
                {
                    _lastCompletion =
                        Stopwatch.GetTimestamp();
                }
            }

            throw new InvalidOperationException(
                "Media extraction failed."
            );
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    private static string[] InputOptions(string source)
    {
        if (Uri.TryCreate(
                source, UriKind.Absolute, out var uri) &&
            (uri.Scheme == "http" || uri.Scheme == "https"))
        {
            return new[]
            {
                "-user_agent", "curl/8.0",
                "-icy", "0"
            };
        }

        return Array.Empty<string>();
    }

    public Task<double> ProbeDurationAsync(
        string source,
        CancellationToken cancellationToken = default)
    {
        return WithRetryAsync(async token =>
        {
            var arguments = new List<string>
            {
                "-v", "error"
            };

            arguments.AddRange(InputOptions(source));

            arguments.AddRange(new[]
            {
                "-show_entries", "format=duration",
                "-of",
                "default=noprint_wrappers=1:nokey=1",
                source
            });

            var bytes = await RunAsync(
                _ffprobe,
                arguments,
                65536,
                token
            );

            string text = System.Text.Encoding.UTF8
                .GetString(bytes).Trim();

            if (!double.TryParse(
                    text,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out double duration) ||
                !double.IsFinite(duration) ||
                duration <= 0)
            {
                throw new InvalidOperationException(
                    "Media duration unavailable."
                );
            }

            return duration;

        }, cancellationToken);
    }

    public Task<float[]> ExtractAsync(
        string source,
        double position,
        CancellationToken cancellationToken = default,
        int audioTrack = 0)
    {
        return WithRetryAsync(async token =>
        {
            var arguments = new List<string>
            {
                "-hide_banner",
                "-loglevel", "error",
                "-nostdin"
            };

            arguments.AddRange(InputOptions(source));

            arguments.AddRange(new[]
            {
                "-ss",
                position.ToString(
                    CultureInfo.InvariantCulture
                ),
                "-i", source,
                "-t", "60",
                "-map", $"0:a:{audioTrack}",
                "-vn", "-sn", "-dn",
                "-ac", "1",
                "-ar", "16000",
                "-f", "s16le",
                "pipe:1"
            });

            byte[] pcm = await RunAsync(
                _ffmpeg,
                arguments,
                1936000,
                token
            );

            if (pcm.Length < 1904000 ||
                pcm.Length % 2 != 0)
            {
                throw new InvalidOperationException(
                    $"Invalid audio sample: " +
                    $"{pcm.Length} bytes."
                );
            }

            var audio = new float[pcm.Length / 2];

            for (int i = 0; i < audio.Length; i++)
            {
                audio[i] =
                    BinaryPrimitives.ReadInt16LittleEndian(
                        pcm.AsSpan(i * 2, 2)
                    ) / 32768f;
            }

            return audio;

        }, cancellationToken);
    }
}
