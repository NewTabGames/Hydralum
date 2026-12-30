using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEngine;

namespace MalumMenu;

// The player's own pictures, in config/Hydralum/Images
public static class Pictures
{
    public static string Dir => Path.Combine(ConfigFolders.Hydralum, "Images");

    private const long MaxBytes = 40L * 1024 * 1024;

    private static string[] _files = Array.Empty<string>();
    private static float _filesUntil;

    // The pictures in the folder. Call it on Layout only, so the number of buttons can't change part-way through an event.
    public static string[] RefreshFiles()
    {
        if (Time.unscaledTime < _filesUntil) return _files;
        _filesUntil = Time.unscaledTime + 1f;
        try
        {
            _files = Directory.Exists(Dir)
                ? Directory.GetFiles(Dir).Select(Path.GetFileName).Where(IsPicture).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray()
                : Array.Empty<string>();
        }
        catch { }
        return _files;
    }

    private static bool IsPicture(string file) =>
        new[] { ".png", ".jpg", ".jpeg" }.Any(end => file.EndsWith(end, StringComparison.OrdinalIgnoreCase));

    public static void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            Process.Start("explorer.exe", Dir);
        }
        catch { }
    }

    // One unit tall and as wide as it is. Throws an InvalidOperationException that says what's wrong with the file.
    public static Sprite Load(string file)
    {
        Texture2D picture = Read(file);
        return Keep(Sprite.Create(picture, new Rect(0, 0, picture.width, picture.height), new Vector2(0.5f, 0.5f), picture.height,
            0, SpriteMeshType.FullRect, Vector4.zero));
    }

    // The middle of it, cut out as a circle one unit wide
    public static Sprite LoadRound(string file)
    {
        Texture2D picture = Read(file);
        float side = Mathf.Min(picture.width, picture.height);
        int size = Mathf.Clamp((int)side, 64, 512);
        var part = new Vector2(side / picture.width, side / picture.height);
        Texture2D round = Copy(picture, part, (Vector2.one - part) / 2f, size, size, new Rect(0, 0, size, size), true);
        UnityEngine.Object.Destroy(picture);

        Color32[] pixels = round.GetPixels32();
        float middle = (size - 1) / 2f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float inside = size / 2f - Mathf.Sqrt((x - middle) * (x - middle) + (y - middle) * (y - middle));
                Color32 c = pixels[y * size + x];
                c.a = (byte)(c.a * Mathf.Clamp01(inside));
                pixels[y * size + x] = c;
            }
        round.SetPixels32(pixels);
        round.Apply(true, true);
        return Keep(Sprite.Create(round, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect, Vector4.zero));
    }

    // One of the game's pictures with every pixel changed. The game's own can't be read, so it's drawn and read back.
    public static Sprite Repaint(Sprite from, Func<Color32, Color32> paint)
    {
        Texture2D sheet = from.texture;
        Rect place = from.rect;
        Texture2D part = Copy(sheet, Vector2.one, Vector2.zero, sheet.width, sheet.height, place, false);
        Color32[] pixels = part.GetPixels32();
        var done = new Dictionary<int, Color32>();      // the same few colors come up again and again
        for (int i = 0; i < pixels.Length; i++)
        {
            Color32 c = pixels[i];
            if (c.a == 0) continue;
            int key = c.r | c.g << 8 | c.b << 16 | c.a << 24;
            if (!done.TryGetValue(key, out Color32 painted)) done[key] = painted = paint(c);
            pixels[i] = painted;
        }
        part.SetPixels32(pixels);
        part.Apply(false, true);
        Vector2 pivot = from.pivot;
        return Keep(Sprite.Create(part, new Rect(0, 0, part.width, part.height), new Vector2(pivot.x / place.width, pivot.y / place.height),
            from.pixelsPerUnit, 0, SpriteMeshType.FullRect, from.border));
    }

    public static void Free(Sprite sprite)
    {
        if (sprite == null) return;
        if (sprite.texture != null) UnityEngine.Object.Destroy(sprite.texture);
        UnityEngine.Object.Destroy(sprite);
    }

    // Only the graphics card keeps it. A second copy that can be read would take as much memory again.
    private static Texture2D Read(string file)
    {
        var info = new FileInfo(Path.Combine(Dir, Path.GetFileName(file)));
        if (!info.Exists) throw new InvalidOperationException("That picture isn't in the folder any more.");
        if (info.Length > MaxBytes) throw new InvalidOperationException("That picture is too big (40 MB at most).");
        var picture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
        if (!ImageConversion.LoadImage(picture, File.ReadAllBytes(info.FullName), true) || picture.width < 1 || picture.height < 1)
        {
            UnityEngine.Object.Destroy(picture);
            throw new InvalidOperationException("That picture can't be read.");
        }
        picture.wrapMode = TextureWrapMode.Clamp;
        picture.filterMode = FilterMode.Trilinear;
        picture.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        return picture;
    }

    // Draws `part` of a picture at a size, and gives back the `place` of that as one that can be read
    private static Texture2D Copy(Texture2D from, Vector2 part, Vector2 start, int width, int height, Rect place, bool smaller)
    {
        RenderTexture before = RenderTexture.active;
        RenderTexture drawn = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        try
        {
            Graphics.Blit(from, drawn, part, start);
            RenderTexture.active = drawn;
            var copy = new Texture2D((int)place.width, (int)place.height, TextureFormat.RGBA32, smaller) { wrapMode = TextureWrapMode.Clamp };
            copy.ReadPixels(place, 0, 0, false);
            copy.Apply(false);
            copy.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            return copy;
        }
        finally
        {
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(drawn);
        }
    }

    private static Sprite Keep(Sprite sprite)
    {
        sprite.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        return sprite;
    }
}
