using System.Collections.Generic;
using UnityEngine;

namespace HydraMenu.modules.host
{
	// Walking routes around the ship's walls for the dummies (Do Tasks, Vent): A* over a grid laid across the map,
	// where a step between two neighbouring cells is allowed if nothing solid is between them. Steps are only
	// checked when the search reaches them, and remembered for the rest of the game.
	internal static class DummyNav
	{
		private const float Cell = 0.35f;
		// Each step is checked along the body's centre and both edges (see BodyHalfWidth)
		private const float DefaultHalfWidth = 0.25f;
		private static float halfWidth = DefaultHalfWidth;
		private const int MaxExpanded = 2000;

		private static ShipStatus builtFor;
		private static Vector2 origin;
		private static int width, height;
		// Per cell and direction: 0 not checked yet, 1 clear, 2 blocked
		private static byte[] steps;

		private static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
		private static readonly int[] DY = { 0, 0, 1, -1, 1, -1, 1, -1 };

		private static bool Ready()
		{
			ShipStatus ship = ShipStatus.Instance;
			if(ship == null) return false;
			if(builtFor == ship && steps != null) return true;

			// The map's extent, from everything players walk to
			Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
			void Include(Vector2 p) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
			if(ship.AllConsoles != null) foreach(global::Console console in ship.AllConsoles) if(console != null) Include(console.transform.position);
			if(ship.AllVents != null) foreach(Vent vent in ship.AllVents) if(vent != null) Include(vent.transform.position);
			if(min.x == float.MaxValue) return false;

			min -= Vector2.one * 4f;
			max += Vector2.one * 4f;
			origin = min;
			width = Mathf.CeilToInt((max.x - min.x) / Cell) + 1;
			height = Mathf.CeilToInt((max.y - min.y) / Cell) + 1;
			steps = new byte[width * height * 8];
			builtFor = ship;
			halfWidth = BodyHalfWidth(PlayerControl.LocalPlayer);
			return true;
		}

		private static Vector2 Center(int x, int y) => origin + new Vector2(x * Cell, y * Cell);

		private static bool Inside(int x, int y) => x >= 0 && y >= 0 && x < width && y < height;

		// Whether a body can walk straight from a to b (feet = where its collider sits relative to its position)
		public static bool Clear(Vector2 a, Vector2 b, Vector2 feet) => Clear(a, b, feet, halfWidth);

		public static bool Clear(Vector2 a, Vector2 b, Vector2 feet, float half)
		{
			Vector2 direction = b - a;
			if(direction.sqrMagnitude < 0.000001f) return true;
			Vector2 side = new Vector2(-direction.y, direction.x).normalized * half;
			a += feet;
			b += feet;
			int mask = global::Constants.ShipAndObjectsMask;
			return !PhysicsHelpers.AnythingBetween(a, b, mask, false)
				&& !PhysicsHelpers.AnythingBetween(a + side, b + side, mask, false)
				&& !PhysicsHelpers.AnythingBetween(a - side, b - side, mask, false);
		}

		// Half the width of a player's body (their feet collider), with a little margin so they pass things
		// without touching them
		public static float BodyHalfWidth(PlayerControl player)
		{
			try
			{
				CircleCollider2D circle = player != null && player.Collider != null ? player.Collider.TryCast<CircleCollider2D>() : null;
				if(circle != null)
					return Mathf.Clamp(circle.radius * Mathf.Abs(circle.transform.lossyScale.x) + 0.04f, 0.14f, 0.4f);
			}
			catch { }
			return DefaultHalfWidth;
		}

		private static bool Step(int x, int y, int dir, Vector2 feet)
		{
			int index = (y * width + x) * 8 + dir;
			if(steps[index] == 0) steps[index] = Clear(Center(x, y), Center(x + DX[dir], y + DY[dir]), feet) ? (byte)1 : (byte)2;
			return steps[index] == 1;
		}

