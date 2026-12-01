using System.IO;

namespace TatchiPenRingu.Core;

public static class AppPaths
{
    public const string AppDisplayName = "TatchiPen Ringu";
    public const string AppInternalName = "TatchiPenRingu";
    public const string CurrentVersion = "2.1.0";
    public const string GitHubOwner = "veltz-org";
    public const string GitHubRepo = "TatchiPen-Ringu";
    public const string GitHubRepoUrl = $"https://github.com/{GitHubOwner}/{GitHubRepo}";
    public const string AiAttributionText = "TatchiPen Ringu was made with AI.";
    public const string LicenseName = "Apache License 2.0";
    public const string CopyrightNotice = "Copyright © 2026 veltz-org (TatchiPen Ringu)";

    public static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string DataDir => Path.Combine(LocalAppData, AppInternalName);
    public static string BridgeDir => Path.Combine(DataDir, "bridge");
    public static string BridgeCmdFile => Path.Combine(BridgeDir, "cmd.txt");
    public static string BridgeCmdTmpFile => Path.Combine(BridgeDir, "cmd.txt.tmp");
    public static string BridgeAckFile => Path.Combine(BridgeDir, "ack.json");
    public static string BackupsDir => Path.Combine(DataDir, "backups");
    public static string LogsDir => Path.Combine(LogsDirBase);
    private static string LogsDirBase => Path.Combine(DataDir, "logs");
    public static string LogFile => Path.Combine(LogsDir, "tatchipen-ringu.log");
    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string RingLayoutFile => Path.Combine(DataDir, "ring-layout.json");
    public static string UpdateDir => Path.Combine(DataDir, "update");
    public static string InstallDir => Path.Combine(LocalAppData, "Programs", AppDisplayName);
    public static string InstalledExePath => Path.Combine(InstallDir, "TatchiPenRingu.exe");

    // Xournal++ paths on Windows
    public static string XournalConfigDir => Path.Combine(LocalAppData, "xournalpp");
    public static string XournalSettingsFile => Path.Combine(XournalConfigDir, "settings.xml");
    public static string XournalPluginsDir => Path.Combine(XournalConfigDir, "plugins");
    public static string XournalBridgePluginDir => Path.Combine(XournalPluginsDir, "TatchiPenRinguBridge");
    public static string DefaultXournalAutoSaveDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Xournal");

    public static void EnsureDirectories()
    {
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(BridgeDir);
        Directory.CreateDirectory(BackupsDir);
        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(UpdateDir);
    }
}
