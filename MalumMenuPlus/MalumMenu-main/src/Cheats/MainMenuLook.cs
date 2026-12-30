using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace MalumMenu;

// Themes > Main Menu: how the game's main menu looks. Only you see it.
public static class MainMenuLook
{
    public static readonly string[] Buttons = { "Play", "Inventory", "Shop", "News", "My Account", "Settings", "Credits", "Quit" };

    // ---- Settings -------------------------------------------------------------------------------------------

    // A slider's value. It's written to the settings file once the slider has been still for a moment.
    public sealed class Amount
    {
        public readonly float Usual, Min, Max;
        private readonly ConfigEntry<float> _saved;
        private float _value;

        public Amount(ConfigFile config, string name, float usual, float min, float max, string about)
        {
            (Usual, Min, Max) = (usual, min, max);
            _saved = config.Bind(Section, name, usual, about);
            _value = Mathf.Clamp(_saved.Value, min, max);
        }

        public float Value
        {
            get => _value;
            set
            {
                if (_value == value) return;
                _value = value;
                _saveAt = Time.unscaledTime + 0.5f;
            }
        }

        public void Save()
        {
            if (_saved.Value != _value) _saved.Value = _value;
        }
    }

    // How one of the pictures is put on the screen
    public sealed class Placing
    {
        public readonly Amount Size, Across, Up, Turn, Solid;
        public readonly Amount[] All;

        public Placing(ConfigFile config, string name, float smallest, float biggest, string about)
        {
            Size = new Amount(config, name + "Size", 1f, smallest, biggest, $"How big {about} is (1 = the usual size)");
            Across = new Amount(config, name + "Across", 0f, -1f, 1f, $"How far {about} is moved to the right, in screens");
            Up = new Amount(config, name + "Up", 0f, -1f, 1f, $"How far {about} is moved up, in screens");
            Turn = new Amount(config, name + "Turn", 0f, -180f, 180f, $"How far {about} is turned to the left, in degrees");
            Solid = new Amount(config, name + "Opacity", 1f, 0.05f, 1f, $"How solid {about} is (1 = nothing shows through)");
            All = new[] { Size, Across, Up, Turn, Solid };
        }

        public void Reset()
        {
            foreach (Amount amount in All) amount.Value = amount.Usual;
        }

        internal (int, int, float, float, float, float, float) Now => (Screen.width, Screen.height, Size.Value, Across.Value, Up.Value, Turn.Value, Solid.Value);
    }

    private const string Section = "MalumMenu.MainMenu";
    private static ConfigEntry<string>[] _texts;
    private static ConfigEntry<string> _color, _letters, _background, _profile;
    private static ConfigEntry<bool> _clean, _crewmates, _starsOn, _lettersTrying;
    private static float _saveAt = -1f;
    private static bool _anyWord;

    public static Amount CrewAmount { get; private set; }
    public static Amount CrewSize { get; private set; }
    public static Amount CrewSpeed { get; private set; }
    public static Amount StarAmount { get; private set; }
    public static Placing BackgroundPlace { get; private set; }
    public static Placing ProfilePlace { get; private set; }

    public static void Bind(ConfigFile config)
    {
        _clean = config.Bind(Section, "CleanLook", false, "Hides the ship around the main menu's buttons");
        _color = config.Bind(Section, "ButtonColor", "", "The color of the main menu's buttons, like #FF8800, or empty for the game's");
        _letters = config.Bind(Section, "ButtonFont", "", "The font on the main menu's buttons: one of the menu's fonts or a file in config/Hydralum/Fonts, or empty for the game's own");
        _lettersTrying = config.Bind(Section, "ButtonFontTrying", false, "On while that font is loaded, so one that closes the game isn't tried again (filled in by the menu)");
        _crewmates = config.Bind(Section, "Crewmates", true, "The crewmates floating behind the main menu");
        CrewAmount = new Amount(config, "CrewmateAmount", 12f, 1f, 200f, "How many crewmates float there");
        CrewSize = new Amount(config, "CrewmateSize", 1f, 0.25f, 4f, "How big they are (1 = the game's)");
        CrewSpeed = new Amount(config, "CrewmateSpeed", 1f, 0.1f, 6f, "How fast they are (1 = the game's)");
        _starsOn = config.Bind(Section, "Stars", true, "The stars behind the main menu");
        StarAmount = new Amount(config, "StarAmount", 500f, 50f, 2000f, "How many stars there are");
        _background = config.Bind(Section, "Background", "", "A picture from config/Hydralum/Images behind the main menu, or empty for none");
        _profile = config.Bind(Section, "ProfilePicture", "", "A picture from config/Hydralum/Images in the main menu's top corner, or empty for none");
        BackgroundPlace = new Placing(config, "Background", 0.25f, 4f, "the background picture");
        ProfilePlace = new Placing(config, "ProfilePicture", 0.5f, 8f, "the profile picture");
        _texts = Buttons.Select(b => config.Bind(Section, b.Replace(" ", ""), "", $"Your own word on the main menu's {b} button, or empty for the game's")).ToArray();
        _anyWord = _texts.Any(w => Word(w).Length > 0);
    }

