using BepInEx;
using System.IO;

namespace HydraMenu
{
	// Files shared by the Hydralum menus live in BepInEx/config/Hydralum; Hydra's own are in BepInEx/config/Hydra.
	public static class ConfigFolders
	{
		public static string Hydralum => Path.Combine(Paths.ConfigPath, "Hydralum");

		// Files from older versions sat loose in BepInEx/config. Has to run before anything reads them.
		public static void MoveOldFiles()
		{
			string root = Paths.ConfigPath;
			try { Directory.CreateDirectory(Hydralum); } catch { }

			MoveFile(Path.Combine(root, "HydralumChat.token"), Path.Combine(Hydralum, "HydralumChat.token"));
			MoveFolder(Path.Combine(root, "CThemes"), Path.Combine(Hydralum, "Themes"));
		}

		// Never overwrites: a file that already exists in the new place wins, and the old one stays where it was.
		private static void MoveFile(string from, string to)
		{
			try
			{
				if(!File.Exists(from) || File.Exists(to)) return;
				Directory.CreateDirectory(Path.GetDirectoryName(to));
				File.Move(from, to);
			}
			catch { }
		}

		private static void MoveFolder(string from, string to)
		{
			try
			{
				if(!Directory.Exists(from)) return;
				foreach(string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
				{
					MoveFile(file, Path.Combine(to, Path.GetRelativePath(from, file)));
				}

				if(Directory.GetFiles(from, "*", SearchOption.AllDirectories).Length == 0) Directory.Delete(from, true);
			}
			catch { }
		}
	}
}
