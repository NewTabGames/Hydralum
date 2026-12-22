using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace HydraMenu.ui
{
	// Player names can carry rich-text tags (coloured names). Hydra's buttons show rich text, so a name is passed
	// through Safe first: only colour, bold and italic tags are kept, every other tag (size, sprite, ...) is dropped so
	// a name can't blow up or hide a button, and any tag the name leaves open is closed so it can't spill into the
	// text after it (" (you)", "(change)").
	internal static class NameText
	{
		private static readonly Regex Tag = new Regex("<[^<>]*>", RegexOptions.Compiled);
		private static readonly Regex Allowed = new Regex(@"^<(/?)(color|b|i)(=[^<>]*)?>$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
		private static readonly Dictionary<string, string> Cache = new Dictionary<string, string>();

		public static string Safe(string name)
		{
			if(string.IsNullOrEmpty(name)) return name ?? "";
			if(name.IndexOf('<') < 0) return name;
			if(Cache.TryGetValue(name, out string done)) return done;

			StringBuilder sb = new StringBuilder(name.Length + 16);
			List<string> open = new List<string>();
			int last = 0;
			foreach(Match m in Tag.Matches(name))
			{
				sb.Append(name, last, m.Index - last);
				last = m.Index + m.Length;

				Match ok = Allowed.Match(m.Value);
				if(!ok.Success) continue;
				string kind = ok.Groups[2].Value.ToLowerInvariant();
				if(ok.Groups[1].Value.Length == 0)
				{
					// <b=...> and <i=...> aren't real tags
					if(kind != "color" && ok.Groups[3].Success) continue;
					open.Add(kind);
					sb.Append(m.Value);
				}
				else
				{
					// A closing tag only counts when that tag is open; a stray one would show as text
					int at = open.LastIndexOf(kind);
					if(at < 0) continue;
					// Close anything opened inside it first, so tags stay nested
					for(int k = open.Count - 1; k > at; k--) sb.Append("</").Append(open[k]).Append('>');
					open.RemoveRange(at, open.Count - at);
					sb.Append("</").Append(kind).Append('>');
				}
			}
			sb.Append(name, last, name.Length - last);
			for(int k = open.Count - 1; k >= 0; k--) sb.Append("</").Append(open[k]).Append('>');

			string result = sb.ToString();
			if(Cache.Count > 256) Cache.Clear();
			Cache[name] = result;
			return result;
		}
	}
}
