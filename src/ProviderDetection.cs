using MediaBrowser.Common.Plugins;

namespace Jellyfin.Plugin.SubtitlesOnDemand;

public sealed class ProviderDetection
{
    private readonly IPluginManager _pluginManager;

    public ProviderDetection(IPluginManager pluginManager)
    {
        _pluginManager = pluginManager;
    }

    public sealed record ProviderStatus(
        string Provider,
        string Status,
        bool Available);

    private ProviderStatus Detect(
        string provider,
        string assemblyName,
        string? enabledProperty,
        string[] requiredProperties)
    {
        try
        {
            var installed = _pluginManager.Plugins
                .Where(p => p.Instance?.GetType().Assembly
                    .GetName().Name?.Equals(
                        assemblyName,
                        StringComparison.OrdinalIgnoreCase) == true)
                .ToArray();

            if (installed.Length == 0)
                return new(provider, "Plugin not loaded", false);

            var plugin = installed.FirstOrDefault(
                p => p.IsEnabledAndSupported);

            if (plugin == null)
                return new(provider, "Plugin disabled", false);

            if (plugin.Instance is not IHasPluginConfiguration configurable)
                return new(provider, "Configuration unavailable", false);

            var config = configurable.Configuration;

            object? Read(string name) =>
                config.GetType().GetProperty(name)?.GetValue(config);

            if (enabledProperty != null)
            {
                var enabled = Read(enabledProperty);

                if (enabled is not bool)
                    return new(provider, "Configuration unknown", false);

                if (enabled is false)
                    return new(provider, "Disabled", false);
            }

            foreach (var property in requiredProperties)
            {
                if (config.GetType().GetProperty(property) == null)
                    return new(provider, "Configuration unknown", false);

                if (string.IsNullOrWhiteSpace(Read(property) as string))
                    return new(provider, "Missing credentials", false);
            }

            if (provider == "opensubtitles" &&
                Read("CredentialsInvalid") is true)
            {
                return new(provider, "Invalid credentials", false);
            }

            return new(provider, "Configured", true);
        }
        catch
        {
            return new(provider, "Detection unavailable", false);
        }
    }

    public ProviderStatus[] GetStatuses()
    {
        return new[]
        {
            Detect("opensubtitles",
                "Jellyfin.Plugin.OpenSubtitles",
                null,
                new[] { "Username", "Password" }),

            Detect("subdl", "subbuzz",
                "EnableSubdlCom",
                new[] { "SubdlApiKey" }),

            Detect("subsource", "subbuzz",
                "EnableSubSource",
                new[] { "SubSourceApiKey" }),

            Detect("yify", "subbuzz",
                "EnableYifySubtitles",
                Array.Empty<string>())
        };
    }
}
