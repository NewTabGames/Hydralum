using System.Collections.Generic;
using UnityEngine;

namespace HydraMenu.ui
{
	public class Styles
	{
		public enum UIColors
		{
			Azure,
			Carbon,
			Cardinal,
			Pesto,
			Pumpkin,
			White,
			Violet
		}

		public static Dictionary<UIColors, Color> ColorValues = new Dictionary<UIColors, Color>()
		{
			{ UIColors.Azure, new Color(0.0f, 0.50f, 1f) }, // #007FFF
			{ UIColors.Carbon, new Color(0.07f, 0.07f, 0.07f) }, // #222222
			{ UIColors.Cardinal, new Color(0.77f, 0.12f, 0.23f) }, // #C41E3A
			{ UIColors.Pesto, new Color(0.05f, 0.5f, 0.13f) }, // #119922
			{ UIColors.Pumpkin, new Color(1.0f, 0.18f, 0.04f) }, // #FF7518
			{ UIColors.White, new Color(0.95f, 0.95f, 0.97f) }, // #F0EFDF
			{ UIColors.Violet, new Color(0.5f, 0f, 1f) } // #7F00FF
		};

		public static float menuOpacity = 0.85f;
		public static UIColors primaryColor = UIColors.Azure;

		private static readonly Dictionary<string, Texture2D> CachedTextures = new Dictionary<string, Texture2D>();

		private static GUIStyle _MainBox;
		public static GUIStyle MainBox => Cached(ref _MainBox, BuildMainBox);

		private static GUIStyle BuildMainBox()
		{
			{
				GUIStyle style = new GUIStyle();

				Texture2D background = CreateColoredTexture("MainBox", ColorValues[UIColors.Carbon], menuOpacity);
				style.normal.background = background;

				style.normal.textColor = Color.white;
				style.alignment = TextAnchor.UpperCenter;
				style.padding.top = 5;
				// The product of the font size and the UI scale will result in a float value with decimal values
				// which would get truncated if we cast this into an int
				// however this is rather insignificant as the font size would be at most one unit off
				style.fontSize = (int)(13 * MainUI.scale);

				return style;
			}
		}

		private static GUIStyle _SectionBox;
		public static GUIStyle SectionBox => Cached(ref _SectionBox, BuildSectionBox);

		private static GUIStyle BuildSectionBox()
		{
			{
				GUIStyle style = new GUIStyle();

				style.normal.textColor = ColorValues[UIColors.White];
				style.alignment = TextAnchor.MiddleLeft;
				style.padding.bottom = 1;
				style.padding.left = (int)(8 * MainUI.scale);
				style.fontSize = (int)(14 * MainUI.scale);

				return style;
			}
		}

		private static GUIStyle _SectionBoxActive;
		public static GUIStyle SectionBoxActive => Cached(ref _SectionBoxActive, BuildSectionBoxActive);

		private static GUIStyle BuildSectionBoxActive()
		{
			{
				GUIStyle style = new GUIStyle();

				Texture2D background = CreateColoredTexture("SectionBoxActive", Color.white);
				style.normal.background = background;

				style.normal.textColor = ColorValues[UIColors.White];
				style.alignment = TextAnchor.MiddleLeft;
				style.padding.bottom = 1;
				style.padding.left = (int)(13 * MainUI.scale);
				style.fontSize = (int)(MainUI.scale * 14);

				return style;
			}
		}

		private static GUIStyle _PlayerBox;
		public static GUIStyle PlayerBox => Cached(ref _PlayerBox, BuildPlayerBox);

		private static GUIStyle BuildPlayerBox()
		{
			{
				GUIStyle style = new GUIStyle();

				style.normal.textColor = ColorValues[UIColors.White];
				style.alignment = TextAnchor.MiddleLeft;
				style.clipping = TextClipping.Clip;
				style.padding.left = (int)(10 * MainUI.scale);
				style.richText = true;
				style.fontSize = (int)(13 * MainUI.scale);

				return style;
			}
		}

