using System.Collections.Generic;
using UnityEngine;

namespace MalumMenu;

// Vision Range ESP: an outlined circle around every other living player (not dummies) showing how far they can see - blue for
// crewmates, red for impostors (their vision setting is separate). The radius is the game's own
// ShipStatus.CalculateLightRadius for that player, the same number their light uses, so it follows the lobby's
// Crewmate/Impostor Vision settings and shrinks for crewmates while Lights are sabotaged.
// Centred on the player's body (transform.position), not GetTruePosition, which is their feet and put the circle
// visibly low. Drawn as a thin line (like the tracers) rather than a filled disc, which buried the map in colour.
// Only in a game (the lobby has no vision limit). Drawn in the world, so it zooms with the camera.
public static class VisionRangeEsp
{
    private static readonly Dictionary<byte, LineRenderer> _circles = new();
    private const int Segments = 72;
    private const float LineWidth = 0.04f;

    private static readonly Color CrewColor = new Color(0.15f, 0.45f, 1f);
    private static readonly Color ImpostorColor = new Color(1f, 0.15f, 0.15f);

    // Called every frame from MenuUI.Update
    public static void Update()
    {
        bool on = CheatToggles.visionRangeEsp && !MalumMenu.isPanicked;
        var ship = ShipStatus.Instance;
        if (!on || ship == null || PlayerControl.AllPlayerControls == null || MeetingHud.Instance != null || ExileController.Instance != null)
        {
            HideAll();
            return;
        }

        float alpha = Mathf.Clamp(CheatToggles.visionRangeOpacity, 5, 100) / 100f;
        // The real body for each player id. A host's dummies (Hydra) are extra bodies sharing a real player's id;
        // the real one is the oldest (lowest net id: dummies are always spawned after their player).
        var real = new Dictionary<byte, PlayerControl>();
        foreach (var p in PlayerControl.AllPlayerControls)
        {
            if (p == null) continue;
            if (!real.TryGetValue(p.PlayerId, out var have) || have == null || p.NetId < have.NetId) real[p.PlayerId] = p;
        }

        var seen = new HashSet<byte>();
        foreach (var player in PlayerControl.AllPlayerControls)
        {
            if (player == null || player.Data == null || player.Data.IsDead || player.Data.Disconnected) continue;
            // No ring for us (we know our own vision) or for dummies
            if (player == PlayerControl.LocalPlayer || player.PlayerId == PlayerControl.LocalPlayer?.PlayerId) continue;
            if (!real.TryGetValue(player.PlayerId, out var realBody) || realBody != player) continue;

            float radius;
            try { radius = ship.CalculateLightRadius(player.Data); }
            catch { continue; }
            if (radius <= 0.01f) continue;

            var line = CircleFor(player.PlayerId);
            if (line == null) continue;
            seen.Add(player.PlayerId);

            bool impostor = player.Data.Role != null && player.Data.Role.IsImpostor;
            var c = impostor ? ImpostorColor : CrewColor;
            var color = new Color(c.r, c.g, c.b, alpha);
            line.startColor = color;
            line.endColor = color;

            Vector3 center = player.transform.position;
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * Mathf.PI * 2f / Segments;
                line.SetPosition(i, new Vector3(center.x + Mathf.Cos(angle) * radius, center.y + Mathf.Sin(angle) * radius, -1f));
            }
            line.gameObject.layer = player.gameObject.layer;
            if (!line.gameObject.activeSelf) line.gameObject.SetActive(true);
        }

        foreach (var kv in _circles)
            if (!seen.Contains(kv.Key) && kv.Value != null && kv.Value.gameObject.activeSelf)
                kv.Value.gameObject.SetActive(false);
    }

    private static void HideAll()
    {
        if (_circles.Count == 0) return;
        foreach (var kv in _circles)
            if (kv.Value != null && kv.Value.gameObject.activeSelf)
                kv.Value.gameObject.SetActive(false);
    }

    private static LineRenderer CircleFor(byte playerId)
    {
        // Scene changes destroy the objects: make a new one then
        if (_circles.TryGetValue(playerId, out var existing) && existing != null) return existing;

        try
        {
            var go = new GameObject($"MalumVisionRange{playerId}");
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = true;
            line.positionCount = Segments;
            line.startWidth = LineWidth;
            line.endWidth = LineWidth;
            // The same game material the tracers use (Utils.DrawTracer)
            line.material = DestroyableSingleton<HatManager>.Instance.PlayerMaterial;
            _circles[playerId] = line;
            return line;
        }
        catch (System.Exception ex)
        {
            MalumMenu.Log?.LogWarning($"Vision Range ESP couldn't make its circle: {ex.Message}");
            return null;
        }
    }
}
