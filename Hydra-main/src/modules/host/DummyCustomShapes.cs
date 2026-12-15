using BepInEx;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using UnityEngine;

namespace HydraMenu.modules.host
{
	// Your own Formation shapes, drawn in JSON files in BepInEx/config/Hydra/Shapes (the file name is the shape's name):
	//
	//   {
	//     "rows": [
	//       "..XXX..",
	//       ".X...X.",
	//       "XXXXXXX"
	//     ]
	//   }
	//
	// Every X (x or # work too) is a dummy; . is empty space and spaces are ignored. Rows can be any length. The shape is
	// centred on the target and its size follows the Spacing slider (the distance between neighbouring X's), and
	// automatic spawning makes exactly one dummy per X.
	internal static class DummyCustomShapes
	{
		public static readonly string FolderPath = Path.Combine(Paths.ConfigPath, "Hydra", "Shapes");

		private class CustomShape
		{
			public string name;
			public string file;
			public List<Vector2Int> cells = new List<Vector2Int>();
			public int width;
			public int height;
		}

		private static readonly List<CustomShape> shapes = new List<CustomShape>();
		private static bool loaded = false;
		public static int selected = 0;
		// Bumped on every reload, so formations rebuild with the new drawing
		public static int Version { get; private set; }
		public static string LastError { get; private set; } = "";

		public static int Count
		{
			get
			{
				EnsureLoaded();
				return shapes.Count;
			}
		}

		public static string SelectedName
		{
			get
			{
				EnsureLoaded();
				if(shapes.Count == 0) return "(none)";
				return shapes[Mathf.Clamp(selected, 0, shapes.Count - 1)].name;
			}
		}

		public static int SelectedCells
		{
			get
			{
				EnsureLoaded();
				return shapes.Count == 0 ? 0 : shapes[Mathf.Clamp(selected, 0, shapes.Count - 1)].cells.Count;
			}
		}

		public static void Cycle(int step)
		{
			EnsureLoaded();
			if(shapes.Count == 0) return;
			selected = ((selected + step) % shapes.Count + shapes.Count) % shapes.Count;
			Version++;
		}

		// The selected shape's spots, centred, `spacing` apart
		public static List<Vector2> Build(float spacing)
		{
			EnsureLoaded();
			List<Vector2> spots = new List<Vector2>();
			if(shapes.Count == 0) return spots;

			CustomShape shape = shapes[Mathf.Clamp(selected, 0, shapes.Count - 1)];
			float centreX = (shape.width - 1) / 2f;
			float centreY = (shape.height - 1) / 2f;
			foreach(Vector2Int cell in shape.cells)
			{
				spots.Add(new Vector2((cell.x - centreX) * spacing, (centreY - cell.y) * spacing));
			}
			return spots;
		}

		private static void EnsureLoaded()
		{
			if(!loaded) Reload();
		}

		// Reads every .json in the folder (making the folder, with a template, the first time)
		public static void Reload()
		{
			loaded = true;
			Version++;
			LastError = "";
			string previous = shapes.Count > 0 && selected < shapes.Count ? shapes[selected].file : null;
			shapes.Clear();

			try
			{
				if(!Directory.Exists(FolderPath))
				{
					Directory.CreateDirectory(FolderPath);
					CreateTemplate();
				}

				string[] files = Directory.GetFiles(FolderPath, "*.json");
				System.Array.Sort(files, System.StringComparer.OrdinalIgnoreCase);
				foreach(string file in files)
				{
					CustomShape shape = Load(file);
					if(shape != null) shapes.Add(shape);
				}
			}
			catch(System.Exception e)
			{
				LastError = e.Message;
				Hydra.Log.LogError($"[Custom Shapes] {e}");
			}

			// Keep the same file selected across a reload
			selected = 0;
			for(int i = 0; i < shapes.Count; i++)
			{
				if(shapes[i].file == previous) selected = i;
			}
		}

		private static CustomShape Load(string file)
		{
			try
			{
				JsonDocumentOptions options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
				using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file), options);
				JsonElement root = document.RootElement;

				CustomShape shape = new CustomShape
				{
					file = file,
					// The file's name is the shape's name: rename the file to rename the shape
					name = Path.GetFileNameWithoutExtension(file),
				};

				if(!root.TryGetProperty("rows", out JsonElement rows) || rows.ValueKind != JsonValueKind.Array)
				{
					LastError = $"{Path.GetFileName(file)} has no \"rows\" list.";
					return null;
				}

				int y = 0;
				foreach(JsonElement row in rows.EnumerateArray())
				{
					// Spaces only separate cells (so the box looks square in a text editor)
					string line = (row.ValueKind == JsonValueKind.String ? row.GetString() ?? "" : "").Replace(" ", "");
					for(int x = 0; x < line.Length; x++)
					{
						char c = line[x];
						if(c == 'X' || c == 'x' || c == '#') shape.cells.Add(new Vector2Int(x, y));
					}
					shape.width = Mathf.Max(shape.width, line.Length);
					y++;
				}
				shape.height = y;

				// Trim empty border rows/columns, so the drawing is centred on what's actually drawn
				if(shape.cells.Count > 0)
				{
					int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
					foreach(Vector2Int cell in shape.cells)
					{
						minX = Mathf.Min(minX, cell.x); maxX = Mathf.Max(maxX, cell.x);
						minY = Mathf.Min(minY, cell.y); maxY = Mathf.Max(maxY, cell.y);
					}
					for(int i = 0; i < shape.cells.Count; i++) shape.cells[i] = new Vector2Int(shape.cells[i].x - minX, shape.cells[i].y - minY);
					shape.width = maxX - minX + 1;
					shape.height = maxY - minY + 1;
				}

				return shape;
			}
			catch(System.Exception e)
			{
				LastError = $"{Path.GetFileName(file)}: {e.Message}";
				Hydra.Log.LogWarning($"[Custom Shapes] Couldn't read {file}: {e.Message}");
				return null;
			}
		}

		// Writes a blank box to draw in (never overwrites a file), and returns its path
		public static string CreateTemplate(int width = 15, int height = 15)
		{
			Directory.CreateDirectory(FolderPath);

			string path = Path.Combine(FolderPath, "my_shape.json");
			for(int n = 2; File.Exists(path); n++) path = Path.Combine(FolderPath, $"my_shape_{n}.json");

			// Cells separated by spaces: about as wide as tall in a text editor, so a square box looks square
			string blank = string.Join(" ", System.Linq.Enumerable.Repeat(".", width));
			List<string> lines = new List<string>
			{
				"{",
				"  \"help\": \"Replace a . with X wherever a dummy should stand. Spaces are ignored. Add or remove rows and dots to change the size, then press Reload in the Dummies tab.\",",
				"  \"rows\": [",
			};
			for(int i = 0; i < height; i++) lines.Add($"    \"{blank}\"{(i < height - 1 ? "," : "")}");
			lines.Add("  ]");
			lines.Add("}");

			File.WriteAllLines(path, lines);
			return path;
		}
	}
}
