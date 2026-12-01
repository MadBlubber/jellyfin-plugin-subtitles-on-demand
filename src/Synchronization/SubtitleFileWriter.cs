using System.Text;

namespace Jellyfin.Plugin.SubtitlesOnDemand.Synchronization;

public sealed class SubtitleFileWriter
{
    private readonly string _backupDirectory;
    private readonly SynchronizationHistory _history;

    public SubtitleFileWriter(
        string backupDirectory,
        SynchronizationHistory history)
    {
        _backupDirectory = backupDirectory;
        _history = history;
    }

    public string Apply(
        string subtitlePath,
        string mediaIdentity,
        byte[] analyzedBytes,
        AlignmentResult result)
    {
        if (!string.Equals(
            Path.GetExtension(subtitlePath),
            ".srt",
            StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException(
                "Only SRT subtitles are currently supported."
            );
        }

        string originalHash =
            SynchronizationHistory.Hash(analyzedBytes);

        byte[] currentBytes = File.ReadAllBytes(subtitlePath);

        if (!currentBytes.SequenceEqual(analyzedBytes))
        {
            throw new InvalidOperationException(
                "Subtitle changed during synchronization."
            );
        }

        if (!result.Confident || !result.NeedsCorrection)
        {
            _history.Save(
                subtitlePath,
                mediaIdentity,
                originalHash,
                result,
                corrected: false
            );

            return result.Confident
                ? "Already synchronized"
                : "Low confidence; original unchanged";
        }

        string text = new UTF8Encoding(false, true)
            .GetString(analyzedBytes)
            .TrimStart('\uFEFF');

        string corrected = SrtSubtitle.Correct(
            text,
            result.Offset,
            result.Drift
        );

        byte[] correctedBytes =
            new UTF8Encoding(false).GetBytes(corrected);

        string backupFolder = Path.Combine(
            _backupDirectory,
            SynchronizationHistory.Hash(
                Path.GetFullPath(subtitlePath)
            )
        );

        Directory.CreateDirectory(backupFolder);

        string backupPath = Path.Combine(
            backupFolder,
            originalHash + ".srt"
        );

        if (!File.Exists(backupPath))
        {
            File.WriteAllBytes(
                backupPath,
                analyzedBytes
            );
        }

        if (!File.ReadAllBytes(backupPath)
            .SequenceEqual(analyzedBytes))
        {
            throw new IOException(
                "Subtitle backup verification failed."
            );
        }

        string temporary = subtitlePath + "." +
            Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            File.WriteAllBytes(
                temporary,
                correctedBytes
            );

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(
                    temporary,
                    File.GetUnixFileMode(subtitlePath)
                );
            }

            if (!File.ReadAllBytes(subtitlePath)
                .SequenceEqual(analyzedBytes))
            {
                throw new InvalidOperationException(
                    "Subtitle changed before replacement."
                );
            }

            // Persist the expected corrected hash first.
            // History becomes valid only when replacement succeeds.
            _history.Save(
                subtitlePath,
                mediaIdentity,
                SynchronizationHistory.Hash(correctedBytes),
                result,
                corrected: true
            );

            File.Move(
                temporary,
                subtitlePath,
                overwrite: true
            );

            return "Subtitle synchronized in place";
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}
