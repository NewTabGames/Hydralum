using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace HydralumScripting;

// Everything here can be used directly in a script, without a prefix: `Local.RpcSetHat("hat_Heart")`,
// `Log(Players.Count)`, `await Delay(2)`, ... (the console's Help lists them). Scripts run on the main thread,
// so these may touch the game freely.
public class ScriptGlobals
{
    // ---- Game shortcuts ----

    /// Your own player.
    public PlayerControl Local => PlayerControl.LocalPlayer;

    /// Every player currently in the lobby/match (a fresh list each time).
    public List<PlayerControl> Players
    {
        get
        {
            var list = new List<PlayerControl>();
            if (PlayerControl.AllPlayerControls == null) return list;
            foreach (var p in PlayerControl.AllPlayerControls)
                if (p != null) list.Add(p);
            return list;
        }
    }

    /// The current map (null in the lobby).
    public ShipStatus Ship => ShipStatus.Instance;

    /// The HUD (null on the main menu).
    public HudManager Hud => HudManager.InstanceExists ? HudManager.Instance : null;

    public bool IsHost => AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost;
    public bool InLobby => LobbyBehaviour.Instance != null;
    public bool InGame => ShipStatus.Instance != null;

    /// A player by name: exact match first (ignoring case), otherwise the first name that contains it.
    public PlayerControl FindPlayer(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        PlayerControl partial = null;
        foreach (var p in Players)
        {
            string n = p.Data != null ? p.Data.PlayerName : null;
            if (string.IsNullOrEmpty(n)) continue;
            if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return p;
            if (partial == null && n.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) partial = p;
        }
        return partial;
    }

    /// A player by their player id (the number shown in ESP / Hydra).
    public PlayerControl GetPlayer(byte id)
    {
        foreach (var p in Players)
            if (p.PlayerId == id) return p;
        return null;
    }

    // ---- Output ----

    /// Prints to the console output (and the BepInEx log).
    public void Log(object value) => ScriptingPlugin.Output(ScriptEngine.Format(value));

    /// Shows an in-game notification (bottom-left, like Malum's messages). Only you see it.
    public void Notify(string message)
    {
        try { HudManager.Instance.Notifier.AddDisconnectMessage(message); }
        catch { Log(message); }
    }

    /// Sends a chat message as you (everyone sees it). Subject to the game's normal chat rate limit.
    public void Chat(string message)
    {
        if (Local == null) { Log("Chat: join a lobby first"); return; }
        Local.RpcSendChat(message);
    }

    // ---- Waiting ----

    /// `await Delay(2);` waits 2 seconds without freezing the game. Stop All cancels it.
    public Task Delay(float seconds)
    {
        if (float.IsNaN(seconds) || seconds <= 0f) return Task.CompletedTask;
        if (float.IsInfinity(seconds) || seconds > int.MaxValue / 1000f) return Task.Delay(Timeout.Infinite, ScriptEngine.StopToken); // until Stop All
        return Task.Delay(TimeSpan.FromSeconds(seconds), ScriptEngine.StopToken);
    }

    /// Cancelled when you press Stop All - pass it to your own waits/loops if needed.
    public CancellationToken StopToken => ScriptEngine.StopToken;

    /// In a coroutine: `yield return Wait(1.5f);`
    public ScriptWait Wait(float seconds) => new(seconds);

    /// In a coroutine: `yield return WaitUntil(() => InGame);`
    public ScriptWaitUntil WaitUntil(Func<bool> condition) => new(condition);

    /// Starts a coroutine (an IEnumerator method). Returning an IEnumerator from a script starts it too.
    public void StartCoroutine(IEnumerator routine) => ScriptCoroutines.Start(routine, "coroutine");
}
