using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Jellyfin.Plugin.SubtitlesOnDemand.Synchronization;

public sealed record SynchronizationRecord(
    string Version,
    string MediaHash,
    string SubtitleHash,
    DateTimeOffset CheckedUtc,
    bool Confident,
    bool Corrected,
    double Offset,
    double Drift,
    double Correlation,
    double Margin,
    int Support,
    int Samples
);

public sealed class SynchronizationHistory
{
    private const string AlgorithmVersion =
        "sod-sync-2.0-v1";

    private readonly string _directory;

    public SynchronizationHistory(string directory)
    {
        _directory = directory;
    }

    public static string Hash(byte[] bytes)
    {
        return Convert.ToHexString(
            SHA256.HashData(bytes)
        );
    }

    public static string Hash(string text)
    {
        return Hash(Encoding.UTF8.GetBytes(text));
    }

    private string GetPath(string subtitlePath)
    {
        return Path.Combine(
            _directory,
            Hash(Path.GetFullPath(subtitlePath)) + ".json"
        );
    }

    public SynchronizationRecord? Load(
        string subtitlePath,
        string mediaIdentity,
        string subtitleHash)
    {
        try
        {
            string path = GetPath(subtitlePath);

            if (!File.Exists(path))
                return null;

            var record = JsonSerializer
                .Deserialize<SynchronizationRecord>(
                    File.ReadAllText(path)
                );

            if (record == null ||
                record.Version != AlgorithmVersion ||
                record.MediaHash != Hash(mediaIdentity) ||
                record.SubtitleHash != subtitleHash)
            {
                return null;
            }

            return record;
        }
        catch (Exception ex) when (
            ex is IOException ||
            ex is UnauthorizedAccessException ||
            ex is JsonException)
        {
            return null;
        }
    }

    public bool NeedsSynchronization(
        string subtitlePath,
        string mediaIdentity,
        int retryCooldownHours = 24)
    {
        string subtitleHash = Hash(
            File.ReadAllBytes(subtitlePath)
        );

        var record = Load(
            subtitlePath,
            mediaIdentity,
            subtitleHash
        );

        if (record == null)
            return true;

        if (record.Confident)
            return false;

        return DateTimeOffset.UtcNow - record.CheckedUtc
            >= TimeSpan.FromHours(
                Math.Max(0, retryCooldownHours)
            );
    }

    public void Save(
        string subtitlePath,
        string mediaIdentity,
        string subtitleHash,
        AlignmentResult result,
        bool corrected)
    {
        Directory.CreateDirectory(_directory);

        var record = new SynchronizationRecord(
            AlgorithmVersion,
            Hash(mediaIdentity),
            subtitleHash,
            DateTimeOffset.UtcNow,
            result.Confident,
            corrected,
            result.Offset,
            result.Drift,
            result.Correlation,
            result.Margin,
            result.Support,
            result.Samples
        );

        string path = GetPath(subtitlePath);

        string temporary =
            path + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            File.WriteAllText(
                temporary,
                JsonSerializer.Serialize(record)
            );

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}
