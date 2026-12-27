using UnityEngine;

namespace MalumMenu;

// Shared gate for the cooldown-ESP estimators (Kill, Guardian Angel, Advanced Role). Kill/ability cooldowns
// only tick while a player can move - they pause during meetings, ejections, vents, task minigames and the
// map screen. CanMove is the game's own role-neutral flag for exactly that state, so the estimators freeze a
// player's countdown whenever it's false, instead of counting down in real time regardless.
public static class CooldownTimer
{
    // True if any of these "ready at" times is still ahead. With none running there is nothing to freeze, so the
    // cooldown ESPs can skip going through every player.
    public static bool AnyRunning(System.Collections.Generic.Dictionary<byte, float> readyAt)
    {
        if (readyAt.Count == 0) return false;
        float now = Time.time;
        foreach (var kv in readyAt)
            if (kv.Value > now) return true;
        return false;
    }

    public static bool CanAct(PlayerControl pc)
    {
        try { return pc != null && pc.CanMove; }
        catch { return true; }
    }
}
