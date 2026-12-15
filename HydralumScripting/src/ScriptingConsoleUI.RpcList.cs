using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace HydralumScripting;

// Help tab > Game RPC List: every entry of the game's RpcCalls enum (the network messages players send each
// other), read from the game itself so it's always current. For each one it also shows the game's own
// method that sends it, when there is one (e.g. SetHat -> PlayerControl.RpcSetHat), which is what a script
// would call.
internal static partial class ScriptingConsoleUI
{
    private sealed class RpcInfo
    {
        public int Id;
        public string Name;
        public string Sender; // "PlayerControl.RpcSetHat(...)", or "" when the game has no method for it
    }

    private static bool _rpcListOpen;
    private static List<RpcInfo> _rpcList;
    private static Vector2 _rpcScroll;

    // Classes whose Rpc... methods send these messages
    private static readonly Type[] RpcSenderTypes =
    {
        typeof(PlayerControl), typeof(PlayerPhysics), typeof(CustomNetworkTransform),
        typeof(ShipStatus), typeof(MeetingHud), typeof(VoteBanSystem),
    };

    private static List<RpcInfo> BuildRpcList()
    {
        var list = new List<RpcInfo>();
        try
        {
            foreach (RpcCalls call in Enum.GetValues(typeof(RpcCalls)))
            {
                string name = call.ToString();
                list.Add(new RpcInfo { Id = (int)call, Name = name, Sender = FindSender(name) });
            }
        }
        catch (Exception ex) { AddOutput($"Couldn't read the game's RPC list: {ex.Message}"); }
        list.Sort((a, b) => a.Id.CompareTo(b.Id));
        return list;
    }

    // "Rpc" + the message name on one of the sender classes, with its parameter types
    private static string FindSender(string rpcName)
    {
        foreach (var type in RpcSenderTypes)
        {
            MethodInfo found = null;
            try
            {
                foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
                    if (m.Name == "Rpc" + rpcName) { found = m; break; }
            }
            catch { }
            if (found == null) continue;

            var ps = found.GetParameters();
            var args = new string[ps.Length];
            for (int i = 0; i < ps.Length; i++) args[i] = $"{ShortType(ps[i].ParameterType)} {ps[i].Name}";
            return $"{type.Name}.{found.Name}({string.Join(", ", args)})";
        }
        return "";
    }

    private static string ShortType(Type t)
    {
        if (t == typeof(byte)) return "byte";
        if (t == typeof(int)) return "int";
        if (t == typeof(uint)) return "uint";
        if (t == typeof(bool)) return "bool";
        if (t == typeof(float)) return "float";
        if (t == typeof(string)) return "string";
        if (t.IsGenericType) return t.Name.Split('`')[0];
        return t.Name;
    }

    private static string RpcListText()
    {
        var sb = new StringBuilder("Among Us RpcCalls\n");
        foreach (var r in _rpcList)
            sb.Append(r.Id).Append('\t').Append(r.Name).Append(string.IsNullOrEmpty(r.Sender) ? "" : "\t" + r.Sender).Append('\n');
        return sb.ToString();
    }

    private static void DrawRpcList(Rect body)
    {
        _rpcList ??= BuildRpcList();

        GUI.Box(body, GUIContent.none, _panel);
        float x = body.x + 8f, y = body.y + 6f, w = body.width - 16f;

        float bw = 130f;
        if (Btn(new Rect(x, y, bw, Row), "< Back to Help", _richButton)) _rpcListOpen = false;
        if (Btn(new Rect(x + bw + 4f, y, bw, Row), "Refresh List", _richButton))
        {
            // Re-reads the game's RPCs and their send methods from scratch
            int before = _rpcList.Count;
            _rpcList = BuildRpcList();
            int diff = _rpcList.Count - before;
            AddOutput(diff == 0 ? $"RPC list refreshed: {_rpcList.Count} RPCs." : $"RPC list refreshed: {_rpcList.Count} RPCs ({(diff > 0 ? "+" : "")}{diff}).");
        }
        if (Btn(new Rect(x + (bw + 4f) * 2, y, bw, Row), "Copy List", _richButton))
        {
            GUIUtility.systemCopyBuffer = RpcListText();
            AddOutput($"Copied the game's {_rpcList.Count} RPCs to the clipboard.");
        }
        GUI.Label(new Rect(x + (bw + 4f) * 3 + 6f, y + 3f, w - (bw + 4f) * 3, 22f),
            $"<color=#9A9A9A>{_rpcList.Count} RPCs in this game version</color>", _label);
        y += Row + 6f;

        const float idW = 46f, nameW = 210f, rowH = 22f;
        GUI.Label(new Rect(x + 4f, y, idW, rowH), "<b>ID</b>", _label);
        GUI.Label(new Rect(x + 4f + idW, y, nameW, rowH), "<b>Name</b>", _label);
        GUI.Label(new Rect(x + 4f + idW + nameW, y, w - idW - nameW, rowH), "<b>Game method that sends it</b>", _label);
        y += rowH + 2f;

        var area = new Rect(x, y, w, Math.Max(40f, body.yMax - y - 6f));
        var content = new Rect(0, 0, area.width - 18f, Math.Max(area.height, _rpcList.Count * rowH));
        _rpcScroll = GUI.BeginScrollView(area, _rpcScroll, content);
        int first = Math.Max(0, (int)(_rpcScroll.y / rowH));
        int last = Math.Min(_rpcList.Count - 1, (int)((_rpcScroll.y + area.height) / rowH) + 1);
        for (int i = first; i <= last; i++)
        {
            var r = _rpcList[i];
            float ry = i * rowH;
            if (i % 2 == 1) GUI.Box(new Rect(0, ry, content.width, rowH), GUIContent.none, _stripe);
            GUI.Label(new Rect(4f, ry + 2f, idW, rowH), r.Id.ToString(), _small);
            GUI.Label(new Rect(4f + idW, ry + 2f, nameW - 6f, rowH), r.Name, _small);
            GUI.Label(new Rect(4f + idW + nameW, ry + 2f, content.width - idW - nameW - 8f, rowH),
                string.IsNullOrEmpty(r.Sender) ? "-" : r.Sender, _small);
        }
        GUI.EndScrollView();
    }
}
