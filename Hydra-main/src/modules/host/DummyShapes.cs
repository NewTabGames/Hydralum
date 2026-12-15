using System.Collections.Generic;
using UnityEngine;

namespace HydraMenu.modules.host
{
	// Spot layouts for dummy formations, as offsets from the formation's centre (world units, y up).
	internal static class DummyShapes
	{
		public enum Shape
		{
			Circle,
			Grid,
			Heart,
			Line,
			Text,
			Cross,
			Custom,
		}

		public static readonly string[] ShapeNames = { "Circle", "Grid", "Heart", "Line", "Text", "Cross", "Custom" };

		public static List<Vector2> Build(Shape shape, int count, float spacing, string text)
		{
			switch(shape)
			{
				case Shape.Circle: return Circle(count, spacing);
				case Shape.Grid: return Grid(count, spacing);
				case Shape.Heart: return Heart(count, spacing);
				case Shape.Line: return Line(count, spacing);
				case Shape.Text: return Text(text, spacing);
				case Shape.Cross: return Cross(count, spacing);
				case Shape.Custom: return DummyCustomShapes.Build(spacing);
				default: return Circle(count, spacing);
			}
		}

		// A Christian (Latin) cross: a tall upright, and a crossbar a quarter of the way down, 0.6 of its height
		// wide. The dummies are spread along both, `spacing` apart.
		public static List<Vector2> Cross(int count, float spacing)
		{
			List<Vector2> spots = new List<Vector2>();
			if(count <= 0) return spots;

			// Each arm of the crossbar gets this share; the rest go on the upright
			int perArm = Mathf.Max(1, Mathf.RoundToInt(count * 0.3f / 1.6f));
			int upright = Mathf.Max(2, count - perArm * 2);

			float height = spacing * (upright - 1);
			float top = height / 2f;
			for(int i = 0; i < upright; i++) spots.Add(new Vector2(0f, top - i * spacing));

			// The crossbar meets the upright here (sitting on the nearest upright spot keeps it even)
			float barY = top - Mathf.Round(upright / 4f) * spacing;
			for(int i = 1; i <= perArm; i++)
			{
				spots.Add(new Vector2(-i * spacing, barY));
				spots.Add(new Vector2(i * spacing, barY));
			}
			return spots;
		}

