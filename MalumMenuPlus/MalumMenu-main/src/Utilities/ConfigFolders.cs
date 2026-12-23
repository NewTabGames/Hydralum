using System.IO;
using BepInEx;

namespace MalumMenu;

// Where the menu keeps its files inside BepInEx/config: its own in Malum, the ones shared with Hydra in Hydralum.
public static class ConfigFolders
{
    public static string Malum => Path.Combine(Paths.ConfigPath, "Malum");
    public static string Hydralum => Path.Combine(Paths.ConfigPath, "Hydralum");

    // Files from older versions sat loose in BepInEx/config. Has to run before anything reads them.
    public static void MoveOldFiles()
    {
        string root = Paths.ConfigPath;
        try { Directory.CreateDirectory(Malum); } catch { }

        MoveFolder(Path.Combine(root, "MalumProfiles"), Path.Combine(Malum, "Profiles"));
        MoveFolder(Path.Combine(root, "Outfits"), Path.Combine(Malum, "Outfits"));
        MoveFolder(Path.Combine(root, "LobbySettings"), Path.Combine(Malum, "LobbySettings"));
        MoveFolder(Path.Combine(root, "TextLogs"), Path.Combine(Malum, "TextLogs"));
        MoveFolder(Path.Combine(root, "CThemes"), Path.Combine(Hydralum, "Themes"));
        MoveFile(Path.Combine(root, "MalumLobbyHistory.txt"), Path.Combine(Malum, "LobbyHistory.txt"));
        MoveFile(Path.Combine(root, "MalumPlayerHistory.txt"), Path.Combine(Malum, "PlayerHistory.txt"));
    }

    // Never overwrites: a file that already exists in the new place wins, and the old one stays where it was.
    private static void MoveFile(string from, string to)
    {
        try
        {
            if (!File.Exists(from) || File.Exists(to)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Move(from, to);
        }
        catch { }
    }

    private static void MoveFolder(string from, string to)
    {
        try
        {
            if (!Directory.Exists(from)) return;
            foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
                MoveFile(file, Path.Combine(to, Path.GetRelativePath(from, file)));

            if (Directory.GetFiles(from, "*", SearchOption.AllDirectories).Length == 0) Directory.Delete(from, true);
        }
        catch { }
    }
}
