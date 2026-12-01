using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SubtitlesOnDemand;

public class PluginConfiguration : BasePluginConfiguration
{
    public bool Enabled { get; set; } = false;
    public bool EnableMovies { get; set; } = true;
    public bool EnableSeries { get; set; } = true;

    public string[] PreferredLanguages { get; set; } =
        new[] { "eng" };

    public bool CheckEmbeddedSubtitles { get; set; } = true;
    public bool DownloadMissingLanguagesIndependently { get; set; } = true;
    public bool SavePermanently { get; set; } = true;
    public bool SkipMatchingAudioLanguage { get; set; } = false;
    public bool RequirePerfectMatch { get; set; } = false;

    public int DailyDownloadLimit { get; set; } = 20;
    public int SubDlDailyLimit { get; set; } = 50;
    public int SubSourceDailyLimit { get; set; } = 100;
    public int YifyDailyLimit { get; set; } = 50;

    public int RetryCooldownHours { get; set; } = 24;
    public bool DryRun { get; set; } = false;

    public bool EnablePreparationVideo { get; set; } = true;
    public bool RestrictPreparationToTestMovie { get; set; } = false;
    public string PreparationTestMovie { get; set; } =
        string.Empty;


    // Audio-based subtitle synchronization.
    public bool EnableSynchronization { get; set; } = false;
    public bool SynchronizeExistingSubtitles { get; set; } = true;
    public bool EnableSpeechCache { get; set; } = true;

    public int SynchronizationRetryCooldownHours { get; set; } = 24;
    public int SynchronizationTimeoutSeconds { get; set; } = 30;

}