		// Evenly spaced ring, sized so neighbours are `spacing` apart (never smaller than a small ring)
		public static List<Vector2> Circle(int count, float spacing)
		{
			List<Vector2> spots = new List<Vector2>();
			if(count <= 0) return spots;

			float radius = Mathf.Max(spacing * count / (2f * Mathf.PI), 0.8f);
			for(int i = 0; i < count; i++)
			{
				float angle = i * Mathf.PI * 2f / count;
				spots.Add(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
			}
			return spots;
		}

		// `columns` x `rows`, `spacing` apart, centred
		public static List<Vector2> Grid(int columns, int rows, float spacing)
		{
			List<Vector2> spots = new List<Vector2>();
			for(int row = 0; row < rows; row++)
			{
				for(int column = 0; column < columns; column++)
				{
					spots.Add(new Vector2((column - (columns - 1) / 2f) * spacing, ((rows - 1) / 2f - row) * spacing));
				}
			}
			return spots;
		}

		public static List<Vector2> Grid(int count, float spacing)
		{
			List<Vector2> spots = new List<Vector2>();
			if(count <= 0) return spots;

			int columns = Mathf.CeilToInt(Mathf.Sqrt(count));
			int rows = Mathf.CeilToInt(count / (float)columns);
			for(int i = 0; i < count; i++)
			{
				int column = i % columns;
				int row = i / columns;
				spots.Add(new Vector2((column - (columns - 1) / 2f) * spacing, ((rows - 1) / 2f - row) * spacing));
			}
			return spots;
		}

		// The classic heart curve, scaled so neighbours along the outline are about `spacing` apart
		public static List<Vector2> Heart(int count, float spacing)
		{
			List<Vector2> spots = new List<Vector2>();
			if(count <= 0) return spots;

			const int samples = 400;
			List<Vector2> outline = new List<Vector2>(samples);
			float perimeter = 0f;
			for(int i = 0; i < samples; i++)
			{
				outline.Add(HeartPoint(i * Mathf.PI * 2f / samples));
				if(i > 0) perimeter += Vector2.Distance(outline[i], outline[i - 1]);
			}
			perimeter += Vector2.Distance(outline[samples - 1], outline[0]);

			float scale = Mathf.Max(spacing * count / perimeter, 0.05f);

			// Walk the outline and drop a spot every perimeter/count, so spacing is even along the curve
			float step = perimeter / count;
			float walked = 0f;
			float nextSpot = 0f;
			for(int i = 0; i < samples && spots.Count < count; i++)
			{
				Vector2 a = outline[i];
				Vector2 b = outline[(i + 1) % samples];
				float segment = Vector2.Distance(a, b);
				while(spots.Count < count && nextSpot <= walked + segment)
				{
					float f = segment > 0f ? (nextSpot - walked) / segment : 0f;
					spots.Add(Vector2.Lerp(a, b, f) * scale);
					nextSpot += step;
				}
				walked += segment;
			}
			return spots;
		}

		private static Vector2 HeartPoint(float t)
		{
			float x = 16f * Mathf.Pow(Mathf.Sin(t), 3);
			float y = 13f * Mathf.Cos(t) - 5f * Mathf.Cos(2f * t) - 2f * Mathf.Cos(3f * t) - Mathf.Cos(4f * t);
			return new Vector2(x, y);
		}

		public static List<Vector2> Line(int count, float spacing)
		{
			List<Vector2> spots = new List<Vector2>();
			for(int i = 0; i < count; i++) spots.Add(new Vector2((i - (count - 1) / 2f) * spacing, 0f));
			return spots;
		}

		// Text in a 5x7 pixel font, one dummy per lit pixel, centred on the target
		public static List<Vector2> Text(string text, float spacing)
		{
			List<Vector2> spots = new List<Vector2>();
			if(string.IsNullOrEmpty(text)) return spots;

			text = text.ToUpperInvariant();

			// Total width: every glyph's own width, one empty column between letters
			int width = 0;
			foreach(char ch in text)
			{
				if(Font.TryGetValue(ch, out string[] g)) width += g[0].Length + 1;
			}
			width = Mathf.Max(0, width - 1);

			int left = 0;
			foreach(char ch in text)
			{
				if(!Font.TryGetValue(ch, out string[] glyph)) continue;

				for(int row = 0; row < 7; row++)
				{
					for(int column = 0; column < glyph[row].Length; column++)
					{
						if(glyph[row][column] != '#') continue;

						float x = (left + column - (width - 1) / 2f) * spacing;
						// Centred on the target
						float y = (3 - row) * spacing;
						spots.Add(new Vector2(x, y));
					}
				}
				left += glyph[0].Length + 1;
			}
			return spots;
		}

		// Scrolling text: the text as a strip of 7-pixel columns (one empty column between letters, a gap after the
		// end so it loops), read through a window `width` columns wide.
		//
		// Each lit pixel of the endlessly repeated strip has a running number K; dummy j shows the visible pixel with
		// K % count == j. The visible pixels are always a run of at most `count` consecutive numbers, so no two share
		// a dummy, and as a pixel slides off the left its dummy goes round to the right edge for the next one.
		public class ScrollStrip
		{
			public readonly List<byte> columns = new List<byte>();
			// Lit pixels before each column, and in total
			public readonly List<int> firstPixel = new List<int>();
			public int pixels;
			public int Length => columns.Count;
			// The most pixels ever visible at once through `width`
			public int count;
			public int width;
		}

		public static ScrollStrip BuildScrollStrip(string text, int width)
		{
			ScrollStrip strip = new ScrollStrip();
			text = (text ?? "").ToUpperInvariant();
			foreach(char ch in text)
			{
				if(!Font.TryGetValue(ch, out string[] glyph)) continue;
				for(int column = 0; column < glyph[0].Length; column++)
				{
					byte mask = 0;
					for(int row = 0; row < 7; row++) if(glyph[row][column] == '#') mask |= (byte)(1 << row);
					strip.columns.Add(mask);
				}
				strip.columns.Add(0);
			}
			// A gap before it comes round again
			for(int i = 0; i < 5; i++) strip.columns.Add(0);

			foreach(byte mask in strip.columns)
			{
				strip.firstPixel.Add(strip.pixels);
				for(int row = 0; row < 7; row++) if((mask & (1 << row)) != 0) strip.pixels++;
			}

			strip.width = Mathf.Clamp(width, 1, strip.Length);
			// Busiest window: the visible columns only change at whole-column offsets, so slide a window of
			// `width` columns along the (looping) strip
			int L = strip.Length;
			int[] perColumn = new int[L];
			for(int c = 0; c < L; c++) for(int row = 0; row < 7; row++) if((strip.columns[c] & (1 << row)) != 0) perColumn[c]++;
			int window = 0;
			for(int c = 0; c < strip.width; c++) window += perColumn[c % L];
			strip.count = window;
			for(int start = 1; start < L; start++)
			{
				window += perColumn[(start + strip.width - 1) % L] - perColumn[start - 1];
				strip.count = Mathf.Max(strip.count, window);
			}
			return strip;
		}

		private static void ForEachVisible(ScrollStrip strip, float offset, System.Action<long, float, int> visit)
		{
			int L = strip.Length;
			if(L == 0) return;
			long start = (long)Mathf.Floor(offset);
			for(long C = start; C <= start + strip.width; C++)
			{
				float x = C - offset;
				if(x < 0f || x >= strip.width) continue;
				int c = (int)(((C % L) + L) % L);
				long lap = (C - c) / L;
				byte mask = strip.columns[c];
				int k = strip.firstPixel[c];
				for(int row = 0; row < 7; row++)
				{
					if((mask & (1 << row)) == 0) continue;
					visit(k + lap * strip.pixels, x, row);
					k++;
				}
			}
		}

		// Where each of the strip's `count` dummies stands at this scroll offset; the ones waiting for their next
		// pixel stand at the right edge, in that pixel's row
		public static List<Vector2> ScrollSpots(ScrollStrip strip, float offset, float spacing)
		{
			int n = Mathf.Max(1, strip.count);
			Vector2?[] cells = new Vector2?[n];
			long lastK = -1;
			ForEachVisible(strip, offset, (k, x, row) =>
			{
				cells[(int)(k % n)] = new Vector2(x, row);
				if(k > lastK) lastK = k;
			});

			if(lastK < 0) lastK = (long)Mathf.Floor(offset / Mathf.Max(1, strip.Length)) * strip.pixels;
			List<Vector2> spots = new List<Vector2>(n);
			for(int j = 0; j < n; j++)
			{
				Vector2 cell;
				if(cells[j].HasValue) cell = cells[j].Value;
				else
				{
					// This dummy's next pixel, and its row
					long ahead = ((j - lastK) % n + n) % n;
					if(ahead == 0) ahead = n;
					long nextK = lastK + ahead;
					// Queued up just past the right edge in order, so none share a spot
					cell = new Vector2(strip.width + (ahead - 1) * 0.15f, RowOf(strip, (int)(nextK % Mathf.Max(1, strip.pixels))));
				}
				spots.Add(new Vector2((cell.x - (strip.width - 1) / 2f) * spacing, (3 - cell.y) * spacing));
			}
			return spots;
		}

		private static int RowOf(ScrollStrip strip, int pixel)
		{
			for(int c = 0; c < strip.Length; c++)
			{
				byte mask = strip.columns[c];
				int k = strip.firstPixel[c];
				for(int row = 0; row < 7; row++)
				{
					if((mask & (1 << row)) == 0) continue;
					if(k == pixel) return row;
					k++;
				}
			}
			return 3;
		}

		public static bool IsSupportedCharacter(char c)
		{
			return Font.ContainsKey(char.ToUpperInvariant(c));
		}

		// 5x7 pixel font (the classic sign font); each glyph is as wide as its strings, letters one column apart
		private static readonly Dictionary<char, string[]> Font = new Dictionary<char, string[]>
		{
			{ 'A', new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" } },
			{ 'B', new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." } },
			{ 'C', new[] { ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###." } },
			{ 'D', new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." } },
			{ 'E', new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" } },
			{ 'F', new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#...." } },
			{ 'G', new[] { ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".###." } },
			{ 'H', new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" } },
			{ 'I', new[] { "###", ".#.", ".#.", ".#.", ".#.", ".#.", "###" } },
			{ 'J', new[] { "..###", "...#.", "...#.", "...#.", "#..#.", "#..#.", ".##.." } },
			{ 'K', new[] { "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#" } },
			{ 'L', new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" } },
			{ 'M', new[] { "#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#" } },
			{ 'N', new[] { "#...#", "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#" } },
			{ 'O', new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." } },
			{ 'P', new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." } },
			{ 'Q', new[] { ".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#" } },
			{ 'R', new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" } },
			{ 'S', new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." } },
			{ 'T', new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." } },
			{ 'U', new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." } },
			{ 'V', new[] { "#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.." } },
			{ 'W', new[] { "#...#", "#...#", "#...#", "#.#.#", "#.#.#", "#.#.#", ".#.#." } },
			{ 'X', new[] { "#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#" } },
			{ 'Y', new[] { "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.." } },
			{ 'Z', new[] { "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####" } },
			{ '0', new[] { ".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###." } },
			{ '1', new[] { "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###." } },
			{ '2', new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####" } },
			{ '3', new[] { "####.", "....#", "....#", ".###.", "....#", "....#", "####." } },
			{ '4', new[] { "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#." } },
			{ '5', new[] { "#####", "#....", "####.", "....#", "....#", "#...#", ".###." } },
			{ '6', new[] { ".###.", "#....", "#....", "####.", "#...#", "#...#", ".###." } },
			{ '7', new[] { "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..." } },
			{ '8', new[] { ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###." } },
			{ '9', new[] { ".###.", "#...#", "#...#", ".####", "....#", "....#", ".###." } },
			{ '!', new[] { "#", "#", "#", "#", "#", ".", "#" } },
			{ '?', new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".....", "..#.." } },
			{ '.', new[] { ".", ".", ".", ".", ".", ".", "#" } },
			{ '-', new[] { "...", "...", "...", "###", "...", "...", "..." } },
			{ ' ', new[] { "...", "...", "...", "...", "...", "...", "..." } },
		};
	}
}
