using System.Collections.Generic;

namespace HydralumScripting;

// The Help tab's content, as blocks the console lays out (see ScriptingConsoleUI.DrawHelp): titles, short
// paragraphs, two-column rows (name | what it does) and code examples drawn with the editor's colours.
internal enum HelpKind { Title, Text, Row, Code, Note, Gap }

internal readonly struct HelpBlock
{
    public readonly HelpKind Kind;
    public readonly string A, B;
    public HelpBlock(HelpKind kind, string a, string b = null) { Kind = kind; A = a; B = b; }
}

internal static class HelpText
{
    private const string C = "<color=#DCDCAA>"; // inline code
    private const string X = "</color>";

    private static HelpBlock Title(string t) => new(HelpKind.Title, t);
    private static HelpBlock Text(string t) => new(HelpKind.Text, t);
    private static HelpBlock Row(string name, string what) => new(HelpKind.Row, name, what);
    private static HelpBlock Code(string code) => new(HelpKind.Code, code);
    private static HelpBlock Note(string t) => new(HelpKind.Note, t);
    private static readonly HelpBlock Gap = new(HelpKind.Gap, null);

    public static readonly List<HelpBlock> Blocks = new()
    {
        Title("Quick start"),
        Text("1.  Write C# in the " + C + "Console" + X + " tab."),
        Text("2.  Press " + C + "Compile & Run" + X + ". It's the only way to run code."),
        Text("3.  Read what it printed in the output under the editor."),
        Note("Your code saves by itself and is still there next time you open the console."),
        Gap,

        Title("Good to know"),
        Row("Variables stay", "Anything you declare, like " + C + "var me = Local;" + X + ", is kept for your next run. The Variables tab lists them."),
        Row("Reset Env", "Forgets every variable and function you declared."),
        Row("Stop All", "Stops every script that is still waiting or looping."),
        Row("Last line without ;", "Its value is printed as the Result. Try " + C + "Players.Count" + X + " on its own."),
        Gap,

        Title("Helpers you can use"),
        Row("Local", "You (your own player)."),
        Row("Players", "Everyone in the lobby or match."),
        Row("FindPlayer(\"name\")", "A player by name: the exact name, or else the first name that contains it."),
        Row("GetPlayer(id)", "A player by their player id (the # number)."),
        Row("IsHost  InLobby  InGame", "true / false."),
        Row("Ship", "The current map (nothing while in the lobby)."),
        Row("Hud", "The game's on-screen HUD."),
        Row("Log(value)", "Print something to the output."),
        Row("Notify(\"text\")", "A pop-up message only you see."),
        Row("Chat(\"text\")", "Send a chat message as you. Everyone sees it, and the game limits how fast you can chat."),
        Gap,

        Title("Example"),
        Code("foreach (var p in Players)\n    Log($\"{p.PlayerId}: {p.Data.PlayerName}\");\n\nNotify($\"There are {Players.Count} players here\");"),
        Gap,

        Title("Waiting (without freezing the game)"),
        Text("A loop that never waits freezes the game, and nothing can stop it. Always wait inside a loop:"),
        Code("for (int i = 3; i > 0; i--)\n{\n    Log(i);\n    await Delay(1);   // wait 1 second\n}\nLog(\"Go!\");"),
        Row("await Delay(2);", "Wait 2 seconds. Stop All cancels the wait."),
        Row("StopToken", "For your own loops: " + C + "while (!StopToken.IsCancellationRequested) { ... }" + X),
        Gap,
        Text("Or use a coroutine - a function that pauses with " + C + "yield return" + X + ":"),
        Code("IEnumerator Ticker()\n{\n    while (true)\n    {\n        Log(\"tick\");\n        yield return Wait(2);   // every 2 seconds\n    }\n}\nStartCoroutine(Ticker());"),
        Row("yield return Wait(1);", "Pause for 1 second."),
        Row("yield return WaitUntil(() => InGame);", "Pause until something is true."),
        Row("yield return null;", "Pause until the next frame."),
        Row("StartCoroutine(...)", "Start a coroutine. It keeps running until it ends or you press Stop All."),
        Note("The status next to the tabs shows how many scripts are running."),
        Gap,

        Title("Editor keys"),
        Row("Arrows", "Move. Hold Ctrl to jump by word, Shift to select."),
        Row("Home / End", "Start / end of the line. With Ctrl: start / end of the code."),
        Row("PageUp / PageDown", "Move a page."),
        Row("Ctrl+Backspace / Ctrl+Delete", "Delete a whole word."),
        Row("Tab / Shift+Tab", "Indent / unindent (works on several selected lines)."),
        Row("Ctrl+] / Ctrl+[", "Indent / unindent too - use these if Shift+Tab opens the Steam overlay."),
        Row("Ctrl+A", "Select all."),
        Row("Ctrl+C / Ctrl+X / Ctrl+V", "Copy / cut / paste."),
        Row("Ctrl+Z / Ctrl+Y", "Undo / redo."),
        Row("Ctrl+/", "Comment or uncomment the selected lines."),
        Row("Esc", "Stop typing (or click anywhere outside the editor)."),
        Row("Double / triple click", "Select a word / a line."),
        Note("While you type, your keys don't walk your character or trigger menu keybinds. Drag the bar under the editor to change its size, and the ◢ in the bottom-right corner to resize the window."),
        Gap,

        Title("Saving scripts"),
        Row("Save (Console tab)", "Saves the editor's code. The first time it asks for a name; after that it saves back to the same script."),
        Row("Saved tab", "Every script you saved. Click one to see it, double-click to open it in the editor."),
        Row("Run", "Runs the saved file as it is right now - no need to open it first."),
        Row("Load into Editor", "Opens it in the Console tab so you can change it. Ctrl+Z there brings back what you had before."),
        Row("Save Editor Here", "Writes the editor's code into that script (asks for a second click if it's a different script)."),
        Row("Rename / Delete", "Delete asks for a second click, and keeps a copy in the Scripts/.deleted folder."),
        Row("Copy Code / New from Clipboard", "Share scripts: copy one to send it, or save code someone sent you."),
        Row("Notepad / Open Folder", "Edit a script outside the game. If it's open in the editor and you haven't changed it there, it reloads by itself when you save in Notepad."),
        Note("Scripts are plain .cs files in BepInEx/config/Hydralum/Scripts."),
        Gap,

        Title("Examples"),
        Text("Ready-made scripts are listed under " + C + "Examples" + X + " in the Saved tab. " + C + "Run" + X + " one as it is, " +
             C + "Load into Editor" + X + " to try changes (Ctrl+Z brings your code back), or " + C + "Save as My Script" + X + " to keep your own copy."),
        Gap,

        Title("Already imported"),
        Text(string.Join(", ", ScriptEngine.DefaultImports)),
        Text("Game classes such as " + C + "PlayerControl" + X + ", " + C + "ShipStatus" + X + ", " + C + "HudManager" + X + " and " + C + "AmongUsClient" + X +
             " work directly, and so do the MalumMenu and Hydra classes. Add " + C + "using" + X + " lines at the top for anything else."),
        Note("System and UnityEngine both have Random and Object, so write UnityEngine.Random / System.Random (and UnityEngine.Object) in full."),
        Note("Advanced: if you hook an async function into something the game calls later (a button, an event), code after its await may run off the main thread - don't touch the game there."),
    };
}
