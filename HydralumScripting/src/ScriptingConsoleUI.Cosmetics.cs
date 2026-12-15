using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace HydralumScripting;

// Help tab > Cosmetics List: every hat, skin, visor, pet and nameplate in the game (HatManager), read from the
// game itself. Each row shows the item's ID (what scripts use), its in-game name, and whether you own it.
// Clicking a row copies the script line that puts it on you, e.g. Local.RpcSetHat("hat_geoff");
internal static partial class ScriptingConsoleUI
{
    private sealed class CosmeticRow
    {
        public string Id, Name;
        public bool Owned;
    }

    private static readonly string[] CosmeticTabs = { "Hats", "Skins", "Visors", "Pets", "Nameplates" };
    private static readonly string[] CosmeticSetters = { "RpcSetHat", "RpcSetSkin", "RpcSetVisor", "RpcSetPet", "RpcSetNamePlate" };

    private static bool _cosListOpen;
    private static int _cosTab;
    private static List<CosmeticRow> _cosRows;
    private static string _cosStatus;
    private static Vector2 _cosScroll;

    private static void LoadCosmetics()
    {
        _cosRows = new List<CosmeticRow>();
        _cosStatus = null;
        HatManager hm = null;
        try { hm = HatManager.Instance; } catch { }
        if (hm == null)
        {
            _cosStatus = "The game hasn't loaded its cosmetics yet. Wait for the main menu, then press Refresh.";
            return;
        }

        try
        {
            switch (_cosTab)
            {
                case 0: AddCosmetics(hm.allHats, hm.GetUnlockedHats()); break;
                case 1: AddCosmetics(hm.allSkins, hm.GetUnlockedSkins()); break;
                case 2: AddCosmetics(hm.allVisors, hm.GetUnlockedVisors()); break;
                case 3: AddCosmetics(hm.allPets, hm.GetUnlockedPets()); break;
                case 4: AddCosmetics(hm.allNamePlates, hm.GetUnlockedNamePlates()); break;
            }
        }
        catch (Exception ex) { _cosStatus = $"Couldn't read the {CosmeticTabs[_cosTab].ToLower()}: {ex.Message}"; }
        _cosRows.Sort((a, b) => string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase));
    }

    private static void AddCosmetics<T>(IList<T> all, IList<T> unlocked) where T : CosmeticData
    {
        var owned = new HashSet<string>();
        if (unlocked != null)
            foreach (var u in unlocked)
                if (u != null && !string.IsNullOrEmpty(u.ProdId)) owned.Add(u.ProdId);

        if (all == null) return;
        foreach (var c in all)
        {
            if (c == null || string.IsNullOrEmpty(c.ProdId)) continue;
            string name;
            try { name = c.GetItemName(); } catch { name = ""; }
            _cosRows.Add(new CosmeticRow { Id = c.ProdId, Name = name ?? "", Owned = owned.Contains(c.ProdId) });
        }
    }

    private static string CosmeticLine(string id) => $"Local.{CosmeticSetters[_cosTab]}(\"{id}\");";

    private static void DrawCosmeticsList(Rect body)
    {
        if (_cosRows == null) LoadCosmetics();

        GUI.Box(body, GUIContent.none, _panel);
        float x = body.x + 8f, y = body.y + 6f, w = body.width - 16f;

        // Top row: back, refresh, copy
        float bw = 120f;
        if (Btn(new Rect(x, y, bw, Row), "< Back to Help", _richButton)) _cosListOpen = false;
        if (Btn(new Rect(x + bw + 4f, y, bw, Row), "Refresh List", _richButton))
        {
            LoadCosmetics();
            AddOutput($"{CosmeticTabs[_cosTab]} list refreshed: {_cosRows.Count} items.");
        }
        if (Btn(new Rect(x + (bw + 4f) * 2, y, bw, Row), "Copy List", _richButton) && _cosRows.Count > 0)
        {
            var sb = new StringBuilder($"Among Us {CosmeticTabs[_cosTab]}\n");
            foreach (var r in _cosRows) sb.Append(r.Id).Append('\t').Append(r.Name).Append(r.Owned ? "\towned" : "").Append('\n');
            GUIUtility.systemCopyBuffer = sb.ToString();
            AddOutput($"Copied {_cosRows.Count} {CosmeticTabs[_cosTab].ToLower()} to the clipboard.");
        }
        y += Row + 4f;

        // Category tabs
        float tw = (w - 4f * (CosmeticTabs.Length - 1)) / CosmeticTabs.Length;
        for (int i = 0; i < CosmeticTabs.Length; i++)
        {
            bool on = i == _cosTab;
            if (Btn(new Rect(x + i * (tw + 4f), y, tw, Row), on ? $"<b>{CosmeticTabs[i]}</b>" : CosmeticTabs[i], on ? _tabOn : _tabOff) && !on)
            {
                _cosTab = i;
                _cosScroll = Vector2.zero;
                LoadCosmetics();
            }
        }
        y += Row + 4f;

        int ownedCount = 0;
        foreach (var r in _cosRows) if (r.Owned) ownedCount++;
        GUI.Label(new Rect(x, y, w, 22f),
            $"<color=#9A9A9A>{_cosRows.Count} {CosmeticTabs[_cosTab].ToLower()}, {ownedCount} owned. Click one to copy its script line, e.g. {CosmeticLine("id")}</color>", _smallRich);
        y += 24f;

        if (_cosStatus != null)
        {
            GUI.Label(new Rect(x + 4f, y + 4f, w - 8f, 60f), $"<color=#9A9A9A>{_cosStatus}</color>", _helpText);
            return;
        }

        const float rowH = 22f, idW = 230f, ownedW = 60f;
        GUI.Label(new Rect(x + 4f, y, idW, rowH), "<b>ID</b>", _label);
        GUI.Label(new Rect(x + 4f + idW, y, w - idW - ownedW, rowH), "<b>Name</b>", _label);
        GUI.Label(new Rect(x + w - ownedW, y, ownedW, rowH), "<b>Owned</b>", _label);
        y += rowH + 2f;

        var area = new Rect(x, y, w, Math.Max(40f, body.yMax - y - 6f));
        var content = new Rect(0, 0, area.width - 18f, Math.Max(area.height, _cosRows.Count * rowH));
        _cosScroll = GUI.BeginScrollView(area, _cosScroll, content);
        int first = Math.Max(0, (int)(_cosScroll.y / rowH));
        int last = Math.Min(_cosRows.Count - 1, (int)((_cosScroll.y + area.height) / rowH) + 1);
        for (int i = first; i <= last; i++)
        {
            var r = _cosRows[i];
            var rowRect = new Rect(0, i * rowH, content.width, rowH);
            if (i % 2 == 1) GUI.Box(rowRect, GUIContent.none, _stripe);
            if (GUI.Button(rowRect, GUIContent.none, GUIStyle.none))
            {
                GUIUtility.systemCopyBuffer = CosmeticLine(r.Id);
                AddOutput($"Copied: {CosmeticLine(r.Id)}");
            }
            GUI.Label(new Rect(4f, rowRect.y + 2f, idW - 6f, rowH), r.Id, _small);
            GUI.Label(new Rect(4f + idW, rowRect.y + 2f, content.width - idW - ownedW - 8f, rowH), r.Name, _small);
            GUI.Label(new Rect(content.width - ownedW + 14f, rowRect.y + 2f, ownedW, rowH), r.Owned ? "yes" : "", _small);
        }
        GUI.EndScrollView();
    }
}
