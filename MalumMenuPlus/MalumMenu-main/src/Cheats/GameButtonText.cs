using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace MalumMenu;

// Themes > Game Button Text: your own words, and another font, on the game's buttons. Only you see them.
// One button can say several things (Use turns into Admin or Security, a role's into what it does), so the words belong
// to what the game wrote there and not to the button.
public static class GameButtonText
{
    // Name: in the menu and in the settings file. Texts: what the game may call it.
    public static readonly (string Name, bool Role, StringNames[] Texts)[] All =
    {
        ("Kill", false, new[] { StringNames.KillLabel }),
        ("Use", false, new[] { StringNames.UseLabel }),
        ("Report", false, new[] { StringNames.ReportLabel }),
        ("Sabotage", false, new[] { StringNames.SabotageLabel }),
        ("Vent", false, new[] { StringNames.VentLabel, StringNames.VentAbility }),
        ("Pet", false, new[] { StringNames.PlayerPet }),
        ("Customize", false, new[] { StringNames.OptionsLabel }),
        ("Admin", false, new[] { StringNames.Admin }),
        ("Security", false, new[] { StringNames.Security }),
        ("Door Log", false, new[] { StringNames.DoorlogLabel }),
        ("Vitals", false, new[] { StringNames.VitalsLabel, StringNames.VitalsAbility }),
        ("Wardrobe", false, new[] { StringNames.Wardrobe }),
        ("Chat Send", false, new[] { StringNames.Send }),
        ("Shift", true, new[] { StringNames.ShapeshiftAbility }),
        ("Unshift", true, new[] { StringNames.ShapeshiftAbilityUndo }),
        ("Vanish", true, new[] { StringNames.PhantomAbility }),
        ("Appear", true, new[] { StringNames.PhantomAbilityUndo }),
        ("Acid", true, new[] { StringNames.ViperAbility }),
        ("Track", true, new[] { StringNames.TrackerAbility }),
        ("Untrack", true, new[] { StringNames.TrackerAbilityUndo }),
        ("Interrogate", true, new[] { StringNames.DetectiveAbility }),
        ("Notes", true, new[] { StringNames.DetectiveAbilityNotes }),
        ("Protect", true, new[] { StringNames.ProtectAbility }),
        ("Haunt", true, new[] { StringNames.HauntAbilityName }),
        ("Influencer Message", true, new[] { StringNames.SpiritGuideAbility }),
        ("Influencer Send", true, new[] { StringNames.SpiritGuideAbilitySend }),
        ("Influencer Refresh", true, new[] { StringNames.SpiritGuideAbilityRefresh }),
        ("Influencer Cancel", true, new[] { StringNames.SpiritGuideAbilityCancel }),
    };

    // Buttons that only ever say one thing, for when the game calls it something else than expected
    private const int Kill = 0, Report = 2, Sabotage = 3, Vent = 4, Pet = 5, Admin = 7, ChatSend = 12, Any = -1;

    // ---- Settings -------------------------------------------------------------------------------------------

    private static ConfigEntry<string>[] _words;
    private static ConfigEntry<string> _font;
    private static ConfigEntry<bool> _trying;
    private static bool _anyWord;

    public static void Bind(ConfigFile config)
    {
        const string section = "MalumMenu.GameButtons";
        _words = All.Select(b => config.Bind(section, Key(b.Name), "", $"Your own word on the game's {b.Name} button, or empty for the game's")).ToArray();
        _font = config.Bind(section, "Font", "", "The font on the game's buttons: one of the menu's fonts or a file in config/Hydralum/Fonts, or empty for the game's own");
        _trying = config.Bind(section, "FontTrying", false, "On while that font is loaded, so one that closes the game isn't tried again (filled in by the menu)");
        _anyWord = HasWord();
    }

    // The Influencer's were saved without the role's name first, and words from then are kept
    private static string Key(string name) => name.Replace("Influencer ", "").Replace(" ", "");

