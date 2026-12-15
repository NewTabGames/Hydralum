using UnityEngine;

namespace MalumMenu;

public class RolesUI : MonoBehaviour
{
    public static int windowHeight = 100;
    public static int windowWidth = 450;
    public static Rect windowRect;

    private Vector2 _scrollPosition = Vector2.zero;

    private void Start()
    {
        // Instantiate 2D area of RolesUI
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
        if (!CheatToggles.showRolesMenu || !(MenuUI.isGUIActive || keepOpen) || MalumMenu.isPanicked) return;

        UIHelpers.ApplyUIColor();

        var prevMatrix = GUI.matrix;
        float scale = CheatToggles.GetWindowScale("Roles");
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
        windowRect = GUI.Window((int)WindowId.RolesUI, windowRect, (GUI.WindowFunction)RolesWindow, "Assign Roles");
        GUI.color = prevOpacityColor;
        GUI.matrix = prevMatrix;
    }

    private void RolesWindow(int windowID)
    {
        try
        {
            if (WindowControls.CloseButton(windowRect.width)) CheatToggles.showRolesMenu = false;

            GUILayout.BeginVertical();

            _scrollPosition = GUILayout.BeginScrollView(_scrollPosition, false, true);

            var allControls = PlayerControl.AllPlayerControls;
            if (allControls != null)
            {
                foreach(PlayerControl player in allControls)
                {
                    if (!player || player.Data == null || player.Data.Role == null || string.IsNullOrEmpty(player.Data.PlayerName) || player != PlayerControl.LocalPlayer) continue;

                    GUILayout.BeginHorizontal();

                    GUILayout.Label($"<color=#{ColorUtility.ToHtmlStringRGB(player.Data.Color)}>{player.Data.PlayerName}</color>", GUILayout.Width(140f));
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"{CheatToggles.forcedRole}");
                    GUILayout.FlexibleSpace();

                    if (GUILayout.Button("Reset", GUILayout.Width(80f)))
                    {
                        CheatToggles.forcedRole = null;
                    }
                    if (GUILayout.Button("Assign", GUILayout.Width(80f)))
                    {
                        CheatToggles.forceRole = true;
                    }

                    GUILayout.EndHorizontal();
                    GUILayout.EndHorizontal();
                }
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.Label("Roles will be assigned on next game start");
        }
        catch { }

        GUI.DragWindow();
    }
}
