using UnityEngine;

namespace MalumMenu;

public static class WindowControls
{
    // The small "✕" in a pop-out window's top-right corner (upstream Malum v3.4.0). Call it first inside the
    // window function, with the window's current width. Returns true when clicked.
    public static bool CloseButton(float windowWidth)
    {
        var buttonSize = new Vector2(40f, 15f);
        var buttonRect = new Rect(new Vector2(windowWidth - buttonSize.x, 2f), buttonSize);
        return GUI.Button(buttonRect, "✕", GUIStylePreset.FlatButton);
    }
}
