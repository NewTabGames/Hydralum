using System;
using System.IO;
using AmongUs.Data;

namespace MalumMenu;

// Info > Invisible Name: a blank in-game name. Changes the name the game has saved for you (the one in player.amogus) and
// has the game save it, so it's used from the next lobby you join and stays until it's changed back.
public static class InvisibleName
{
    public const string One = "\u00AD", Two = "\u2060";

    // Your name from before it was made invisible. Shared by both menus.
    private static string OldNameFile => Path.Combine(ConfigFolders.Hydralum, "NameBefore.txt");

    /// <summary>The name the game has saved for you.</summary>
    public static string Saved
    {
        get
        {
            try { return DataManager.Player.Customization.Name ?? ""; }
            catch { return ""; }
        }
    }

    private static bool IsInvisible(string name) => name == One || name == Two;

    // These return what to tell the player
    public static string Use(string invisible)
    {
        string before = Saved;
        if (before.Length > 0 && !IsInvisible(before))
        {
            try
            {
                Directory.CreateDirectory(ConfigFolders.Hydralum);
                File.WriteAllText(OldNameFile, before);
            }
            catch { return "Couldn't remember your normal name, so nothing was changed."; }
        }
        return Set(invisible, "Your name is now invisible.");
    }

    public static string PutBack()
    {
        if (!IsInvisible(Saved)) return "Your name isn't invisible.";
        string before = "";
        try { if (File.Exists(OldNameFile)) before = File.ReadAllText(OldNameFile).Trim(); } catch { }
        if (before.Length == 0) return "Your old name wasn't saved. Change it in the game's account menu.";
        return Set(before, $"Your name is {before} again.");
    }

    private static string Set(string name, string done)
    {
        try
        {
            DataManager.Player.Customization.Name = name;
            DataManager.Player.Save();
        }
        catch (Exception ex)
        {
            MalumMenu.Log.LogWarning($"Invisible Name: {ex.Message}");
            return "The game couldn't change your name.";
        }
        return Saved == name ? done + " It shows from the next lobby you join." : "The game didn't accept that name.";
    }
}
