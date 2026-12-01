using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Jellyfin.Plugin.SubtitlesOnDemand.Synchronization;

public sealed class SpeechCache
{
    private const string CacheVersion = "silero-6.3-mask-v1";

    private readonly string _directory;

    private sealed record CacheEntry(
        string Version,
        int Position,
        int AudioLength,
        int FrameCount,
        byte[] Mask
    );

    public SpeechCache(string directory)
    {
        _directory = directory;
    }

    private string GetPath(
        string mediaIdentity,
        int position)
    {
        string key = Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(
                    $"{CacheVersion}\n{mediaIdentity}"
                )
            )
        );

        return Path.Combine(
            _directory,
            key,
            $"{position}.json"
        );
    }


    public int[] GetAvailablePositions(
        string mediaIdentity)
    {
        string directory = Path.GetDirectoryName(
            GetPath(mediaIdentity, 0)
        )!;

        try
        {
            if (!Directory.Exists(directory))
                return Array.Empty<int>();

            var positions = new List<int>();

            foreach (string file in
                Directory.EnumerateFiles(directory, "*.json"))
            {
                if (int.TryParse(
                        Path.GetFileNameWithoutExtension(file),
                        out int position) &&
                    position >= 0 &&
                    Load(mediaIdentity, position) != null)
                {
                    positions.Add(position);
                }
            }

            return positions
                .Distinct()
                .OrderBy(p => p)
                .ToArray();
        }
        catch (Exception ex) when (
            ex is IOException ||
            ex is UnauthorizedAccessException)
        {
            return Array.Empty<int>();
        }
    }

    public void Save(
        string mediaIdentity,
        SpeechSample sample)
    {
        int position = checked((int)sample.Position);

        var mask = new byte[
            (sample.FrameCount + 7) / 8
        ];

        for (int i = 0; i < sample.FrameCount; i++)
        {
            if (sample.Prefix[i+1] > sample.Prefix[i])
            {
                mask[i / 8] |= (byte)(1 << (i % 8));
            }
        }

        var entry = new CacheEntry(
            CacheVersion,
            position,
            (int)Math.Round(sample.Duration * 16000),
            sample.FrameCount,
            mask
        );

        string path = GetPath(mediaIdentity, position);

        Directory.CreateDirectory(
            Path.GetDirectoryName(path)!
        );

        string temporary =
            path + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            File.WriteAllText(
                temporary,
                JsonSerializer.Serialize(entry)
            );

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    public SpeechSample? Load(
        string mediaIdentity,
        int position)
    {
        string path = GetPath(mediaIdentity, position);

        try
        {
            if (!File.Exists(path))
                return null;

            if (new FileInfo(path).Length > 16384)
                return null;

            var entry = JsonSerializer
                .Deserialize<CacheEntry>(
                    File.ReadAllText(path)
                );

            if (entry == null ||
                entry.Version != CacheVersion ||
                entry.Position != position ||
                entry.AudioLength < 952000 ||
                entry.AudioLength > 968000 ||
                entry.FrameCount != entry.AudioLength / 480 ||
                entry.Mask == null ||
                entry.Mask.Length !=
                    (entry.FrameCount + 7) / 8)
            {
                return null;
            }

            var segments = new List<SpeechSegment>();

            int start = -1;

            for (int i = 0; i <= entry.FrameCount; i++)
            {
                bool speech =
                    i < entry.FrameCount &&
                    (entry.Mask[i / 8] &
                        (1 << (i % 8))) != 0;

                if (speech && start < 0)
                {
                    start = i;
                }
                else if (!speech && start >= 0)
                {
                    segments.Add(
                        new SpeechSegment(
                            start * 480,
                            i * 480
                        )
                    );

                    start = -1;
                }
            }

            return new SpeechSample(
                position,
                entry.AudioLength,
                segments.ToArray()
            );
        }
        catch (Exception ex) when (
            ex is IOException ||
            ex is UnauthorizedAccessException ||
            ex is JsonException)
        {
            return null;
        }
    }
}