    private static bool HasWord() => _words.Any(w => !string.IsNullOrWhiteSpace(w.Value));

    public static string Word(int i) => _words[i].Value ?? "";

    public static void SetWord(int i, string word)
    {
        word = word.Trim();
        if (word == Word(i)) return;
        _words[i].Value = word;
        _anyWord = HasWord();
    }

    public static void ClearWords()
    {
        for (int i = 0; i < _words.Length; i++) SetWord(i, "");
    }

    public static string Font
    {
        get => _font.Value ?? "";
        set
        {
            Problem = null;
            _font.Value = value;
        }
    }

    // Why the chosen font went back to the normal one
    public static string Problem { get; private set; }

    // What the button says without your word
    public static string Usual(int i)
    {
        string word = TranslationController.InstanceExists ? TranslationController.Instance.GetString(All[i].Texts[0]) : null;
        return string.IsNullOrEmpty(word) ? All[i].Name : word;
    }

    // ---- On the buttons -------------------------------------------------------------------------------------

    private sealed class Label
    {
        public TMP_Text Text;
        public int Usual;
        public readonly LabelWord Word = new();
        public readonly LabelFont Font = new();
        public readonly Func<string, string> Mine;
        public Label() => Mine = game => GameButtonText.Mine(game, Usual);
    }

    private sealed class ChatLabel
    {
        private ChatInputFieldButton _button;
        private readonly LabelWord _word = new();
        private readonly LabelFont _font = new();
        private bool _changed;

        public void Find(ChatInputFieldButton button)
        {
            if (button != _button) _changed = false;
            _button = button;
        }

        public TMP_FontAsset Games => _button == null ? null : _font.Games(_button.text);

        // Left alone while the chat is closed, unless the game's own has to come back. Not isActiveAndEnabled: the game
        // disables the button while there's nothing to send.
        public bool Skip(bool wanted) => _button == null || (wanted ? !_button.gameObject.activeInHierarchy : !_changed);

        public void Update(bool wanted, TMP_FontAsset letters)
        {
            bool font = _font.Update(_button.text, letters), word = _word.Update(_button.text, wanted ? OnChat : Nothing);
            _changed = wanted;
            if (font || word) _button.UpdateSize();      // it's as wide as its word, and the text box gets the rest
        }
    }

    private static readonly Func<string, string> Nothing = _ => "";
    // The chat says Send like the Influencer's button does, so its word goes by the button and not by what's on it
    private static readonly Func<string, string> OnChat = _ => Word(ChatSend);
    private static readonly Label[] Labels = Enumerable.Range(0, 9).Select(_ => new Label()).ToArray();
    private static readonly ChatLabel[] ChatLabels = { new(), new() };       // typing and quick chat
    private static IntPtr _hud;
    private static float _nextLook, _nextError;
    private static bool _touched;

    // Called from MenuUI.LateUpdate, after the game is done with its buttons for this frame: it writes some of them again
    // and again. A recording would see them, so Streamer Mode puts the game's own back.
    public static void Tick()
    {
        if (_words == null) return;
        bool wanted = (_anyWord || Font.Length > 0) && !StreamerMode.IsOn && !MalumMenu.isPanicked;
        if (!wanted && !_touched) return;
        if (!HudManager.InstanceExists) return;

        try
        {
            FindLabels();
            if (wanted) ReadWords();
            TMP_FontAsset letters = wanted && Font.Length > 0 ? ButtonFont(HudFont, HudGames()) : null;
            foreach (Label label in Labels)
            {
                label.Font.Update(label.Text, letters);
                label.Word.Update(label.Text, wanted ? label.Mine : Nothing);
            }
            foreach (ChatLabel label in ChatLabels)
                if (!label.Skip(wanted)) label.Update(wanted, wanted && Font.Length > 0 ? ButtonFont(ChatFont, label.Games) : null);
            _touched = wanted;
        }
        catch (Exception ex)
        {
            if (Time.unscaledTime < _nextError) return;
            _nextError = Time.unscaledTime + 5f;
            MalumMenu.Log.LogWarning($"Game Button Text: {ex}");
        }
    }

