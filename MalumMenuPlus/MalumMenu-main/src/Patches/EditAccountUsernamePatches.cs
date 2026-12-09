using HarmonyLib;

namespace MalumMenu;

// When you create a NEW / guest account, the username you choose becomes your friend code. We hook
// EditAccountUsername.SaveUsername with a Harmony prefix and overwrite the username text with a custom value
// right before it is saved.
//
// Limitations (shown to the user in the UI): this only fires on the new-account username screen, so it does
// nothing on an established Steam/Epic account, and other players can't see a guest account's friend code in
// game. It is genuinely "new/guest accounts only".
[HarmonyPatch(typeof(EditAccountUsername), nameof(EditAccountUsername.SaveUsername))]
public static class EditAccountUsername_SaveUsername
{
    public static void Prefix(EditAccountUsername __instance)
    {
        try
        {
            if (!CheatToggles.useCustomFriendCode || __instance == null || __instance.UsernameText == null) return;

            // SAFETY: only ever touch a brand-new / guest account that is choosing its code for the first
            // time. An account that already has a friend code is established (real Steam/Epic account), and
            // overwriting its username there would rename the player's own account - never do that. This
            // guard: bail when EOSManager already reports a friend code (i.e. an established account).
            if (EOSManager.Instance == null || !string.IsNullOrWhiteSpace(EOSManager.Instance.FriendCode)) return;

            // The in-game text box only lets you type plain letters/digits, but the account server is what
            // really decides what a friend code may contain - e.g. it takes TextMeshPro tags such as <#F00>,
            // which colors the code. So send the entry exactly as typed (case and symbols kept) and let the
            // server accept or reject it; a rejection just shows the game's normal error and changes nothing.
            string code = CheatToggles.customFriendCode ?? "";
            if (string.IsNullOrWhiteSpace(code) || code.Length > 32) return;

            __instance.UsernameText.SetText(code);
        }
        catch { }
    }
}

// Diagnostics for the custom friend code: the game only logs "Bad Request (400)" when the account server
// refuses a code, which hides the actual reason. While the custom friend code toggle is on, these patches
// print what was sent and the server's raw answer to the Malum console, so the server's rules can be read
// instead of guessed.
[HarmonyPatch(typeof(FriendsListManager), nameof(FriendsListManager.SetFriendCode))]
public static class FriendsListManager_SetFriendCode
{
    public static bool logNextPost;

    public static void Prefix(string username)
    {
        if (!CheatToggles.useCustomFriendCode) return;
        logNextPost = true;
        try { ConsoleUI.Log($"Friend code: sending \"{username}\" ({(username ?? "").Length} characters)"); } catch { }
    }
}

[HarmonyPatch(typeof(FriendsListManager), nameof(FriendsListManager.Post))]
public static class FriendsListManager_Post
{
    public static void Prefix(string endpoint, string jsonContent)
    {
        if (!FriendsListManager_SetFriendCode.logNextPost) return;
        FriendsListManager_SetFriendCode.logNextPost = false;
        try { ConsoleUI.Log($"Friend code: POST {endpoint} body {jsonContent}"); } catch { }
    }
}

// The response handler is a compiler-generated closure whose class name changes between game versions, so it
// is looked up by shape: a nested type of FriendsListManager with a "SetFriendCode" lambda taking the raw
// response string. If it can't be found the patch is skipped.
[HarmonyPatch]
public static class FriendsListManager_SetFriendCodeResponse
{
    private static System.Reflection.MethodBase _target;

    private static System.Reflection.MethodBase FindTarget()
    {
        try
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.DeclaredOnly;

            foreach (var nested in typeof(FriendsListManager).GetNestedTypes(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                foreach (var method in nested.GetMethods(flags))
                {
                    if (!method.Name.Contains("SetFriendCode")) continue;
                    var parameters = method.GetParameters();
                    if (parameters.Length == 3 && parameters[1].ParameterType == typeof(long) && parameters[2].ParameterType == typeof(string))
                        return method;
                }
            }
        }
        catch { }

        return null;
    }

    public static bool Prepare()
    {
        _target = FindTarget();
        return _target != null;
    }

    public static System.Reflection.MethodBase TargetMethod() => _target;

    public static void Prefix(long __1, string __2)
    {
        if (!CheatToggles.useCustomFriendCode) return;
        try { ConsoleUI.Log($"Friend code: server answered {__1}: {__2}"); } catch { }
    }
}
