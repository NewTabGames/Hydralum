using UnityEngine;

namespace MalumMenu;

public static class TracersHandler
{
    // Draws a tracer from LocalPlayer to another player.
    // Drawing a tracer (even an invisible one) touches several game objects per player per frame, which makes
    // memory. Once every player tracer option has been off for a second (long enough to clear the lines), stop.
    private static float _playerTracersOffSince = -1f;

    public static void DrawPlayerTracer(PlayerPhysics playerPhysics)
    {
        if (CheatToggles.tracersCrew || CheatToggles.tracersImps || CheatToggles.tracersGhosts) _playerTracersOffSince = -1f;
        else if (_playerTracersOffSince < 0f) _playerTracersOffSince = UnityEngine.Time.unscaledTime;
        else if (UnityEngine.Time.unscaledTime - _playerTracersOffSince > 1f) return;

        try
        {
            // Guard against a disconnecting/half-torn-down player: without this the body below throws an
            // NRE every frame (caught, but the constant throw/catch churn feeds GC and the frame stutter).
            if (playerPhysics == null || playerPhysics.myPlayer == null || playerPhysics.myPlayer.Data == null
                || playerPhysics.myPlayer.Data.Role == null || PlayerControl.LocalPlayer == null)
                return;

            var color = Color.clear; // All tracers are invisible by default

            // Suppress tracers while in the lobby when the option is on - they still draw (as clear) so any
            // existing line is cleared, but no color is assigned.
            if (!(CheatToggles.hideTracersInLobby && Utils.isLobby))
            {
            if (!playerPhysics.myPlayer.Data.IsDead)
            {
                if (CheatToggles.tracersCrew && !playerPhysics.myPlayer.Data.Role.IsImpostor ||
                    CheatToggles.tracersImps && playerPhysics.myPlayer.Data.Role.IsImpostor)
                {
                    if (CheatToggles.distanceBasedTracers)
                    {
                        color = GetDistanceBasedColor(playerPhysics.myPlayer.transform.position);
                    }
                    else if (CheatToggles.colorBasedTracers)
                    {
                        color = playerPhysics.myPlayer.Data.Color; // Color-Based Tracer
                    }
                    else
                    {
                        color = playerPhysics.myPlayer.Data.Role.TeamColor; // Team-Based Tracer
                    }
                }
            }
            else
            {
                if (CheatToggles.tracersGhosts)
                {
                    if (CheatToggles.distanceBasedTracers)
                    {
                        color = GetDistanceBasedColor(playerPhysics.myPlayer.transform.position);
                    }
                    else if (CheatToggles.colorBasedTracers)
                    {
                        color = playerPhysics.myPlayer.Data.Color; // Color-Based Tracer
                    }
                    else
                    {
                        color = Palette.White; // Ghost Tracer (White)
                    }
                }
            }
            }

            // Draw tracer between the player and LocalPlayer using the right color
            Utils.DrawTracer(playerPhysics.myPlayer.gameObject, PlayerControl.LocalPlayer.gameObject, color);
        } catch { }
    }

    // Draws a tracer LocalPlayer to a dead body. Only draws tracers for unreported dead bodies.
    public static void DrawBodyTracer(DeadBody deadBody)
    {
        try
        {
            if (deadBody == null || !PlayerControl.LocalPlayer) return;

            var color = Color.clear; // All tracers are invisible by default

            if (CheatToggles.tracersBodies && !(CheatToggles.hideTracersInLobby && Utils.isLobby))
            {
                if (CheatToggles.distanceBasedTracers)
                {
                    color = GetDistanceBasedColor(deadBody.transform.position);
                }
                else if (CheatToggles.colorBasedTracers)
                {
                    var playerInfo = GameData.Instance?.GetPlayerById(deadBody.ParentId);
                    color = playerInfo != null ? playerInfo.Color : Color.yellow; // Color-Based Tracer
                }
                else
                {
                    color = Color.yellow; // Dead Body Tracer (Yellow)
                }
            }

            // Draw tracer between the dead body and LocalPlayer using the right color
            Utils.DrawTracer(deadBody.gameObject, PlayerControl.LocalPlayer.gameObject, color);
        }
        catch { }
    }

    // Gets a color based on the distance between the LocalPlayer and a target position.
    // Closer distances are red, medium distances are yellow, and farther distances are green.
    private static Color GetDistanceBasedColor(Vector3 targetPosition)
    {
        if (!PlayerControl.LocalPlayer) return Color.white;

        const float maxDistance = 20f; // Green at 20+ units
        const float minDistance = 2f;  // Red at 2 units or fewer

        var distance = Vector3.Distance(targetPosition, PlayerControl.LocalPlayer.transform.position);
        var normalized = Mathf.InverseLerp(minDistance, maxDistance, distance);

        // Interpolate: Red (close) -> Yellow (medium) -> Green (far)
        return normalized < 0.5f
            ? Color.Lerp(Color.red, Color.yellow, normalized * 2f)
            : Color.Lerp(Color.yellow, Color.green, (normalized - 0.5f) * 2f);
    }
}
