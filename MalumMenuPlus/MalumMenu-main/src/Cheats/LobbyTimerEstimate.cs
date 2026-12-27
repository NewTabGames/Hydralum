using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace MalumMenu;

// Shows a "Closes in ~m:ss" estimate to NON-hosts, beside the "ROOM CODE" header in the lobby panel. The server only
// sends the real time remaining near the end (the game's red "Lobby will close" bar). Until then, a lobby joined
// through Find Game has a listing with its age, so: closes at ~ (listing seen - age) + standard lobby length.
// That can be several seconds off, so it switches to the real time as soon as the bar shows up.
// Drawn as our own quiet text (not the game's red "Lobby will close" bar, which also plays the warning sound).
// Limits: no estimate when joining by code (no listing) until the bar shows up, and the host's extensions can't be seen - a lobby older
// than the standard length has been extended, so it gets no estimate.
public static class LobbyTimerEstimate
{
    // How long a lobby stays open before the host extends it.
    public const float LobbyLengthSeconds = 600f;

    // Lobby ages from the Find Game list: game id -> (age in seconds, realtime when seen).
    private static readonly Dictionary<int, (float age, float seenAt)> ListingAges = new();

    private static float _closesAt = -1f;   // realtime the joined lobby should close, or -1 if unknown
    private static TextMeshPro _label;     // our text beside the ROOM CODE header
    private static string _labelText;

    [HarmonyPatch(typeof(GameContainer), nameof(GameContainer.SetupGameInfo))]
    public static class RecordListingAge
    {
        public static void Postfix(GameContainer __instance)
        {
            try
            {
                var listing = __instance != null ? __instance.gameListing : null;
                if (listing == null) return;
                if (ListingAges.Count > 500) ListingAges.Clear();
                ListingAges[listing.GameId] = (listing.Age, Time.realtimeSinceStartup);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameJoined))]
    public static class EstimateOnJoin
    {
        public static void Postfix()
        {
            _closesAt = -1f;
            try
            {
                var client = AmongUsClient.Instance;
                if (client == null || client.AmHost) return;
                if (!ListingAges.TryGetValue(client.GameId, out var seen)) return; // joined by code: no age known
                if (seen.age >= LobbyLengthSeconds) return; // already extended by the host: can't be estimated
                _closesAt = seen.seenAt - seen.age + LobbyLengthSeconds;
            }
            catch { }
        }
    }

    // The game's own countdown bar: this is the real time left.
    [HarmonyPatch(typeof(LobbyTimerExtensionUI), nameof(LobbyTimerExtensionUI.ShowLobbyTimer))]
    public static class SyncToRealTimer
    {
        public static void Postfix(int __0)
        {
            if (__0 > 0) _closesAt = Time.realtimeSinceStartup + __0;
        }
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.ExitGame))]
    public static class ClearOnExit
    {
        public static void Postfix() => _closesAt = -1f;
    }

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    public static class UpdateWhileInLobby
    {
        public static void Postfix()
        {
            try { UpdateLabel(); }
            catch { try { if (_label != null) _label.gameObject.SetActive(false); } catch { } }
        }
    }

    private static void UpdateLabel()
    {
        // GameStartManager.Instance must not be read outside the lobby: the game's singleton getter CREATES a blank
        // GameStartManager when none exists, which then throws NullReferenceException every frame for the rest of
        // the match and breaks every player's setup (spawned bodies stay invisible). InstanceExists only checks.
        var client = AmongUsClient.Instance;
        bool want = _closesAt > 0f && !MalumMenu.isPanicked && !StreamerMode.IsOn && LobbyBehaviour.Instance != null
                    && client != null && !client.AmHost && GameStartManager.InstanceExists;
        var gsm = want ? GameStartManager.Instance : null;
        want = want && gsm != null && gsm.GameRoomNameCode != null;
        if (!want)
        {
            if (_label != null && _label.gameObject.activeSelf) _label.gameObject.SetActive(false);
            return;
        }

        // Child of the "ROOM CODE" header text with the same rect, shifted right past the header's words: it then
        // shares the header's line exactly. (Measuring mesh bounds put it far above the panel in game.)
        var header = HeaderText(gsm);
        if (header == null)
        {
            if (_label != null && _label.gameObject.activeSelf) _label.gameObject.SetActive(false);
            return;
        }
        if (_label == null || _label.transform.parent != header.transform) CreateLabel(header);
        if (!_label.gameObject.activeSelf) _label.gameObject.SetActive(true);

        int remaining = Mathf.FloorToInt(_closesAt - Time.realtimeSinceStartup);
        string text;
        if (remaining > 0)
        {
            string color = remaining <= 60 ? "#FF5050" : remaining <= 120 ? "#FFD030" : "#FFFFFF";
            text = $"<color={color}>Closes in ~{remaining / 60}:{remaining % 60:00}</color>";
        }
        else text = "<color=#AAAAAA>Extended by host</color>";
        if (text != _labelText) { _labelText = text; _label.text = text; }

        // Where the header's own words end, in its rect's units, from its alignment and preferred width.
        float w = header.rectTransform.rect.width;
        float pw = header.GetPreferredValues(header.text).x;
        float start = header.horizontalAlignment switch
        {
            HorizontalAlignmentOptions.Center => (w - pw) * 0.5f,
            HorizontalAlignmentOptions.Right => w - pw - header.margin.z,
            _ => header.margin.x,
        };
        float x = start + pw + pw * 0.1f;
        var rt = _label.rectTransform;
        if (Mathf.Abs(rt.anchoredPosition.x - x) > 0.0001f) rt.anchoredPosition = new Vector2(x, 0f);
    }

    private static TMP_Text HeaderText(GameStartManager gsm) =>
        gsm.RoomCodeHeader != null ? gsm.RoomCodeHeader.GetComponentInChildren<TMP_Text>() : null;

    private static void CreateLabel(TMP_Text header)
    {
        if (_label != null) Object.Destroy(_label.gameObject);
        var go = new GameObject("MalumLobbyCloseEstimate");
        go.layer = header.gameObject.layer;
        go.transform.SetParent(header.transform, false);

        var t = go.AddComponent<TextMeshPro>();
        var rt = t.rectTransform;
        rt.anchorMin = Vector2.zero;            // same rect as the header...
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;
        rt.pivot = header.rectTransform.pivot;
        rt.anchoredPosition = Vector2.zero;     // ...moved right in UpdateLabel
        rt.localPosition = new Vector3(rt.localPosition.x, rt.localPosition.y, 0f);
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one;

        t.font = header.font;
        t.fontSharedMaterial = header.fontSharedMaterial;
        t.enableAutoSizing = false;
        t.fontStyle = FontStyles.Normal;
        t.fontSize = header.fontSize * 0.7f;
        t.enableWordWrapping = false;
        t.overflowMode = TextOverflowModes.Overflow;
        t.horizontalAlignment = HorizontalAlignmentOptions.Left;
        t.verticalAlignment = header.verticalAlignment;
        t.margin = Vector4.zero;
        t.richText = true;

        var mine = go.GetComponent<MeshRenderer>();
        var theirs = header.GetComponent<MeshRenderer>();
        if (mine != null && theirs != null)
        {
            mine.sortingLayerID = theirs.sortingLayerID;
            mine.sortingOrder = theirs.sortingOrder + 1;
        }
        _label = t;
        _labelText = null;
    }
}
