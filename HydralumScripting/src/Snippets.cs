namespace HydralumScripting;

// Built-in examples, listed under "Examples" in the Saved tab (Run, Load into Editor, Save as My Script).
internal static class Snippets
{
    public static readonly (string name, string code)[] All =
    {
        ("Basics",
            "// Variables you create are kept for later runs (see the Variables tab). Reset Env clears them.\n" +
            "var me = Local;\n" +
            "var names = Players.Select(p => p.Data.PlayerName).ToList();\n" +
            "Log($\"You are {me.Data.PlayerName}, {names.Count} player(s) here\");\n" +
            "names\n"),

        ("Inspect LocalPlayer",
            "var p = Local;\n" +
            "Log($\"Name: {p.Data.PlayerName}  (id {p.PlayerId})\");\n" +
            "Log($\"Role: {p.Data.RoleType}  Dead: {p.Data.IsDead}\");\n" +
            "Log($\"Color id: {p.Data.DefaultOutfit.ColorId}  Hat: {p.Data.DefaultOutfit.HatId}\");\n" +
            "Log($\"Position: {p.transform.position}\");\n"),

        ("List players",
            "foreach (var p in Players)\n" +
            "    Log($\"{p.PlayerId}: {p.Data.PlayerName} - {p.Data.RoleType}{(p.Data.IsDead ? \" (dead)\" : \"\")}\");\n" +
            "Players.Count\n"),

        ("Find a player",
            "var target = FindPlayer(\"name here\");\n" +
            "if (target == null) Log(\"No player with that name\");\n" +
            "else Log($\"Found {target.Data.PlayerName} at {target.transform.position}\");\n"),

        ("Heart hat",
            "Local.RpcSetHat(\"hat_Heart\");\n"),

        ("Countdown (await)",
            "// await Delay(seconds) waits without freezing the game. Stop All cancels it.\n" +
            "for (int i = 3; i > 0; i--)\n" +
            "{\n" +
            "    Log($\"{i}...\");\n" +
            "    await Delay(1);\n" +
            "}\n" +
            "Log(\"Go!\");\n"),

        ("Countdown (coroutine)",
            "// A coroutine: return an IEnumerator and yield Wait(seconds). Stop All cancels it.\n" +
            "IEnumerator Countdown()\n" +
            "{\n" +
            "    for (int i = 5; i > 0; i--)\n" +
            "    {\n" +
            "        Log($\"{i}...\");\n" +
            "        yield return Wait(1);\n" +
            "    }\n" +
            "    Log(\"Done!\");\n" +
            "}\n" +
            "return Countdown();\n"),

        ("Countdown in chat (await)",
            "// Sends 3, 2, 1, Go! to chat, one per second (the game limits how fast you can chat).\n" +
            "for (int i = 3; i > 0; i--)\n" +
            "{\n" +
            "    Chat(i.ToString());\n" +
            "    await Delay(1.5f);\n" +
            "}\n" +
            "Chat(\"Go!\");\n"),

        ("Wait for the match to start",
            "// Waits (without freezing) until a match begins, then tells you your role.\n" +
            "IEnumerator WaitForMatch()\n" +
            "{\n" +
            "    yield return WaitUntil(() => InGame);\n" +
            "    Notify($\"Match started - you are {Local.Data.RoleType}\");\n" +
            "}\n" +
            "return WaitForMatch();\n"),

        ("Runtime error",
            "// Shows how errors are reported: the type, the message and the script line.\n" +
            "Log(\"About to fail...\");\n" +
            "PlayerControl nobody = null;\n" +
            "Log(nobody.PlayerId);\n"),
    };
}
