namespace BugBox.Core;

public static class SettingsStore
{
    public static BugBoxSettings Load()
    {
        try
        {
            if (File.Exists(BugBoxPaths.SettingsPath))
            {
                var loaded = JsonUtil.Deserialize<BugBoxSettings>(File.ReadAllText(BugBoxPaths.SettingsPath));
                if (loaded != null)
                {
                    if (loaded.WindowSeconds <= 0) loaded.WindowSeconds = 60;
                    if (loaded.SampleIntervalMs < 250) loaded.SampleIntervalMs = 1000;
                    if (loaded.PersistIntervalMs < 1000) loaded.PersistIntervalMs = 5000;
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall through to defaults.
        }

        return new BugBoxSettings();
    }

    public static void Save(BugBoxSettings settings)
    {
        JsonUtil.WriteAtomic(BugBoxPaths.SettingsPath, JsonUtil.Serialize(settings));
    }
}
