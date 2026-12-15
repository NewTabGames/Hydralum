using UnityEngine;

namespace HydraMenu.modules.host
{
	// Hand animation paths, ported from MalumMenuPlus's Hand Animation (Cheats/MalumCheats.cs HandAnimationCheat).
	// These give the hand's position over time around a centre point (a player's feet position). DummyMover's
	// Pattern mode scales them up and moves the dummies' bodies along them.
	internal static class DummyHands
	{
		public static readonly string[] PatternNames =
		{
			"Figure 8", "Boomerang", "Barrage", "Tornado",
		};

		public const int Barrage = 2;

		// `t` is already scaled by the speed setting; `facing` is 1 when the centre faces right, -1 when left
		public static Vector2 Position(int pattern, Vector2 center, float facing, float t, float radius)
		{
			Vector2 hand = center;
			switch(pattern)
			{
				case 0: // Figure 8
					hand.x = center.x + Mathf.Sin(t) * radius;
					hand.y = center.y + 0.36f + Mathf.Sin(2f * t) * (radius * 0.5f);
					break;

				case 1: // Boomerang: out in front in an arc, and back
				{
					float bt = t * 1.8f;
					hand.x = center.x + (1f - Mathf.Cos(bt)) * (radius * 1.25f) * facing;
					hand.y = center.y + 0.40f + Mathf.Sin(bt) * (radius * 0.65f);
					break;
				}

				case 3: // Tornado: a corkscrew up and down
				{
					float vertical = Mathf.Sin(t * 0.8f);
					float r = radius * (0.35f + (vertical + 1f) * 0.3f);
					hand.x = center.x + Mathf.Cos(t * 2.8f) * r;
					hand.y = center.y + 0.35f + vertical * 0.45f;
					break;
				}
			}

			return hand;
		}

		// Barrage: a flurry of punches. Each dummy is one fist: it shoots straight out in front of the player and
		// snaps back, about three times a second. The fists are staggered in time and spread over different
		// heights, so there is always a fist going out somewhere - like a wall of punches.
		public static Vector2 BarrageOffset(int index, int count, float facing, float t)
		{
			count = Mathf.Max(1, count);

			// Each fist starts its punch at a different moment
			float cycle = t * 1.2f + index / (float)count;
			float p = cycle - Mathf.Floor(cycle);

			// Out fast, a short hold at full reach, back fast
			float reach;
			if(p < 0.35f) reach = Mathf.SmoothStep(0f, 1f, p / 0.35f);
			else if(p < 0.5f) reach = 1f;
			else reach = 1f - Mathf.SmoothStep(0f, 1f, (p - 0.5f) / 0.5f);

			// Spread the fists over heights; neighbours in time land on different heights
			int lane = (index * 3) % count;
			float height = count == 1 ? 0f : lane / (float)(count - 1) - 0.5f;
			// Each punch comes in at a slightly different angle
			float wobble = Mathf.Sin(index * 12.9898f + Mathf.Floor(cycle) * 4.1f) * 0.08f;

			float x = (0.35f + reach * 1.15f) * facing;
			float y = 0.36f + height * 0.9f + wobble * reach;
			return new Vector2(x, y);
		}
	}
}
