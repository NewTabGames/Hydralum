using UnityEngine;

namespace MalumMenu;

public class PhysicsTab : ITab
{
    public string name => "Stuff";

    private Vector2 scrollPos;

    private static readonly (string left, string right)[] Rules =
    {
        ("NO LAUGHING", "NO EXERCISE"),
        ("NO SINGING", "NO FRIENDS"),
        ("NO PLANTS", "NO PETS"),
        ("NO MUSIC", "NO FUN"),
        ("NO BOOKS", "NO HEALTHY FOOD")
    };

    public void Draw()
    {
        GUILayout.Label("Stuff", GUIStylePreset.TabSubtitle);
        GUILayout.Label("Shoutout Cyberleek", GUIStylePreset.Hint);
        GUILayout.Label("Happy Birthday to MSF_Steamy. 12/24", GUIStylePreset.Hint);
        GUILayout.Space(6);

        scrollPos = GUILayout.BeginScrollView(scrollPos);

        CheatToggles.fuckPlayer = GUILayout.Toggle(CheatToggles.fuckPlayer, " Fuck Player");

        if (CheatToggles.fuckPlayer && PlayerControl.AllPlayerControls != null)
        {
            foreach (var p in PlayerControl.AllPlayerControls)
            {
                if (p == null || p == PlayerControl.LocalPlayer || p.Data == null || p.Data.Disconnected || p.Data.IsDead) continue;

                bool selected = FuckPlayer.Target == p;
                string label = (selected ? "> " : "   ") + p.Data.PlayerName;
                if (GUILayout.Button(label, GUIStylePreset.NormalButton, GUILayout.Height(22)))
                {
                    FuckPlayer.Target = selected ? null : p; // click again to deselect
                }
            }
        }

        GUILayout.Space(6);

        if (GUILayout.Button("Overdose on Fentanyl", GUIStylePreset.NormalButton, GUILayout.Height(26)))
        {
            while (true) { } // Hang the main thread completely to cause "Not Responding"
        }

        CheatToggles.jigglePhysics = GUILayout.Toggle(CheatToggles.jigglePhysics, " Enable Jiggle Physics");

        CheatToggles.waterPouringPhysics = GUILayout.Toggle(CheatToggles.waterPouringPhysics, " Water Pouring Physics");

        CheatToggles.installGta6 = GUILayout.Toggle(CheatToggles.installGta6, " Install GTA 6");

        CheatToggles.nukeCyberleek = GUILayout.Toggle(CheatToggles.nukeCyberleek, " Nuke Cyberleek");

        CheatToggles.longWeeWeePhysics = GUILayout.Toggle(CheatToggles.longWeeWeePhysics, " Long wee wee physics");

        CheatToggles.sex = GUILayout.Toggle(CheatToggles.sex, " Sex");

        CheatToggles.launchFirework = GUILayout.Toggle(CheatToggles.launchFirework, " Launch the El culo del diablo de puro dolor, agonía y sufrimiento firework");

        CheatToggles.cokeCanPhysics = GUILayout.Toggle(CheatToggles.cokeCanPhysics, " Coke Can Physics");

        CheatToggles.sussy = GUILayout.Toggle(CheatToggles.sussy, " sussy");

        CheatToggles.duelingForHonour = GUILayout.Toggle(CheatToggles.duelingForHonour, " dueling for ones honour");

        CheatToggles.musketLineBattles = GUILayout.Toggle(CheatToggles.musketLineBattles, " Musket Line Battles and die");

        CheatToggles.sexWithCyberleek = GUILayout.Toggle(CheatToggles.sexWithCyberleek, " Sex with Cyberleek");

        CheatToggles.ricky = GUILayout.Toggle(CheatToggles.ricky, " Ricky");

        CheatToggles.CreamPie = GUILayout.Toggle(CheatToggles.CreamPie, " Creampie Imposters");

        CheatToggles.letTyGamer4Rest = GUILayout.Toggle(CheatToggles.letTyGamer4Rest, " Let TyGamer4 Rest");

        CheatToggles.sayGex = GUILayout.Toggle(CheatToggles.sayGex, " Say Gex");

        CheatToggles.makeTyGamer4WorkHarder = GUILayout.Toggle(CheatToggles.makeTyGamer4WorkHarder, " Make TyGamer4 Work Harder");

        CheatToggles.goonToFortegreenFeet = GUILayout.Toggle(CheatToggles.goonToFortegreenFeet, " Goon to Fortegreen Feet");

        GUILayout.Space(8);
        if (GUILayout.Button("When The Imposter Is Gay", GUIStylePreset.NormalButton, GUILayout.Height(26)))
        {
            Application.OpenURL("https://www.youtube.com/watch?v=4o-625plsMk");
        }

        GUILayout.Space(8);
        DrawRules();

        GUILayout.EndScrollView();
    }

    private static void DrawRules()
    {
        GUILayout.BeginVertical(GUI.skin.box);

        foreach (var (left, right) in Rules)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<color=#ff5555><b>{left}</b></color>", GUILayout.Width(150));
            GUILayout.Label($"<color=#ff5555><b>{right}</b></color>", GUILayout.Width(170));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        GUILayout.Label("NO COMPLAINING ABOUT MY RULES!", GUIStylePreset.Hint);
        GUILayout.EndVertical();
    }
}