		private static GUIStyle _PlayerBoxActive;
		public static GUIStyle PlayerBoxActive => Cached(ref _PlayerBoxActive, BuildPlayerBoxActive);

		private static GUIStyle BuildPlayerBoxActive()
		{
			{
				GUIStyle style = new GUIStyle();

				Texture2D background = CreateColoredTexture("PlayerBoxActive", Color.white);
				style.normal.background = background;

				style.normal.textColor = ColorValues[UIColors.White];
				style.alignment = TextAnchor.MiddleLeft;
				style.clipping = TextClipping.Clip;
				style.padding.left = (int)(10 * MainUI.scale);
				style.richText = true;
				style.fontSize = (int)(13 * MainUI.scale);

				return style;
			}
		}

		// Styles are made once and reused: making a new one every time (every row, every frame) created a lot of
		// throwaway memory while the menu was open, which forced the regular cleanup pauses (stutter). They're
		// remade when the menu size or opacity changes, or the theme textures are cleared.
		private static float _cacheScale = -1f, _cacheOpacity = -1f;
		private static readonly Dictionary<string, GUIStyle> CachedColorBoxes = new Dictionary<string, GUIStyle>();

		private static int _textureCheckFrame = -1;

		private static void CheckCache()
		{
			// Once a frame, make sure no cached texture was destroyed (e.g. unloaded); if one was, rebuild
			if(_textureCheckFrame != Time.frameCount)
			{
				_textureCheckFrame = Time.frameCount;
				bool lost = false;
				foreach(var tex in CachedTextures.Values) if(tex == null) { lost = true; break; }
				if(lost)
				{
					var dead = new List<string>();
					foreach(var pair in CachedTextures) if(pair.Value == null) dead.Add(pair.Key);
					foreach(var key in dead) CachedTextures.Remove(key);
					ResetStyles();
				}
			}

			if(_cacheScale == MainUI.scale && _cacheOpacity == menuOpacity) return;
			_cacheScale = MainUI.scale;
			_cacheOpacity = menuOpacity;
			ResetStyles();
		}

		private static void ResetStyles()
		{
			_MainBox = _SectionBox = _SectionBoxActive = _PlayerBox = _PlayerBoxActive = null;
			CachedColorBoxes.Clear();
		}

		private static GUIStyle Cached(ref GUIStyle field, System.Func<GUIStyle> build)
		{
			CheckCache();
			return field ??= build();
		}

		public static GUIStyle CreateCrewmateColorBox(string colorName, Color color)
		{
			CheckCache();
			if(CachedColorBoxes.TryGetValue(colorName, out GUIStyle cached)) return cached;
			GUIStyle style = BuildCrewmateColorBox(colorName, color);
			CachedColorBoxes[colorName] = style;
			return style;
		}

		private static GUIStyle BuildCrewmateColorBox(string colorName, Color color)
		{
			GUIStyle style = new GUIStyle();

			Texture2D background = CreateColoredTexture(colorName, color);
			style.normal.background = background;

			return style;
		}

		private static Texture2D CreateColoredTexture(string textureName, Color color, float opacity = 1.0f)
		{
			CachedTextures.TryGetValue(textureName, out Texture2D background);
			if(background != null) return background;

			Hydra.Log.LogInfo($"Cache lookup for texture {textureName} returned a miss, creating the required texture...");

			// Kept through scene changes: the game unloads unused assets when the scene changes, and a cached style
			// pointing at an unloaded texture draws see-through
			background = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
			background.SetPixel(0, 0, color.SetAlpha(opacity));
			background.Apply();

			CachedTextures[textureName] = background;
			return background;
		}

		public static void ClearCache()
		{
			foreach(Texture2D texture in CachedTextures.Values)
			{
				Object.Destroy(texture);
			}
			CachedTextures.Clear();
			ResetStyles();   // the cached styles point at the textures just destroyed
		}
	}
}