    private static void FindLabels()
    {
        HudManager now = HudManager.Instance;
        if (now.Pointer == _hud && Time.unscaledTime < _nextLook) return;
        _hud = now.Pointer;
        _nextLook = Time.unscaledTime + 1f;
        Set(0, now.KillButton, Kill);
        Set(1, now.UseButton, Any);
        Set(2, now.ReportButton, Report);
        Set(3, now.SabotageButton, Sabotage);
        Set(4, now.ImpostorVentButton, Vent);
        Set(5, now.PetButton, Pet);
        Set(6, now.AdminButton, Admin);
        Set(7, now.AbilityButton, Any);
        Set(8, now.SecondaryAbilityButton, Any);
        ChatController chat = now.Chat;
        ChatLabels[0].Find(chat != null && chat.freeChatField != null ? chat.freeChatField.submitButton : null);
        ChatLabels[1].Find(chat != null && chat.quickChatField != null ? chat.quickChatField.submitButton : null);
    }

    private static void Set(int i, ActionButton button, int usual)
    {
        Labels[i].Text = button != null ? button.buttonLabelText : null;
        Labels[i].Usual = usual;
    }

    // Your word for what the game wrote, or nothing
    private static string Mine(string game, int usual)
    {
        bool known = GameWords.TryGetValue(game, out List<int> which);
        if (known)
            foreach (int i in which)        // some languages use one word for two of them
                if (Word(i).Length > 0) return Word(i);
        return known || usual == Any ? "" : Word(usual);
    }

    // What the game calls them, in its language
    private static readonly Dictionary<string, List<int>> GameWords = new(StringComparer.OrdinalIgnoreCase);
    private static IntPtr _language;

    private static void ReadWords()
    {
        if (!TranslationController.InstanceExists) return;
        TranslationController all = TranslationController.Instance;
        if (all.currentLanguage == null || all.currentLanguage.Pointer == _language) return;
        _language = all.currentLanguage.Pointer;
        GameWords.Clear();
        for (int i = 0; i < All.Length; i++)
        {
            if (i == ChatSend) continue;
            foreach (StringNames text in All[i].Texts)
            {
                string word = all.GetString(text);
                if (string.IsNullOrEmpty(word)) continue;
                if (!GameWords.TryGetValue(word, out List<int> which)) GameWords[word] = which = new List<int>();
                if (!which.Contains(i)) which.Add(i);
            }
        }
    }

    // ---- The font -------------------------------------------------------------------------------------------

    // The game writes the chat in another font than its round buttons, and yours is made as big as the one it replaces
    private sealed class Loaded
    {
        public TMP_FontAsset Font;
        public string Name;
    }

    private static readonly Loaded HudFont = new(), ChatFont = new();

    private static TMP_FontAsset HudGames()
    {
        TMP_FontAsset games = null;
        foreach (Label label in Labels) games ??= label.Font.Games(label.Text);
        return games;
    }

    // The chosen one, or null for the game's own
    private static TMP_FontAsset ButtonFont(Loaded loaded, TMP_FontAsset games)
    {
        string font = Font;
        if (font.Length == 0) return null;      // it didn't load a moment ago
        if (font == loaded.Name && loaded.Font != null) return loaded.Font;
        if (games == null) return null;     // no buttons yet

        string wrong;
        if (_trying.Value) wrong = "The game closed while loading that font.";
        else
        {
            try
            {
                string file = MenuFonts.FileOf(font);
                _trying.Value = true;
                loaded.Font = LoadFont(file, games);
                _trying.Value = false;
                loaded.Name = font;
                return loaded.Font;
            }
            catch (Exception ex)
            {
                MalumMenu.Log.LogWarning($"Button font {font}: {ex}");
                wrong = ex is InvalidOperationException ? ex.Message : "That font couldn't be loaded.";
            }
        }
        _trying.Value = false;
        Font = "";
        Problem = wrong;
        return null;
    }

