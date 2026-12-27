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
    // The points are only rebuilt when the radius changes: otherwise the finished circle just moves with its player
    private sealed class Circle
    {
        public LineRenderer Line;
        public GameObject Obj;
        public Transform Transform;
        public float Radius = -1f;
        public Color Color;
        public bool Shown = true;
    }

    private static readonly Dictionary<byte, Circle> _circles = new();
    // Reused every frame
    private static readonly Dictionary<byte, PlayerControl> _real = new();
    private static readonly HashSet<byte> _seen = new();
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
        var real = _real;
        real.Clear();
        foreach (var p in PlayerControl.AllPlayerControls)
        {
            if (p == null) continue;
            if (!real.TryGetValue(p.PlayerId, out var have) || have == null || p.NetId < have.NetId) real[p.PlayerId] = p;
        }

        var seen = _seen;
        seen.Clear();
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

            var circle = CircleFor(player.PlayerId);
            if (circle == null) continue;
            seen.Add(player.PlayerId);

            bool impostor = player.Data.Role != null && player.Data.Role.IsImpostor;
            var c = impostor ? ImpostorColor : CrewColor;
            var color = new Color(c.r, c.g, c.b, alpha);
            if (circle.Color != color)
            {
                circle.Color = color;
                circle.Line.startColor = color;
                circle.Line.endColor = color;
            }

            if (Mathf.Abs(circle.Radius - radius) > 0.001f)
            {
                circle.Radius = radius;
                for (int i = 0; i < Segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / Segments;
                    circle.Line.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f));
                }
            }

            Vector3 center = player.transform.position;
            circle.Transform.position = new Vector3(center.x, center.y, -1f);
            circle.Obj.layer = player.gameObject.layer;
            Show(circle, true);
        }
        real.Clear();   // don't hold on to players after they leave

        foreach (var kv in _circles)
            if (!seen.Contains(kv.Key)) Show(kv.Value, false);
    }

    private static void Show(Circle circle, bool show)
    {
        if (circle.Shown == show || circle.Obj == null) return;
        circle.Obj.SetActive(show);
        circle.Shown = show;
    }

    private static void HideAll()
    {
        if (_circles.Count == 0) return;
        foreach (var kv in _circles)
            Show(kv.Value, false);
    }

    private static Circle CircleFor(byte playerId)
    {
        // Scene changes destroy the objects: make a new one then
        if (_circles.TryGetValue(playerId, out var existing) && existing.Line != null) return existing;

        try
        {
            var go = new GameObject($"MalumVisionRange{playerId}");
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = Segments;
            line.startWidth = LineWidth;
            line.endWidth = LineWidth;
            // The same game material the tracers use (Utils.DrawTracer)
            line.material = DestroyableSingleton<HatManager>.Instance.PlayerMaterial;
            var circle = new Circle { Line = line, Obj = go, Transform = go.transform };
            _circles[playerId] = circle;
            return circle;
        }
        catch (System.Exception ex)
        {
            MalumMenu.Log?.LogWarning($"Vision Range ESP couldn't make its circle: {ex.Message}");
            return null;
        }
    }
}
