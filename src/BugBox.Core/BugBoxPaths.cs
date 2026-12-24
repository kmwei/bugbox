namespace BugBox.Core;

public static class BugBoxPaths
{
    public static string DataDirectory
    {
        get
        {
            var overrideDir = Environment.GetEnvironmentVariable("BUGBOX_DATA_DIR");
            string dir;
            if (!string.IsNullOrWhiteSpace(overrideDir))
            {
                dir = overrideDir;
            }
            else
            {
                var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrWhiteSpace(root))
                {
                    root = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        ".local",
                        "share");
                }
                dir = Path.Combine(root, "BugBox");
            }

            Directory.CreateDirectory(dir);
            Directory.CreateDirectory(CapturesDirectoryFor(dir));
            return dir;
        }
    }

    public static string CapturesDirectory => CapturesDirectoryFor(DataDirectory);
    public static string BufferSnapshotPath => Path.Combine(DataDirectory, "buffer-snapshot.json");
    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");
    public static string LatestCapturePointerPath => Path.Combine(DataDirectory, "latest-capture.txt");
    public static string RecorderPidPath => Path.Combine(DataDirectory, "recorder.pid");

    private static string CapturesDirectoryFor(string dataDir) => Path.Combine(dataDir, "captures");
}