    private static string Word(ConfigEntry<string> word) => (word.Value ?? "").Trim();
    public static string Word(int i) => Word(_texts[i]);

    public static void SetWord(int i, string word)
    {
        word = word.Trim();
        if (word == Word(i)) return;
        _texts[i].Value = word;
        _anyWord = _texts.Any(w => Word(w).Length > 0);
    }

    public static void ClearWords()
    {
        for (int i = 0; i < _texts.Length; i++) SetWord(i, "");
    }

    private static void Set<T>(ConfigEntry<T> entry, T value)
    {
        if (!EqualityComparer<T>.Default.Equals(entry.Value, value)) entry.Value = value;
    }

    public static bool CleanLook { get => _clean.Value; set => Set(_clean, value); }
    public static bool Crewmates { get => _crewmates.Value; set => Set(_crewmates, value); }
    public static bool Stars { get => _starsOn.Value; set => Set(_starsOn, value); }
    public static string ButtonColor { get => _color.Value ?? ""; set => Set(_color, value); }
    public static string ButtonFont { get => _letters.Value ?? ""; set { FontProblem = null; Set(_letters, value); } }
    public static string Background { get => _background.Value ?? ""; set { BackgroundProblem = null; Set(_background, value); } }
    public static string ProfilePicture { get => _profile.Value ?? ""; set { ProfileProblem = null; Set(_profile, value); } }

    // Why the chosen font or picture was taken off again
    public static string FontProblem { get; private set; }
    public static string BackgroundProblem { get; private set; }
    public static string ProfileProblem { get; private set; }

    public static void ResetAll()
    {
        ClearWords();
        CleanLook = false;
        Crewmates = Stars = true;
        ButtonColor = ButtonFont = Background = ProfilePicture = "";
        foreach (Amount amount in Amounts) amount.Value = amount.Usual;
    }

    private static IEnumerable<Amount> Amounts =>
        new[] { CrewAmount, CrewSize, CrewSpeed, StarAmount }.Concat(BackgroundPlace.All).Concat(ProfilePlace.All);

    public static bool TryColor(string text, out Color color)
    {
        text = (text ?? "").Trim();
        color = Color.white;
        return text.Length > 0 && (ColorUtility.TryParseHtmlString(text, out color) || ColorUtility.TryParseHtmlString("#" + text, out color));
    }

    private static bool Changed =>
        _anyWord || CleanLook || !Crewmates || !Stars || ButtonColor.Length > 0 || ButtonFont.Length > 0 || Background.Length > 0 || ProfilePicture.Length > 0
        || CrewAmount.Value != CrewAmount.Usual || CrewSize.Value != CrewSize.Usual || CrewSpeed.Value != CrewSpeed.Usual || StarAmount.Value != StarAmount.Usual;

    // ---- On the main menu -----------------------------------------------------------------------------------

    private static MainMenuManager _menu;
    private static bool _touched;
    private static float _nextError;

