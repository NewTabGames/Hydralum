using UnityEngine;

namespace MalumMenu;

public static class GUIStylePreset
{
    private static GUIStyle _separator;
    private static GUIStyle _darkSeparator;
    private static GUIStyle _normalButton;
    private static GUIStyle _normalToggle;
    private static GUIStyle _tabButton;
    private static GUIStyle _tabTitle;
    private static GUIStyle _tabSubtitle;
    private static GUIStyle _hint;
    private static GUIStyle _rowLabel;
    private static GUIStyle _rowValue;
    private static GUIStyle _flatButton;
    private static Texture2D _flatButtonTex;

    public static GUIStyle Separator
    {
        get
        {
            if (_separator == null)
            {
                _separator = new GUIStyle(GUI.skin.box)
                {
                    normal = { background = Texture2D.whiteTexture },
                    margin = new RectOffset { top = 4, bottom = 4 },
                    padding = new RectOffset(),
                    border = new RectOffset()
                };
            }

            return _separator;
        }
    }

    public static GUIStyle DarkSeparator
    {
        get
        {
            if (_darkSeparator == null)
            {
                _darkSeparator = new GUIStyle(GUI.skin.box)
                {
                    normal = { background = Texture2D.grayTexture },
                    margin = new RectOffset { top = 4, bottom = 4 },
                    padding = new RectOffset(),
                    border = new RectOffset()
                };
            }

            return _darkSeparator;
        }
    }

    public static GUIStyle NormalButton
    {
        get
        {
            if (_normalButton == null)
            {
                _normalButton = new GUIStyle(GUI.skin.button)
                {
                    fontSize = 13
                };
            }

            return _normalButton;
        }
    }

    public static GUIStyle NormalToggle
    {
        get
        {
            if (_normalToggle == null)
            {
                _normalToggle = new GUIStyle(GUI.skin.toggle)
                {
                    fontSize = 13
                };
            }

            return _normalToggle;
        }
    }

    // Borderless button that only shows a background on hover (window close buttons). From upstream Malum v3.4.0.
    public static GUIStyle FlatButton
    {
        get
        {
            if (_flatButton == null)
            {
                var style = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter
                };

                var toggle = GUI.skin.toggle;
                style.normal.textColor = toggle.normal.textColor;
                style.hover.textColor = toggle.hover.textColor;

                _flatButtonTex = new Texture2D(1, 1)
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                _flatButtonTex.SetPixels(new[] { new Color(0.5f, 0.5f, 0.5f, 0.5f) });
                _flatButtonTex.Apply();
                style.hover.background = _flatButtonTex;

                _flatButton = style;
            }

            return _flatButton;
        }
    }

    public static GUIStyle TabButton
    {
        get
        {
            if (_tabButton == null)
            {
                _tabButton = new GUIStyle(GUI.skin.button)
                {
                    fontSize = 14,
                    fontStyle = FontStyle.Bold,
                };
            }

            return _tabButton;
        }
    }

    public static GUIStyle TabTitle
    {
        get
        {
            if (_tabTitle == null)
            {
                _tabTitle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 20,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft,
                };
            }

            return _tabTitle;
        }
    }

    public static GUIStyle TabSubtitle
    {
        get
        {
            if (_tabSubtitle == null)
            {
                _tabSubtitle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 16,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft,
                };
            }

            return _tabSubtitle;
        }
    }

    // Small greyed, word-wrapping caption for hints under a control (e.g. keybind notes)
    public static GUIStyle Hint
    {
        get
        {
            if (_hint == null)
            {
                _hint = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    wordWrap = true,
                    normal = { textColor = new Color(0.6f, 0.6f, 0.6f) }
                };
            }

            return _hint;
        }
    }

    // Text in a row next to buttons, centered vertically so it lines up with them
    public static GUIStyle RowLabel
    {
        get
        {
            if (_rowLabel == null)
            {
                _rowLabel = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    wordWrap = false,
                    clipping = TextClipping.Clip,
                    margin = GUI.skin.button.margin
                };
            }

            return _rowLabel;
        }
    }

    // The value between a row's < and > buttons
    public static GUIStyle RowValue
    {
        get
        {
            if (_rowValue == null)
            {
                _rowValue = new GUIStyle(RowLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = BaseNormalFont
                };
            }

            return _rowValue;
        }
    }

    // Base font sizes (at 1.0 scale), used by the Menu Scale slider
    public const int BaseSkinFont = 15;
    public const int BaseTabButtonFont = 14;
    public const int BaseTabTitleFont = 20;
    public const int BaseTabSubtitleFont = 16;
    public const int BaseNormalFont = 13;

    // Malum's private copy of the IMGUI skin. GUI.skin is one global object shared with HydraMenu, and
    // GUI.Window lays windows out after their function returns, in focus order - so if both menus resize
    // the shared skin's fonts, each menu's text changes size depending on which window is selected.
    // With its own copy, Malum never touches the global skin. GUI.skin resets to the default at the start of
    // every OnGUI, so each Malum OnGUI calls this before drawing; GUI.Window keeps the skin it was called with.
    private static GUISkin _menuSkin;
    private static bool _menuSkinFailed;

    public static void UseMenuSkin()
    {
        if (_menuSkin == null && !_menuSkinFailed)
        {
            try
            {
                // Non-generic Instantiate: the generic Instantiate<GUISkin> may not exist in the IL2CPP build.
                _menuSkin = Object.Instantiate((Object)GUI.skin).TryCast<GUISkin>();
                if (_menuSkin == null) throw new System.Exception("skin copy was null");
                _menuSkin.hideFlags = HideFlags.HideAndDontSave;
                _menuSkin.label.fontSize = _menuSkin.button.fontSize = _menuSkin.toggle.fontSize = BaseSkinFont;
            }
            catch (System.Exception ex)
            {
                _menuSkinFailed = true;
                _menuSkin = null;
                MalumMenu.Log?.LogWarning($"Could not copy the GUI skin, falling back to the shared one: {ex.Message}");
            }
        }

        if (_menuSkin != null)
        {
            MenuFonts.ApplyTo(_menuSkin);
            GUI.skin = _menuSkin;
        }
        else
        {
            GUI.skin.toggle.fontSize = GUI.skin.button.fontSize = GUI.skin.label.fontSize = BaseSkinFont;
        }
    }

    // Rescales the cached tab styles' font sizes (driven each frame from MenuUI.InitStyles)
    public static void ApplyFontScale(float scale)
    {
        TabButton.fontSize = Mathf.RoundToInt(BaseTabButtonFont * scale);
        TabTitle.fontSize = Mathf.RoundToInt(BaseTabTitleFont * scale);
        TabSubtitle.fontSize = Mathf.RoundToInt(BaseTabSubtitleFont * scale);
        NormalButton.fontSize = Mathf.RoundToInt(BaseNormalFont * scale);
        NormalToggle.fontSize = Mathf.RoundToInt(BaseNormalFont * scale);
    }
}