		// Waypoints from `from` to (as near as it can get to) `to`, or null if there's no map
		public static List<Vector2> FindPath(Vector2 from, Vector2 to, Vector2 feet, float arriveWithin = 0.6f)
		{
			if(!Ready()) return null;

			int sx = Mathf.Clamp(Mathf.RoundToInt((from.x - origin.x) / Cell), 0, width - 1);
			int sy = Mathf.Clamp(Mathf.RoundToInt((from.y - origin.y) / Cell), 0, height - 1);
			int start = sy * width + sx;

			Dictionary<int, float> cost = new Dictionary<int, float> { [start] = 0f };
			Dictionary<int, int> cameFrom = new Dictionary<int, int>();
			HashSet<int> closed = new HashSet<int>();
			Heap open = new Heap();
			open.Push(start, Vector2.Distance(from, to));

			// Wedged against something, so the nearest cell has no way out: also start from any clear cell close by
			bool stuck = true;
			for(int dir = 0; dir < 8 && stuck; dir++) stuck = !Inside(sx + DX[dir], sy + DY[dir]) || !Step(sx, sy, dir, feet);
			if(stuck)
			{
				for(int ox = -2; ox <= 2; ox++)
				{
					for(int oy = -2; oy <= 2; oy++)
					{
						int nx = sx + ox, ny = sy + oy;
						if((ox == 0 && oy == 0) || !Inside(nx, ny) || !Clear(from, Center(nx, ny), feet)) continue;
						int cell = ny * width + nx;
						float c = Vector2.Distance(from, Center(nx, ny));
						cost[cell] = c;
						cameFrom[cell] = start;
						open.Push(cell, c + Vector2.Distance(Center(nx, ny), to));
					}
				}
			}

			int best = start;
			float bestDistance = Vector2.Distance(Center(sx, sy), to);
			int expanded = 0;
			int reached = -1;

			while(open.Count > 0 && expanded < MaxExpanded)
			{
				int current = open.Pop();
				if(!closed.Add(current)) continue;
				int cx = current % width, cy = current / width;
				Vector2 here = Center(cx, cy);
				expanded++;

				float distance = Vector2.Distance(here, to);
				if(distance < bestDistance) { bestDistance = distance; best = current; }
				if(distance <= arriveWithin) { reached = current; break; }

				float soFar = cost[current];
				for(int dir = 0; dir < 8; dir++)
				{
					int nx = cx + DX[dir], ny = cy + DY[dir];
					if(!Inside(nx, ny) || !Step(cx, cy, dir, feet)) continue;

					int next = ny * width + nx;
					float nextCost = soFar + (dir < 4 ? Cell : Cell * 1.4142f);
					if(cost.TryGetValue(next, out float known) && known <= nextCost) continue;

					cost[next] = nextCost;
					cameFrom[next] = current;
					open.Push(next, nextCost + Vector2.Distance(Center(nx, ny), to));
				}
			}

			// Couldn't get all the way (a console behind a desk, say): as close as it got
			int end = reached >= 0 ? reached : best;
			List<Vector2> cells = new List<Vector2>();
			for(int at = end; ; at = cameFrom[at])
			{
				cells.Add(Center(at % width, at / width));
				if(!cameFrom.ContainsKey(at)) break;
			}
			cells.Reverse();
			cells[0] = from;

			// Straighten it: skip every waypoint that can be walked past in a straight line
			List<Vector2> path = new List<Vector2>();
			int i = 0;
			while(i < cells.Count - 1)
			{
				int far = i + 1;
				for(int j = Mathf.Min(cells.Count - 1, i + 12); j > i + 1; j--)
				{
					if(Clear(cells[i], cells[j], feet)) { far = j; break; }
				}
				path.Add(cells[far]);
				i = far;
			}
			return path;
		}

		// A small binary min-heap of (cell, priority)
		private class Heap
		{
			private readonly List<int> items = new List<int>();
			private readonly List<float> keys = new List<float>();
			public int Count => items.Count;

			public void Push(int item, float key)
			{
				items.Add(item);
				keys.Add(key);
				int i = items.Count - 1;
				while(i > 0)
				{
					int parent = (i - 1) / 2;
					if(keys[parent] <= keys[i]) break;
					Swap(i, parent);
					i = parent;
				}
			}

			public int Pop()
			{
				int top = items[0];
				int last = items.Count - 1;
				Swap(0, last);
				items.RemoveAt(last);
				keys.RemoveAt(last);

				int i = 0;
				while(true)
				{
					int left = i * 2 + 1, right = left + 1, smallest = i;
					if(left < items.Count && keys[left] < keys[smallest]) smallest = left;
					if(right < items.Count && keys[right] < keys[smallest]) smallest = right;
					if(smallest == i) break;
					Swap(i, smallest);
					i = smallest;
				}
				return top;
			}

			private void Swap(int a, int b)
			{
				(items[a], items[b]) = (items[b], items[a]);
				(keys[a], keys[b]) = (keys[b], keys[a]);
			}
		}
	}
}