    // The game builds its main menu again every time you come back to it
    [HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.Start))]
    public static class Opened
    {
        public static void Postfix(MainMenuManager __instance)
        {
            _menu = __instance;
            _ship = null;
            _shipHidden = false;
            _painted.Clear();
            _writing.Clear();
            _shownColor = "";
            _labels = null;
            _labelsChanged = false;
            _crew = null;
            _crewReady = false;
            _newCrew.Clear();
            _stars = null;
            _behind = null;
        }
    }

    // Called from MenuUI.Update. A recording would see all of it, so Streamer Mode puts the game's own back.
    public static void Tick()
    {
        if (_texts == null) return;
        if (_saveAt >= 0f && Time.unscaledTime >= _saveAt)
        {
            _saveAt = -1f;
            foreach (Amount amount in Amounts) amount.Save();
        }

        bool wanted = !StreamerMode.IsOn && !MalumMenu.isPanicked && Changed;
        if (!wanted && !_touched) return;

        Try(Profile, wanted);
        if (_menu != null && _menu.mainMenuUI != null)
        {
            Try(Ship, wanted);
            Try(Paint, wanted);
            Try(Write, wanted);
            Try(Crew, wanted);
            Try(Sky, wanted);
            Try(Behind, wanted);
        }
        // A big one takes a lot of memory, so it isn't kept while you play
        else if (_menu == null && _behindName.Length > 0)
        {
            Drop(ref _behind, ref _behindPicture);
            _behindName = "";
        }
        _touched = wanted;
    }

    // One part that doesn't work leaves the others alone
    private static void Try(Action<bool> part, bool wanted)
    {
        try { part(wanted); }
        catch (Exception ex)
        {
            if (Time.unscaledTime < _nextError) return;
            _nextError = Time.unscaledTime + 5f;
            MalumMenu.Log.LogWarning($"Main Menu: {ex}");
        }
    }

    // ---- The ship -------------------------------------------------------------------------------------------

    private static readonly string[] ShipParts =
    {
        "AspectScaler/BackgroundTexture",
        "AspectScaler/LeftPanel",
        "AspectScaler/LeftPanel/Main Buttons/Divider",
        "AspectScaler/RightPanel",
        "AspectScaler/RightPanel/WindowShine",
        "AspectScaler/RightPanel/MaskedBlackScreen",
        // The line under each page's title
        "AspectScaler/RightPanel/MaskedBlackScreen/GameModeButtons/Divider",
        "AspectScaler/RightPanel/MaskedBlackScreen/AccountButtons/Divider",
        "AspectScaler/RightPanel/MaskedBlackScreen/OnlineButtons/Divider",
        "AspectScaler/RightPanel/MaskedBlackScreen/EnterCodeButtons/Divider",
        "AspectScaler/RightPanel/MaskedBlackScreen/ReedemCode/Divider",
    };

    private static SpriteRenderer[] _ship;
    private static bool _shipHidden;
    private static Color _tint;

    private static void Ship(bool wanted)
    {
        bool hide = wanted && CleanLook;
        if (!hide && !_shipHidden) return;
        _ship ??= ShipParts.Select(p => _menu.mainMenuUI.transform.Find(p)).Where(t => t != null)
            .Select(t => t.GetComponent<SpriteRenderer>()).Where(r => r != null).ToArray();
        foreach (SpriteRenderer part in _ship)
            if (part != null && part.enabled == hide) part.enabled = !hide;
        if (hide == _shipHidden) return;
        _shipHidden = hide;

        // The grey sheet behind Play and the other pages. The game turns it on and off, so only its color is changed.
        SpriteRenderer sheet = _menu.screenTint;
        if (sheet == null) return;
        if (hide) _tint = sheet.color;
        sheet.color = hide ? Color.clear : _tint;
    }

    // ---- The buttons' color ---------------------------------------------------------------------------------

    private static readonly string[] Painted = { "CTAInactive", "CTAActive", "StandardInactive", "StandardActive", "StandardNoShadow" };
    private static readonly string[] Shines = { "BUTTON-CTAShine", "BUTTON-CTAActiveShine" };
    private static readonly Color Teal = new Color32(43, 232, 197, 255);        // what the game's buttons are

    private static readonly List<(SpriteRenderer Part, Sprite Sprite, Color Color)> _painted = new();
    private static readonly List<(PassiveButton Button, Color Usual, Color Pointed)> _writing = new();
    private static readonly Dictionary<string, Sprite> _paint = new();      // kept for the next time you're back at the main menu
    private static string _paintColor = "", _shownColor = "";

    private static void Paint(bool wanted)
    {
        string color = wanted && TryColor(ButtonColor, out _) ? ButtonColor : "";
        if (color == _shownColor) return;
        _shownColor = color;
        FindPainted();

        foreach (var (part, sprite, usual) in _painted)
        {
            if (part == null) continue;
            Swap(part, sprite);
            part.color = usual;
        }
        foreach (var (button, usual, pointed) in _writing)
            if (button != null) Recolor(button, usual, pointed);
        if (color != _paintColor)
        {
            foreach (Sprite old in _paint.Values) Pictures.Free(old);
            _paint.Clear();
            _paintColor = color;
        }
        if (color.Length == 0) return;

        TryColor(color, out Color mine);
        var shade = new Shade(mine);
        foreach (var (part, sprite, usual) in _painted)
        {
            if (part == null) continue;
            if (Shines.Contains(sprite.name))
            {
                part.color = shade.Mix(usual);
                continue;
            }
            if (!_paint.TryGetValue(sprite.name, out Sprite painted) || painted == null)
                _paint[sprite.name] = painted = Pictures.Repaint(sprite, c => shade.Mix(c));
            Swap(part, painted);
        }
        // Dark letters can't be read on a dark button, but the one you point at stays light
        bool dark = mine.r * 0.299f + mine.g * 0.587f + mine.b * 0.114f < 0.35f;
        foreach (var (button, usual, pointed) in _writing)
            if (button != null) Recolor(button, dark ? Color.white : shade.Mix(usual), shade.Mix(pointed));
    }

    private static void FindPainted()
    {
        if (_painted.Count > 0) return;
        foreach (SpriteRenderer part in _menu.mainMenuUI.GetComponentsInChildren<SpriteRenderer>(true))
        {
            Sprite sprite = part.sprite;
            if (sprite != null && (Painted.Contains(sprite.name) || Shines.Contains(sprite.name))) _painted.Add((part, sprite, part.color));
        }
        foreach (PassiveButton button in _menu.mainMenuUI.GetComponentsInChildren<PassiveButton>(true))
        {
            if (button.buttonText == null || button.inactiveSprites == null) continue;
            var shape = button.inactiveSprites.GetComponent<SpriteRenderer>();
            if (shape != null && shape.sprite != null && Painted.Contains(shape.sprite.name)) _writing.Add((button, button.inactiveTextColor, button.activeTextColor));
        }
    }

    private static void Swap(SpriteRenderer part, Sprite sprite)
    {
        Vector2 size = part.size;
        part.sprite = sprite;
        if (part.drawMode != SpriteDrawMode.Simple) part.size = size;
    }

    private static void Recolor(PassiveButton button, Color usual, Color pointed)
    {
        Color now = button.buttonText.color;
        if (Same(now, button.inactiveTextColor)) button.buttonText.color = usual;
        else if (Same(now, button.activeTextColor)) button.buttonText.color = pointed;
        button.inactiveTextColor = usual;
        button.activeTextColor = pointed;
    }

    private static bool Same(Color a, Color b) =>
        Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) + Mathf.Abs(a.a - b.a) < 0.02f;

    // A shade of the game's teal as the same shade of another color. White and grey stay what they are.
    private sealed class Shade
    {
        private readonly float _hue, _strong, _bright, _tealStrong, _tealBright;

        public Shade(Color mine)
        {
            Color.RGBToHSV(mine, out _hue, out _strong, out _bright);
            Color.RGBToHSV(Teal, out _, out _tealStrong, out _tealBright);
        }

        public Color Mix(Color from)
        {
            Color.RGBToHSV(from, out _, out float strong, out float bright);
            float teal = Mathf.Clamp01(strong / 0.4f);
            Color mixed = Color.HSVToRGB(_hue, Mathf.Clamp01(strong * _strong / _tealStrong), Mathf.Clamp01(bright * Mathf.Lerp(1f, _bright / _tealBright, teal)));
            mixed.a = from.a;
            return mixed;
        }
    }

    // ---- The buttons' words and font ------------------------------------------------------------------------

    private sealed class Label
    {
        public TMP_Text Text;
        public readonly GameButtonText.LabelWord Word = new();
        public readonly GameButtonText.LabelFont Font = new();
        public Func<string, string> Mine;
    }

    private static readonly Func<string, string> Nothing = _ => "";
    private static readonly Dictionary<IntPtr, TMP_FontAsset> _fonts = new();       // yours, as big as each of the game's
    private static string _fontName = "";
    private static Label[] _labels;
    private static bool _labelsChanged;

    private static void Write(bool wanted)
    {
        bool font = wanted && ButtonFont.Length > 0, words = wanted && _anyWord;
        if (!font && !words && !_labelsChanged) return;
        if (_labels == null)
        {
            PassiveButton[] buttons =
            {
                _menu.playButton, _menu.inventoryButton, _menu.shopButton, _menu.newsButton,
                _menu.myAccountButton, _menu.settingsButton, _menu.creditsButton, _menu.quitButton
            };
            _labels = buttons.Select((button, i) => new Label { Text = TextOf(button), Mine = _ => Word(i) }).ToArray();
        }
        foreach (Label label in _labels)
        {
            if (label.Text == null) continue;
            label.Font.Update(label.Text, font ? Letters(label.Font.Games(label.Text)) : null);
            label.Word.Update(label.Text, words ? label.Mine : Nothing);
        }
        _labelsChanged = font || words;
    }

    private static TMP_Text TextOf(PassiveButton button)
    {
        if (button == null) return null;
        Transform there = button.transform.Find("FontPlacer/Text_TMP");
        return there != null ? there.GetComponent<TMP_Text>() : button.GetComponentInChildren<TMP_Text>(true);
    }

    // The chosen one, or null for the game's own
    private static TMP_FontAsset Letters(TMP_FontAsset games)
    {
        string name = ButtonFont;
        if (name.Length == 0 || games == null) return null;     // it didn't load a moment ago
        if (name != _fontName)
        {
            _fonts.Clear();
            _fontName = name;
        }
        if (_fonts.TryGetValue(games.Pointer, out TMP_FontAsset font) && font != null) return font;

        string wrong;
        if (_lettersTrying.Value) wrong = "The game closed while loading that font.";
        else
        {
            try
            {
                string file = MenuFonts.FileOf(name);
                _lettersTrying.Value = true;
                font = GameButtonText.LoadFont(file, games);
                _lettersTrying.Value = false;
                return _fonts[games.Pointer] = font;
            }
            catch (Exception ex)
            {
                MalumMenu.Log.LogWarning($"Main menu font {name}: {ex}");
                wrong = ex is InvalidOperationException ? ex.Message : "That font couldn't be loaded.";
            }
        }
        _lettersTrying.Value = false;
        ButtonFont = "";
        FontProblem = wrong;
        return null;
    }

    // ---- The crewmates --------------------------------------------------------------------------------------

    private static PlayerParticles _crew;
    private static bool _crewReady;
    private static int _usualCrew;
    private static float _usualScale, _usualSlow, _usualFast, _size, _speed;
    private static readonly List<PlayerParticle> _newCrew = new();

    private static void Crew(bool wanted)
    {
        if (_crew == null) _crew = UnityEngine.Object.FindObjectOfType<PlayerParticles>();
        if (_crew == null || _crew.pool == null) return;
        ObjectPoolBehavior pool = _crew.pool;
        if (!_crewReady)
        {
            if (!_crew.readyToMove) return;     // the game waits for the date first
            _usualCrew = pool.activeChildren.Count + pool.inactiveChildren.Count;
            _usualScale = _crew.scaleModifier;
            _usualSlow = _crew.velocity.min;
            _usualFast = _crew.velocity.max;
            _size = _speed = 1f;
            _crewReady = true;
        }

        // The game sends new ones in from the edges, so they're spread out here once it has
        for (int i = _newCrew.Count - 1; i >= 0; i--)
        {
            PlayerParticle part = _newCrew[i];
            if (part != null && !part.gameObject.activeSelf) continue;
            if (part != null) _crew.PlacePlayer(part, true);
            _newCrew.RemoveAt(i);
        }

        float size = wanted ? CrewSize.Value : 1f, speed = wanted ? CrewSpeed.Value : 1f;
        if (size != _size)
        {
            _crew.scaleModifier = _usualScale * size;
            for (int i = 0; i < pool.activeChildren.Count; i++) pool.activeChildren[i].transform.localScale *= size / _size;
            _size = size;
        }
        if (speed != _speed)
        {
            _crew.velocity.min = _usualSlow * speed;
            _crew.velocity.max = _usualFast * speed;
            for (int i = 0; i < pool.activeChildren.Count; i++)
            {
                var part = pool.activeChildren[i].TryCast<PlayerParticle>();
                if (part != null) part.velocity *= speed / _speed;
            }
            _speed = speed;
        }

        int amount = !wanted || (Crewmates && CrewAmount.Value == CrewAmount.Usual) ? _usualCrew : Crewmates ? Mathf.RoundToInt(CrewAmount.Value) : 0;
        int there = pool.activeChildren.Count + pool.inactiveChildren.Count;
        for (; there < amount; there++)
        {
            pool.CreateOneInactive(pool.Prefab);
            var part = pool.inactiveChildren[pool.inactiveChildren.Count - 1].TryCast<PlayerParticle>();
            if (part == null) continue;
            PlayerMaterial.SetColors(there % Palette.PlayerColors.Length, part.myRend);
            _newCrew.Add(part);
        }
        for (; there > amount; there--)
        {
            var from = pool.inactiveChildren.Count > 0 ? pool.inactiveChildren : pool.activeChildren;
            PoolableBehavior last = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            UnityEngine.Object.Destroy(last.gameObject);
        }
    }

    // ---- The stars ------------------------------------------------------------------------------------------

    private static StarGen _stars;
    private static MeshRenderer _starsDrawn;
    private static int _usualStars;

    private static void FindStars()
    {
        if (_stars != null) return;
        GameObject sky = GameObject.Find("Ambience");
        Transform stars = sky != null ? sky.transform.Find("starfield") : null;
        _stars = stars != null ? stars.GetComponent<StarGen>() : null;
        if (_stars == null) return;
        _starsDrawn = _stars.GetComponent<MeshRenderer>();
        _usualStars = _stars.NumStars;
    }

    private static void Sky(bool wanted)
    {
        FindStars();
        if (_stars == null || _stars.mesh == null) return;
        bool show = !wanted || Stars;
        if (_starsDrawn.enabled != show) _starsDrawn.enabled = show;

        int amount = !wanted || StarAmount.Value == StarAmount.Usual ? _usualStars : Mathf.RoundToInt(StarAmount.Value);
        if (_stars.NumStars == amount) return;
        UnityEngine.Object.Destroy(_stars.mesh);
        _stars.NumStars = amount;
        _stars.Start();
    }

    // ---- The pictures ---------------------------------------------------------------------------------------

    private static SpriteRenderer _behind, _corner;
    private static Sprite _behindPicture, _cornerPicture;
    private static string _behindName = "", _cornerName = "";
    private static (int, int, float, float, float, float, float) _behindAt, _cornerAt;
    private static SignInStatusComponent _status;
    private static float _nextStatusLook;

    private static void Behind(bool wanted)
    {
        string name = wanted ? Background : "";
        if (name != _behindName)
        {
            Drop(ref _behind, ref _behindPicture);
            _behindName = name;
            if (name.Length > 0) _behindPicture = Get(name, false);
        }
        if (_behindPicture == null) return;

        FindStars();
        Camera camera = Camera.main;
        if (camera == null) return;
        if (_behind == null)
        {
            _behind = Show(_behindPicture, _stars != null ? _stars.transform.parent : null, new Vector3(0f, 0f, 16f));
            if (_starsDrawn != null)        // behind the stars, and they're behind everything else
            {
                _behind.gameObject.layer = _stars.gameObject.layer;
                _behind.material.renderQueue = Mathf.Min(3000, _starsDrawn.sharedMaterial.renderQueue) - 1;
            }
            _behindAt = default;
        }
        if (_behindAt == BackgroundPlace.Now) return;
        _behindAt = BackgroundPlace.Now;
        // Fills the screen at its usual size, and whatever doesn't fit is cut off
        Vector2 screen = ScreenSize(camera);
        float size = Mathf.Max(screen.y, screen.x / _behindPicture.bounds.size.x);
        Place(_behind, BackgroundPlace, size, screen, 16f);
    }

    private static Vector2 ScreenSize(Camera camera)
    {
        float height = camera.orthographicSize * 2f;
        return new Vector2(height * Screen.width / Mathf.Max(1, Screen.height), height);
    }

    private static void Place(SpriteRenderer shown, Placing how, float size, Vector2 screen, float away)
    {
        size *= how.Size.Value;
        shown.transform.localScale = new Vector3(size, size, 1f);
        shown.transform.localPosition = new Vector3(how.Across.Value * screen.x, how.Up.Value * screen.y, away);
        shown.transform.localEulerAngles = new Vector3(0f, 0f, how.Turn.Value);
        shown.color = new Color(1f, 1f, 1f, how.Solid.Value);
    }

    // On the round light in the top corner until it's moved. The game keeps that light after the main menu.
    private static void Profile(bool wanted)
    {
        string name = wanted ? ProfilePicture : "";
        if (name != _cornerName)
        {
            Drop(ref _corner, ref _cornerPicture);
            _cornerName = name;
            if (name.Length > 0) _cornerPicture = Get(name, true);
        }
        if (_cornerPicture == null) return;
        if (_corner != null)
        {
            bool here = _menu != null;
            if (_corner.gameObject.activeSelf != here) _corner.gameObject.SetActive(here);
            if (here) PlaceCorner();
            return;
        }
        if (_menu == null) return;

        if (_status == null)
        {
            if (Time.unscaledTime < _nextStatusLook) return;
            _nextStatusLook = Time.unscaledTime + 1f;
            _status = UnityEngine.Object.FindObjectOfType<SignInStatusComponent>();
        }
        if (_status == null || _status.statusSprite == null || _status.statusSprite.sprite == null) return;
        SpriteRenderer light = _status.statusSprite;
        _corner = Show(_cornerPicture, light.transform, new Vector3(0f, 0f, CornerAway));
        _corner.gameObject.layer = light.gameObject.layer;
        _corner.sortingLayerID = light.sortingLayerID;
        _corner.sortingOrder = light.sortingOrder;
        _cornerAt = default;
        PlaceCorner();
    }

    private const float CornerAway = -4.5f;       // in front of the buttons and the window's frame

    private static void PlaceCorner()
    {
        if (_cornerAt == ProfilePlace.Now || _status == null || _status.statusSprite == null || _status.statusSprite.sprite == null) return;
        Camera camera = Camera.main;
        if (camera == null) return;
        _cornerAt = ProfilePlace.Now;
        // It's inside the light, which the game makes smaller
        Vector3 light = _status.statusSprite.transform.lossyScale;
        Vector2 screen = ScreenSize(camera);
        if (light.x > 0f && light.y > 0f) screen = new Vector2(screen.x / light.x, screen.y / light.y);
        Place(_corner, ProfilePlace, _status.statusSprite.sprite.bounds.size.x, screen, CornerAway);
    }

    private static SpriteRenderer Show(Sprite picture, Transform parent, Vector3 place)
    {
        var there = new GameObject("HydralumPicture");
        there.transform.SetParent(parent, false);
        there.transform.localPosition = place;
        var shown = there.AddComponent<SpriteRenderer>();
        shown.sprite = picture;
        return shown;
    }

    private static void Drop(ref SpriteRenderer shown, ref Sprite picture)
    {
        if (shown != null) UnityEngine.Object.Destroy(shown.gameObject);
        shown = null;
        Pictures.Free(picture);
        picture = null;
    }

    // A picture that can't be used is taken off again, and the window says why
    private static Sprite Get(string name, bool profile)
    {
        try { return profile ? Pictures.LoadRound(name) : Pictures.Load(name); }
        catch (Exception ex)
        {
            if (ex is not InvalidOperationException) MalumMenu.Log.LogWarning($"Main menu picture: {ex}");
            string wrong = ex is InvalidOperationException ? ex.Message : "That picture couldn't be loaded.";
            if (profile) { ProfilePicture = _cornerName = ""; ProfileProblem = wrong; }
            else { Background = _behindName = ""; BackgroundProblem = wrong; }
            return null;
        }
    }
}
