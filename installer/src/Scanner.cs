// Zero Hour Remastered setup: finds Zero Hour on this PC WITHOUT the registry.
//
// Where it looks (read only, folder names and file names only):
//   - Steam: Steam's usual folders on every fixed drive (Program Files (x86)\Steam, Program Files\Steam, Steam,
//     SteamLibrary, Games\Steam, Games\SteamLibrary). In each, steamapps\libraryfolders.vdf names the other libraries;
//     every library's steamapps\common is searched (Steam's "Command & Conquer Generals - Zero Hour" holds Zero Hour
//     and, in ZH_Generals, base Generals).
//   - EA app / Origin / The First Decade / CD: Program Files [(x86)]\EA Games, Origin Games, Electronic Arts, and
//     EA Games / Origin Games / Games at the top of every fixed drive.
// A folder counts as Zero Hour when it holds INIZH.big. The search goes at most 4 folders deep and gives up on a root
// after a few thousand folders, so it stays quick. Folders it may not read are skipped.
// Tests give their own roots (Scanner.Roots) so the real Steam / EA folders are never looked at.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace ZeroHourRemastered.Setup
{
	public sealed class ScanRoots
	{
		/// <summary>Steam folders (each may hold steamapps\libraryfolders.vdf and steamapps\common).</summary>
		public readonly List<string> Steam = new List<string>();
		/// <summary>Folders searched a few levels deep for Zero Hour (EA app, Origin, First Decade, CD, anything).</summary>
		public readonly List<string> Search = new List<string>();

		/// <summary>The usual places on this PC (every fixed drive). Never used in test mode.</summary>
		public static ScanRoots Default()
		{
			ScanRoots r = new ScanRoots();
			List<string> drives = new List<string>();
			try
			{
				foreach (DriveInfo d in DriveInfo.GetDrives())
					if (d.DriveType == DriveType.Fixed && d.IsReady)
						drives.Add(d.RootDirectory.FullName);
			}
			catch (Exception) { }
			string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
			string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
			foreach (string p in new[] { pf86, pf })
			{
				if (string.IsNullOrEmpty(p)) continue;
				r.Steam.Add(Path.Combine(p, "Steam"));
				foreach (string sub in new[] { "EA Games", "Origin Games", "Electronic Arts" })
					r.Search.Add(Path.Combine(p, sub));
			}
			foreach (string d in drives)
			{
				foreach (string sub in new[] { "Program Files (x86)\\Steam", "Program Files\\Steam", "Steam", "SteamLibrary", "Steam Library", "Games\\Steam", "Games\\SteamLibrary" })
					r.Steam.Add(Path.Combine(d, sub));
				foreach (string sub in new[] { "Program Files (x86)\\EA Games", "Program Files\\EA Games", "Program Files (x86)\\Origin Games", "Program Files\\Origin Games",
					"Program Files (x86)\\Electronic Arts", "Program Files\\Electronic Arts", "EA Games", "Origin Games", "Games" })
					r.Search.Add(Path.Combine(d, sub));
			}
			return r;
		}
	}

	/// <summary>A Zero Hour folder the scan found.</summary>
	public sealed class FoundGame
	{
		public string Folder;
		/// <summary>Steam, EA app / Origin, The First Decade, CD / other.</summary>
		public string Store;
		public override string ToString() { return Folder + "   (" + Store + ")"; }
	}

	public static class Scanner
	{
		public const int MaxDepth = 4;
		public const int MaxFoldersPerRoot = 4000;

		/// <summary>Every Zero Hour folder under the roots, best first, no duplicates. Generals-only folders found on the way
		/// go into 'generals' (used to find base Generals for a separate EA / CD install).</summary>
		public static List<FoundGame> Find(ScanRoots roots, List<string> generals)
		{
			List<FoundGame> found = new List<FoundGame>();
			HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			HashSet<string> searched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			List<string> libraries = new List<string>();
			foreach (string steam in roots.Steam)
			{
				if (!SafeDirExists(steam)) continue;
				AddUnique(libraries, steam);
				foreach (string lib in SteamLibraries(steam))
					AddUnique(libraries, lib);
			}
			foreach (string lib in libraries)
			{
				string common = Path.Combine(lib, "steamapps\\common");
				if (SafeDirExists(common))
					Search(common, 2, found, seen, generals, searched);
			}
			foreach (string root in roots.Search)
				if (SafeDirExists(root))
					Search(root, MaxDepth, found, seen, generals, searched);
			return found;
		}

		/// <summary>The library folders named in steamapps\libraryfolders.vdf (and the older config\libraryfolders.vdf).</summary>
		public static List<string> SteamLibraries(string steamFolder)
		{
			List<string> libs = new List<string>();
			foreach (string rel in new[] { "steamapps\\libraryfolders.vdf", "config\\libraryfolders.vdf" })
			{
				string vdf = Path.Combine(steamFolder, rel);
				string text;
				try
				{
					if (!File.Exists(vdf)) continue;
					text = File.ReadAllText(vdf);
				}
				catch (Exception) { continue; }
				foreach (string p in ParseLibraryFolders(text))
					AddUnique(libs, p);
			}
			return libs;
		}

		/// <summary>The "path" values of a libraryfolders.vdf (new format), plus the old format's "1" "D:\\Lib" lines.</summary>
		public static List<string> ParseLibraryFolders(string vdf)
		{
			List<string> paths = new List<string>();
			List<string> tokens = new List<string>();
			foreach (Match m in Regex.Matches(vdf, "\"((?:[^\"\\\\]|\\\\.)*)\""))
				tokens.Add(m.Groups[1].Value);
			for (int i = 0; i + 1 < tokens.Count; ++i)
			{
				if (tokens[i] != "path" && !Regex.IsMatch(tokens[i], "^[0-9]+$")) continue;
				string v = tokens[i + 1].Replace("\\\\", "\\");
				if (v.Length >= 3 && char.IsLetter(v[0]) && v[1] == ':' && (v[2] == '\\' || v[2] == '/'))
					AddUnique(paths, v.Replace('/', '\\'));
			}
			return paths;
		}

		private static void Search(string root, int depth, List<FoundGame> found, HashSet<string> seen, List<string> generals, HashSet<string> searched)
		{
			Queue<KeyValuePair<string, int>> queue = new Queue<KeyValuePair<string, int>>();
			queue.Enqueue(new KeyValuePair<string, int>(root, 0));
			int visited = 0;
			while (queue.Count > 0 && visited < MaxFoldersPerRoot)
			{
				KeyValuePair<string, int> cur = queue.Dequeue();
				string full;
				try { full = Path.GetFullPath(cur.Key).TrimEnd('\\'); } catch (Exception) { continue; }
				if (!searched.Add(full)) continue;
				++visited;
				if (ZeroHourFiles.LooksLikeZeroHour(full))
				{
					// a Zero Hour Remastered game folder is a copy, not the player's own game
					if (!ZeroHourFiles.IsRemasteredFolder(full) && seen.Add(full))
						found.Add(new FoundGame { Folder = full, Store = StoreOf(full) });
				}
				else if (generals != null && ZeroHourFiles.GeneralsRejection(full) == null)
				{
					AddUnique(generals, full);
				}
				if (cur.Value >= depth) continue;
				string[] subs;
				try { subs = Directory.GetDirectories(full); }
				catch (Exception) { continue; }
				Array.Sort(subs, StringComparer.OrdinalIgnoreCase);
				foreach (string s in subs)
				{
					string leaf = Path.GetFileName(s);
					// never worth entering: big data folders of the games themselves and Windows' own folders
					if (ZeroHourFiles.Same(leaf, "Data") || ZeroHourFiles.Same(leaf, "MSS") || ZeroHourFiles.Same(leaf, "UserData")
						|| ZeroHourFiles.Same(leaf, "RemasterHD") || leaf.StartsWith("$") || ZeroHourFiles.Same(leaf, "Windows"))
						continue;
					if (ZeroHourFiles.Same(leaf, "ZH_Generals"))
					{
						// Steam keeps base Generals inside the Zero Hour folder: note it, but it is not a Zero Hour folder
						if (generals != null && ZeroHourFiles.GeneralsRejection(s) == null) AddUnique(generals, s);
						continue;
					}
					queue.Enqueue(new KeyValuePair<string, int>(s, cur.Value + 1));
				}
			}
		}

		/// <summary>A plain guess of where the game came from, from its folder.</summary>
		public static string StoreOf(string folder)
		{
			string low = folder.ToLowerInvariant();
			if (low.Contains("\\steamapps\\")) return "Steam";
			if (low.Contains("first decade")) return "The First Decade";
			if (low.Contains("origin games")) return "Origin / EA app";
			if (Directory.Exists(Path.Combine(folder, "__Installer"))) return "EA app / Origin";
			if (low.Contains("\\ea games\\")) return "EA app or CD";
			return "other";
		}

		/// <summary>Base Generals for a Zero Hour folder: its ZH_Generals folder (Steam), else a Generals folder next to it
		/// (EA app, Origin, The First Decade, CD: siblings and their sub-folders, then one level higher), else the nearest
		/// Generals folder the scan found. Null when none passes the game's rule.</summary>
		public static string FindGenerals(string zeroHour, IEnumerable<string> scanned)
		{
			string own = Path.Combine(zeroHour, "ZH_Generals");
			if (ZeroHourFiles.GeneralsRejection(own) == null)
				return own;
			string parent = SafeParent(zeroHour);
			foreach (string up in new[] { parent, SafeParent(parent) })
			{
				if (up == null) continue;
				string hit = SearchGenerals(up, 2, zeroHour);
				if (hit != null) return hit;
			}
			// any retail Generals data works; prefer the same language as Zero Hour, then the folder nearest to it
			List<string> zhLangs = ZeroHourFiles.ZeroHourLanguages(zeroHour);
			string best = null;
			int bestScore = -1;
			if (scanned != null)
				foreach (string g in scanned)
				{
					if (ZeroHourFiles.GeneralsRejection(g) != null) continue;
					bool sameLang = false;
					foreach (string l in ZeroHourFiles.GeneralsLanguages(g)) if (zhLangs.Contains(l)) sameLang = true;
					int score = (sameLang ? 100000 : 0) + CommonPrefix(g, zeroHour);
					if (score > bestScore) { best = g; bestScore = score; }
				}
			return best;
		}

		private static string SearchGenerals(string root, int depth, string zeroHour)
		{
			Queue<KeyValuePair<string, int>> queue = new Queue<KeyValuePair<string, int>>();
			string[] first;
			try { first = Directory.GetDirectories(root); } catch (Exception) { return null; }
			Array.Sort(first, StringComparer.OrdinalIgnoreCase);
			foreach (string s in first) queue.Enqueue(new KeyValuePair<string, int>(s, 1));
			int visited = 0;
			while (queue.Count > 0 && visited < 500)
			{
				KeyValuePair<string, int> cur = queue.Dequeue();
				++visited;
				if (ZeroHourFiles.Same(cur.Key.TrimEnd('\\'), zeroHour.TrimEnd('\\'))) continue;
				if (ZeroHourFiles.GeneralsRejection(cur.Key) == null) return cur.Key;
				if (cur.Value >= depth) continue;
				string[] subs;
				try { subs = Directory.GetDirectories(cur.Key); } catch (Exception) { continue; }
				Array.Sort(subs, StringComparer.OrdinalIgnoreCase);
				foreach (string s in subs)
				{
					string leaf = Path.GetFileName(s);
					if (ZeroHourFiles.Same(leaf, "Data") || ZeroHourFiles.Same(leaf, "MSS")) continue;
					queue.Enqueue(new KeyValuePair<string, int>(s, cur.Value + 1));
				}
			}
			return null;
		}

		private static int CommonPrefix(string a, string b)
		{
			int n = Math.Min(a.Length, b.Length), i = 0;
			while (i < n && char.ToLowerInvariant(a[i]) == char.ToLowerInvariant(b[i])) ++i;
			return i;
		}

		private static string SafeParent(string p)
		{
			if (p == null) return null;
			try { DirectoryInfo d = Directory.GetParent(p.TrimEnd('\\')); return d == null ? null : d.FullName; }
			catch (Exception) { return null; }
		}

		private static bool SafeDirExists(string p)
		{
			try { return !string.IsNullOrEmpty(p) && Directory.Exists(p); } catch (Exception) { return false; }
		}

		private static void AddUnique(List<string> list, string p)
		{
			string full;
			try { full = Path.GetFullPath(p).TrimEnd('\\'); } catch (Exception) { return; }
			foreach (string x in list) if (ZeroHourFiles.Same(x.TrimEnd('\\'), full)) return;
			list.Add(full);
		}
	}
}
