using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SubtitlesOnDemand;

public class PluginConfiguration : BasePluginConfiguration
{
    public bool Enabled { get; set; } = true;
    public bool EnableMovies { get; set; } = true;
    public bool EnableSeries { get; set; } = true;

    public string[] PreferredLanguages { get; set; } =
        new[] { "dan", "eng" };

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
    public bool DryRun { get; set; } = true;

    public bool EnablePreparationVideo { get; set; } = true;
    public bool RestrictPreparationToTestMovie { get; set; } = true;
    public string PreparationTestMovie { get; set; } =
        "2 Fast 2 Furious";

}