    private const int PointSize = 90, Around = 22;     // Around: room for the outline
    private const float Wider = 3f;                    // how much wider than the game's font it may get
    private const string Sample = "etaoin shrdlu cmETAOI NSHR 0123";

    internal static TMP_FontAsset LoadFont(string file, TMP_FontAsset games)
    {
        // A new font is drawn with TextMeshPro's own shader. The game may not have it under its usual name.
        if (ShaderUtilities.ShaderRef_MobileSDF == null) ShaderUtilities.k_ShaderRef_MobileSDF = games.material.shader;

        var source = new Font(Path.GetFullPath(file));
        source.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        TMP_FontAsset font = TMP_FontAsset.CreateFontAsset(source, PointSize, Around, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
        if (font == null) throw new InvalidOperationException("That font file can't be read.");
        font.name = "Hydralum " + Path.GetFileNameWithoutExtension(file);
        font.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        font.material.hideFlags |= HideFlags.DontUnloadUnusedAsset;

        // All the usual letters now, so none has to be drawn during a game
        var letters = new System.Text.StringBuilder();
        for (char c = ' '; c <= '~'; c++) letters.Append(c);
        font.TryAddCharacters(letters.ToString());
        foreach (char c in "AZaz09")
            if (!font.HasCharacter(c)) throw new InvalidOperationException("That font doesn't have normal letters and numbers.");

        font.faceInfo = Sized(font, games);
        // What it doesn't have (other languages) comes from the game's font
        var others = new Il2CppSystem.Collections.Generic.List<TMP_FontAsset>();
        others.Add(games);
        font.fallbackFontAssetTable = others;
        return font;
    }

    // As tall as the game's font, with its lines where the game's are
    private static UnityEngine.TextCore.FaceInfo Sized(TMP_FontAsset font, TMP_FontAsset games)
    {
        UnityEngine.TextCore.FaceInfo face = font.faceInfo, usual = games.faceInfo;
        float now = 1f / face.pointSize, wanted = usual.scale / usual.pointSize;
        float tall = Height(games) * wanted / (Height(font) * now), wide = Width(games) * wanted / (Width(font) * now);
        float scale = Mathf.Min(tall, wide * Wider);
        if (!(scale > 0.05f && scale < 20f)) scale = 1f;

        float same = wanted / (scale * now);
        face.scale = scale;
        face.lineHeight = usual.lineHeight * same;
        face.ascentLine = usual.ascentLine * same;
        face.capLine = usual.capLine * same;
        face.meanLine = usual.meanLine * same;
        face.baseline = usual.baseline * same;
        face.descentLine = usual.descentLine * same;
        face.underlineOffset = usual.underlineOffset * same;
        face.strikethroughOffset = usual.strikethroughOffset * same;
        return face;
    }

    private static float Height(TMP_FontAsset font) => font.characterLookupTable.TryGetValue('H', out TMP_Character c) ? c.glyph.metrics.horizontalBearingY : 0f;

    private static float Width(TMP_FontAsset font)
    {
        float all = 0f;
        foreach (char letter in Sample)
            if (font.characterLookupTable.TryGetValue(letter, out TMP_Character c)) all += c.glyph.metrics.horizontalAdvance;
        return all;
    }

    // ---- One label ------------------------------------------------------------------------------------------

    // Your own word on one of the game's labels. Everything else about the label stays the game's, which also shrinks a
    // long word to fit.
    internal sealed class LabelWord
    {
        private TMP_Text _label;
        private string _games, _mine;     // null while the game's own word is there

        // `wordFor` gets the game's word. When it gives an empty one, the game's comes back. True when the label changed.
        public bool Update(TMP_Text now, Func<string, string> wordFor)
        {
            if (now != _label)       // every game makes new buttons
            {
                _label = now;
                _games = _mine = null;
            }
            if (now == null) return false;
            string there = now.text ?? "", before = there;
            if (there != _mine) _games = there;       // the game wrote its own again, maybe another one
            string word = wordFor(_games);
            if (word.Length == 0)
            {
                if (_mine != null && there == _mine) now.text = there = _games;
                _games = _mine = null;
            }
            else
            {
                if (there != word) now.text = there = word;
                _mine = word;
            }
            return there != before;
        }
    }

    // Another font on one of the game's labels, with the outline the game gives its letters
    internal sealed class LabelFont
    {
        private static readonly string[] Measures = { "_GradientScale", "_TextureWidth", "_TextureHeight", "_WeightNormal", "_WeightBold" };

        private TMP_Text _label;
        private TMP_FontAsset _games, _mine;      // null while the game's own font is there
        private Material _look, _myLook;          // the game's outline and colours, and those on the other font
        private readonly List<(Material Look, Material Mine)> _made = new();        // the game switches between a few on one label

        // The font the game gave this label
        public TMP_FontAsset Games(TMP_Text now) => now == null ? null : now == _label && _games != null ? _games : now.font;

        // No font puts the game's back. True when the label changed.
        public bool Update(TMP_Text now, TMP_FontAsset font)
        {
            if (now != _label)       // every game makes new buttons
            {
                if (_label != null) Update(_label, null);
                _label = now;
                Forget();
            }
            if (now == null || (font == null && _games == null)) return false;
            if (font == null)
            {
                Material last = now.fontSharedMaterial;
                if (last != _myLook) _look = last;
                now.font = _games;
                now.fontSharedMaterial = _look;
                Forget();
                return true;
            }

            Material there = now.fontSharedMaterial;
            if (_games == null) { _games = now.font; _look = there; }
            else if (there != _myLook) _look = there;     // the game picked one for its own font again
            bool other = _mine != font;
            if (other)
            {
                now.font = font;
                Clear();
                _mine = font;
                there = null;
            }
            _myLook = On(font);
            if (there != _myLook) now.fontSharedMaterial = _myLook;
            return other;
        }

        private Material On(TMP_FontAsset font)
        {
            foreach (var (from, there) in _made)
                if (from == _look) return there;
            var it = new Material(_look);
            it.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            Material plain = font.material;
            it.SetTexture("_MainTex", plain.GetTexture("_MainTex"));
            foreach (string value in Measures)
                if (it.HasProperty(value) && plain.HasProperty(value)) it.SetFloat(value, plain.GetFloat(value));

            // Outlines are measured in the font's own picture, so they're changed to look as thick as on the game's font
            float same = Reach(_games, _look) / Reach(font, plain);
            if (same > 0f && same < 10f)
            {
                Thicker(it, "_FaceDilate", same);
                Thicker(it, "_OutlineWidth", same);
                Thicker(it, "_UnderlayDilate", same * Left(_look) / Left(it));       // the outermost one
            }
            _made.Add((_look, it));
            return it;
        }

        private static void Thicker(Material it, string value, float times)
        {
            if (it.HasProperty(value)) it.SetFloat(value, Mathf.Clamp(it.GetFloat(value) * times, -1f, 1f));
        }

        // How far around a letter the font's picture goes, for letters of the same size
        private static float Reach(TMP_FontAsset font, Material its) => (its.GetFloat("_GradientScale") - 1f) * font.faceInfo.scale / font.faceInfo.pointSize;

        // How much of that TextMeshPro leaves for the outermost outline
        private static float Left(Material its) => Mathf.Max(0.05f, 1f - Mathf.Max(its.GetFloat("_WeightNormal"), its.GetFloat("_WeightBold")) / 4f - its.GetFloat("_FaceDilate"));

        private void Clear()
        {
            foreach (var (_, it) in _made) UnityEngine.Object.Destroy(it);
            _made.Clear();
            _myLook = null;
        }

        private void Forget()
        {
            Clear();
            _games = _mine = null;
            _look = null;
        }
    }
}
