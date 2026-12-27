using System;
using UnityEngine;

namespace HydraMenu.ui
{
	// MalumMenu's Streamer Mode (Config tab): it moves both menus out of recordings, and anything Hydra draws in the
	// game itself is hidden while it's on.
	internal static class StreamerMode
	{
		private const string StateDataKey = "HydralumStreamerMode";

		private static int checkedFrame = -1;
		private static bool isOn;

		public static bool IsOn
		{
			get
			{
				if(checkedFrame != Time.frameCount)
				{
					checkedFrame = Time.frameCount;
					try { isOn = AppDomain.CurrentDomain.GetData(StateDataKey) is bool on && on; }
					catch { isOn = false; }
				}
				return isOn;
			}
		}
	}
}
