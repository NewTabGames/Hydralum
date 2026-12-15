using UnityEngine;
using Il2CppSystem.Collections.Generic;

namespace MalumMenu;

public class ProtectUI : MonoBehaviour
{
    public static int windowHeight = 300;
    public static int windowWidth = 500;
    public static Rect windowRect;

    private Vector2 _scrollPosition = Vector2.zero;
    public static List<PlayerControl> playersToProtect = new();
    private bool _keepEveryoneProtected;

    private void Start()
    {
        // Instantiate 2D area of ProtectUI
        windowRect = new(
            Screen.width / 2f - windowWidth / 2f,
            Screen.height / 2f - windowHeight / 2f,
            windowWidth,
            windowHeight
        );
    }

    private void OnGUI()
    {
        // Malum's own skin copy: font sizes never leak to/from HydraMenu (see GUIStylePreset.UseMenuSkin).
        GUIStylePreset.UseMenuSkin();

        bool keepOpen = MalumMenu.menuKeepSubwindowsOpen?.Value ?? false;
        if (!CheatToggles.showProtectMenu || !(MenuUI.isGUIActive || keepOpen) || MalumMenu.isPanicked) return;

        UIHelpers.ApplyUIColor();

        var prevMatrix = GUI.matrix;
        float scale = CheatToggles.GetWindowScale("Protect");
        GUIUtility.ScaleAroundPivot(new Vector2(scale, scale), windowRect.position);
        // Menu Opacity (Config tab) applies to the pop-up windows too.
        var prevOpacityColor = GUI.color;
        GUI.color = new Color(prevOpacityColor.r, prevOpacityColor.g, prevOpacityColor.b, prevOpacityColor.a * MenuUI.uiOpacity);
        // Solid backdrop (like the main menu): Unity's own window texture is see-through, so without it 100%
        // opacity still showed the game behind the window.
        var prevPanelBg = GUI.backgroundColor;
        GUI.backgroundColor = Color.white;
        GUI.Box(windowRect, GUIContent.none, MenuUI.MenuPanelStyle);
        GUI.backgroundColor = prevPanelBg;
        windowRect = GUI.Window((int)WindowId.ProtectUI, windowRect, (GUI.WindowFunction)ProtectWindow, "Protect Players");
        GUI.color = prevOpacityColor;
        GUI.matrix = prevMatrix;
    }

    private void ProtectWindow(int windowID)
    {
        try
        {
            if (WindowControls.CloseButton(windowRect.width)) CheatToggles.showProtectMenu = false;

            GUILayout.BeginVertical();

            _scrollPosition = GUILayout.BeginScrollView(_scrollPosition, false, true);

            var allControls = PlayerControl.AllPlayerControls;
            if (allControls != null)
            {
                foreach (var player in allControls)
                {
                    if (player == null || player.Data == null || player.Data.Role == null || string.IsNullOrEmpty(player.Data.PlayerName))
                    {
                        if (player != null && playersToProtect.Contains(player))  // Ensure to remove invalid players from the list
                        {
                            playersToProtect.Remove(player);
                        }

                        continue;
                    }

                    GUILayout.BeginHorizontal();

                    GUILayout.Label($"<color=#{ColorUtility.ToHtmlStringRGB(player.Data.Color)}>{player.Data.PlayerName}</color>", GUILayout.Width(140f));

                    if (player.protectedByGuardianId == -1)
                    {
                        GUILayout.Label("<color=#FF0000>Unprotected</color>", GUILayout.Width(135));
                    }
                    else
                    {
                        NetworkedPlayerInfo guardianInfo = GameData.Instance?.GetPlayerById((byte)player.protectedByGuardianId);
                        string guardianName = guardianInfo?._object?.Data?.PlayerName ?? $"ID {player.protectedByGuardianId}";
                        string guardianColor = guardianInfo != null ? ColorUtility.ToHtmlStringRGB(guardianInfo.Color) : "00FF00";
                        GUILayout.Label($"<color=#00FF00>Protected</color> by <color=#{guardianColor}>{guardianName}</color>", GUILayout.Width(135));
                    }

                    if (GUILayout.Button("Protect", GUIStylePreset.NormalButton) && Utils.isHost && !Utils.isLobby && PlayerControl.LocalPlayer != null)
                    {
                        int colorId = player.cosmetics != null ? player.cosmetics.ColorId : 0;
                        PlayerControl.LocalPlayer.RpcProtectPlayer(player, colorId);
                    }

                    var keepProtected = playersToProtect.Contains(player);
                    keepProtected = GUILayout.Toggle(keepProtected, "Keep protected", GUIStylePreset.NormalToggle);

                    if (keepProtected && !playersToProtect.Contains(player))
                    {
                        playersToProtect.Add(player);
                    }
                    else if (!keepProtected && playersToProtect.Contains(player))
                    {
                        playersToProtect.Remove(player);
                    }

                    GUILayout.EndHorizontal();
                }
            }

            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();

            if (GUILayout.Button("Protect Everyone") && Utils.isHost && !Utils.isLobby && PlayerControl.LocalPlayer != null && allControls != null)
            {
                foreach (var player in allControls)
                {
                    if (player != null)
                    {
                        int colorId = player.cosmetics != null ? player.cosmetics.ColorId : 0;
                        PlayerControl.LocalPlayer.RpcProtectPlayer(player, colorId);
                    }
                }
            }

            GUILayout.FlexibleSpace();

            _keepEveryoneProtected = GUILayout.Toggle(_keepEveryoneProtected, "Keep Everyone Protected");

            if (_keepEveryoneProtected && allControls != null)
            {
                foreach (var player in allControls)
                {
                    if (player != null && !playersToProtect.Contains(player))
                    {
                        playersToProtect.Add(player);
                    }
                }
            }
            else
            {
                if (allControls != null && allControls.Count == playersToProtect.Count)  // Only clear the list if all players were being kept protected
                {
                    playersToProtect.Clear();
                }
            }

            GUILayout.EndHorizontal();

            GUILayout.EndVertical();
        }
        catch { }

        GUI.DragWindow();
    }
}
