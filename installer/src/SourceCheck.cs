// Zero Hour Remastered setup: checks a Zero Hour folder the player picked and lists exactly which of its files are copied.
//
// Read only. Copied: the retail archives the game loads (ZeroHourFiles), the loose data it reads, base Generals'
// retail archives (into GameData\ZH_Generals) and the Community Patch when the player has it. Never copied: any other
// .big (mods, Control Bar, GenTool, Generals Online extras), loose INI files, exes, DLLs other than EA's two 32-bit
// media DLLs. Problems stop the install; warnings are shown and the install may go on.

using System;
using System.Collections.Generic;
using System.IO;

namespace ZeroHourRemastered.Setup
{
	public sealed class GameSource
	{
		public string ZeroHourFolder;
		public string GeneralsFolder;
		public string Store = "";
		public string Language = "";
		public string CommunityPatch;          // the file that will be copied, or null
		public readonly List<CopyItem> Files = new List<CopyItem>();
		public readonly List<string> Problems = new List<string>();
		public readonly List<string> Warnings = new List<string>();
		public readonly List<string> Notes = new List<string>();
		/// <summary>The game rules or computer-player scripts are not the original 1.04 ones.</summary>
		public bool Changed;
		/// <summary>The entries of Warnings the window says in its own words (null = not given).</summary>
		public string ExtrasWarning, PatchWarning, OtherPatchWarning, ScriptsWarning;
		public bool Ok { get { return Problems.Count == 0; } }

		public long Bytes
		{
			get { long n = 0; foreach (CopyItem c in Files) n += c.Size; return n; }
		}
	}

	public static class SourceCheck
	{
		/// <summary>Checks the Zero Hour folder and builds the copy list. generalsFolder may be null (found next to it);
		/// communityPatchCandidates are files to try in order (the first with the pinned hash is used).</summary>
		public static GameSource Check(string zeroHourFolder, string generalsFolder, IEnumerable<string> scannedGenerals, IEnumerable<string> communityPatchCandidates)
		{
			GameSource g = new GameSource();
			if (string.IsNullOrEmpty(zeroHourFolder))
			{
				g.Problems.Add("No Zero Hour folder was chosen.");
				return g;
			}
			string zh;
			try { zh = Path.GetFullPath(zeroHourFolder).TrimEnd('\\'); }
			catch (Exception e) { g.Problems.Add("The folder name is not valid: " + e.Message); return g; }
			g.ZeroHourFolder = zh;
			if (!Directory.Exists(zh))
			{
				g.Problems.Add("The folder does not exist: " + zh);
				return g;
			}
			if (ZeroHourFiles.IsRemasteredFolder(zh))
			{
				g.Problems.Add("This is a Zero Hour Remastered folder, not your original Zero Hour. Choose the folder of your Steam, EA app, Origin or CD copy of Zero Hour.");
				return g;
			}
			if (!ZeroHourFiles.LooksLikeZeroHour(zh))
			{
				if (ZeroHourFiles.GeneralsRejection(zh) == null)
					g.Problems.Add("This is the folder of Command & Conquer Generals (the first game), not Zero Hour. Choose the Zero Hour folder (it holds INIZH.big).");
				else if (Directory.Exists(Path.Combine(zh, "Command and Conquer Generals Zero Hour")) || Directory.Exists(Path.Combine(zh, "Command & Conquer Generals Zero Hour")))
					g.Problems.Add("Zero Hour is one folder deeper. Open the \"Command and Conquer Generals Zero Hour\" folder inside this one.");
				else
					g.Problems.Add("No INIZH.big in this folder, so it is not a Zero Hour game folder. Choose the folder that holds INIZH.big and the other ...ZH.big files.");
				return g;
			}
			g.Store = Scanner.StoreOf(zh);

			// ---- language ----
			List<string> langs = ZeroHourFiles.ZeroHourLanguages(zh);
			if (langs.Count == 0)
			{
				g.Problems.Add("No language archive found (EnglishZH.big, GermanZH.big, FrenchZH.big, ...). The game knows these languages: "
					+ string.Join(", ", ZeroHourFiles.Languages) + ". If your Zero Hour is in another language, it is not supported yet.");
			}
			else
			{
				g.Language = langs[0];
				if (langs.Count > 1) g.Notes.Add("Several languages found (" + string.Join(", ", langs) + "): all are copied; the game uses " + langs[0] + " unless Windows says otherwise.");
			}

			// ---- Zero Hour archives ----
			foreach (string r in ZeroHourFiles.ZeroHourRequired)
				AddArchive(g, zh, r, "GameData\\", "Zero Hour", true);
			foreach (string r in ZeroHourFiles.ZeroHourOptional)
				AddArchive(g, zh, r, "GameData\\", "Zero Hour", false);
			foreach (string lang in langs)
				foreach (string f in ZeroHourFiles.ZeroHourLanguage)
					AddArchive(g, zh, string.Format(f, lang), "GameData\\", "Zero Hour", f == "{0}ZH.big");
			foreach (string r in new[] { "AudioZH.big", "SpeechZH.big", "MusicZH.big" })
				if (ZeroHourFiles.FindFile(zh, r) == null)
					g.Warnings.Add(r + " is missing: some sound, speech or music will be silent.");

			// ---- loose data ----
			foreach (string[] spec in ZeroHourFiles.LooseData)
			{
				List<string> folders = new List<string>();
				if (spec[0].Contains("{0}")) { foreach (string lang in langs) folders.Add(string.Format(spec[0], lang)); }
				else folders.Add(spec[0]);
				foreach (string rel in folders)
				{
					string dir = Path.Combine(zh, rel);
					string[] files;
					try { files = Directory.Exists(dir) ? Directory.GetFiles(dir, spec[1]) : new string[0]; }
					catch (Exception e) { g.Warnings.Add("Could not read " + dir + ": " + e.Message); continue; }
					Array.Sort(files, StringComparer.OrdinalIgnoreCase);
					foreach (string f in files)
					{
						string ext = Path.GetExtension(spec[1]);
						if (ext.Length > 1 && ext != ".*" && !string.Equals(Path.GetExtension(f), ext, StringComparison.OrdinalIgnoreCase)) continue;   // *.tga must not match *.tgax
						AddFile(g, f, "GameData\\" + rel + "\\" + Path.GetFileName(f), "Zero Hour");
					}
				}
			}
			if (ZeroHourFiles.FindFile(Path.Combine(zh, "Data\\Scripts"), "SkirmishScripts.scb") == null)
				g.Warnings.Add(g.ScriptsWarning = "Data\\Scripts\\SkirmishScripts.scb is missing: computer opponents in skirmish will not work. Repair your Zero Hour (Steam: Verify integrity of game files; EA app: Repair).");
			if (!Directory.Exists(Path.Combine(zh, "Data\\Cursors")))
				g.Warnings.Add("Data\\Cursors is missing: the game will show the Windows mouse pointer.");

			// ---- EA's 32-bit sound/video DLLs (only an old 32-bit game would use them; our game has its own) ----
			foreach (string d in ZeroHourFiles.ThirtyTwoBitDlls)
			{
				string f = ZeroHourFiles.FindFile(zh, d);
				if (f != null) AddFile(g, f, "GameData\\" + Path.GetFileName(f), "Zero Hour");
			}
			string mss = Path.Combine(zh, ZeroHourFiles.MilesFolder);
			try
			{
				if (Directory.Exists(mss))
					foreach (string f in Directory.GetFiles(mss))
					{
						string e = Path.GetExtension(f).ToLowerInvariant();
						if (e == ".m3d" || e == ".flt" || e == ".asi")
							AddFile(g, f, "GameData\\MSS\\" + Path.GetFileName(f), "Zero Hour");
					}
			}
			catch (Exception) { }

			// ---- what is NOT copied (mods, tools) ----
			ReportExtras(g, zh);

			// ---- versions this remaster was tested with ----
			CompareTested(g, zh, "INIZH.big", "INIZH.big", "the game rules (INIZH.big) differ from the Zero Hour 1.04 this remaster was tested with. If your game is older than 1.04, update it first (Steam and the EA app are 1.04). The game may play differently.");
			foreach (string s in new[] { "SkirmishScripts.scb", "MultiplayerScripts.scb", "Scripts.ini" })
				CompareTested(g, zh, "Data\\Scripts\\" + s, "Data\\Scripts\\" + s, "Data\\Scripts\\" + s + " differs from Zero Hour 1.04 (a mod or AI patch may have changed it). It is copied as it is; the computer opponents may behave differently. To get the original back, repair Zero Hour in Steam or the EA app.");

			// ---- base Generals ----
			string gen = generalsFolder;
			if (!string.IsNullOrEmpty(gen))
			{
				string why = ZeroHourFiles.GeneralsRejection(gen);
				if (why != null) { g.Problems.Add("The Generals folder " + gen + " cannot be used: " + why + "."); gen = null; }
			}
			else
			{
				gen = Scanner.FindGenerals(zh, scannedGenerals);
			}
			if (gen == null)
			{
				if (string.IsNullOrEmpty(generalsFolder))
					g.Problems.Add("The base game Command & Conquer Generals was not found. Zero Hour needs its data (INI.big, Textures.big, W3D.big, Terrain.big, Maps.big). "
						+ "Steam: it is in the ZH_Generals folder inside Zero Hour (Verify integrity of game files if it is missing). "
						+ "EA app / Origin / The First Decade / CD: install Generals as well, then choose its folder with \"Generals folder...\".");
			}
			else
			{
				g.GeneralsFolder = Path.GetFullPath(gen).TrimEnd('\\');
				foreach (string r in ZeroHourFiles.GeneralsRequired)
					AddArchive(g, g.GeneralsFolder, r, "GameData\\ZH_Generals\\", "Generals", true);
				foreach (string r in ZeroHourFiles.GeneralsOptional)
					AddArchive(g, g.GeneralsFolder, r, "GameData\\ZH_Generals\\", "Generals", false);
				foreach (string lang in ZeroHourFiles.GeneralsLanguages(g.GeneralsFolder))
					foreach (string f in ZeroHourFiles.GeneralsLanguage)
						AddArchive(g, g.GeneralsFolder, string.Format(f, lang), "GameData\\ZH_Generals\\", "Generals", false);
				if (ZeroHourFiles.GeneralsLanguages(g.GeneralsFolder).Count == 0)
					g.Warnings.Add("Base Generals has no language archive (English.big, German.big, ...): some text or speech of the base game may be missing.");
				CompareTested(g, g.GeneralsFolder, "INI.big", "ZH_Generals\\INI.big", "base Generals' INI.big differs from the version this remaster was tested with (Steam's). The game may play differently.");
			}

			// ---- the Community Patch ----
			FindCommunityPatch(g, communityPatchCandidates);

			// ---- every file must be readable ----
			foreach (CopyItem c in g.Files)
			{
				if (c.Target.EndsWith(".big", StringComparison.OrdinalIgnoreCase))
				{
					string magic = ZeroHourFiles.BigMagic(c.Source);
					if (magic == null)
						g.Problems.Add("Cannot read " + c.Source + ". Close the game, Steam's or the EA app's download of it, and pause your antivirus scan, then try again.");
					else if (magic != "BIGF" && magic != "BIG4")
						g.Problems.Add(c.Source + " is not a valid game archive (damaged download?). Repair Zero Hour in Steam / the EA app.");
				}
				else
				{
					try { using (ZeroHourFiles.OpenRead(c.Source)) { } }
					catch (Exception e) { g.Problems.Add("Cannot read " + c.Source + ": " + e.Message); }
				}
			}
			return g;
		}

		private static void AddArchive(GameSource g, string folder, string name, string targetPrefix, string from, bool required)
		{
			string f = ZeroHourFiles.FindFile(folder, name);
			if (f == null)
			{
				if (required) g.Problems.Add(name + " is missing in " + folder + ". Repair the game in Steam (Verify integrity of game files) or the EA app (Repair), then try again.");
				return;
			}
			AddFile(g, f, targetPrefix + Path.GetFileName(f), from);
		}

		private static void AddFile(GameSource g, string source, string target, string from)
		{
			foreach (CopyItem c in g.Files)
				if (ZeroHourFiles.Same(c.Target, target)) return;
			long size;
			try { size = ZeroHourFiles.SizeOf(source); }
			catch (Exception e) { g.Problems.Add("Cannot read " + source + ": " + e.Message); return; }
			g.Files.Add(new CopyItem { Source = source, Target = target, Size = size, From = from });
		}

		private static void CompareTested(GameSource g, string folder, string rel, string key, string message)
		{
			string f = Path.Combine(folder, rel);
			if (!File.Exists(f)) return;
			try
			{
				string sha = ZeroHourFiles.Sha256OfFile(f);
				if (sha != ZeroHourFiles.TestedSha256[key] && !(key == "Data\\Scripts\\Scripts.ini" && sha == ZeroHourFiles.EaScriptsIniSha256))
				{
					g.Warnings.Add(char.ToUpperInvariant(message[0]) + message.Substring(1));
					if (!key.StartsWith("ZH_Generals", StringComparison.OrdinalIgnoreCase)) g.Changed = true;
				}
			}
			catch (Exception) { }
		}

		/// <summary>Lists what the folder holds besides the retail game (mods, GenTool, Generals Online, Control Bar ...): none
		/// of it is copied, so the new game plays like Generals Online and the player's own copy keeps all of it.</summary>
		private static void ReportExtras(GameSource g, string zh)
		{
			List<string> extra = new List<string>();
			try
			{
				foreach (string f in Directory.GetFiles(zh))
				{
					string n = Path.GetFileName(f);
					string e = Path.GetExtension(n).ToLowerInvariant();
					if ((e == ".big" || e == ".gib") && !ZeroHourFiles.IsZeroHourRetail(n)) extra.Add(n);
					else if (ZeroHourFiles.Same(n, "d3d8.dll") || ZeroHourFiles.Same(n, "dinput8.dll") || ZeroHourFiles.Same(n, "dsound.dll")) extra.Add(n);
				}
				foreach (string d in Directory.GetDirectories(zh))
				{
					string n = Path.GetFileName(d);
					if (ZeroHourFiles.Same(n, "Data") || ZeroHourFiles.Same(n, "MSS") || ZeroHourFiles.Same(n, "ZH_Generals")) continue;
					foreach (string f in SafeFiles(d, "*.big")) extra.Add(n + "\\" + Path.GetFileName(f));
				}
				string ini = Path.Combine(zh, "Data\\INI");
				if (Directory.Exists(ini))
					foreach (string f in Directory.GetFiles(ini, "*", SearchOption.AllDirectories))
						if (!ZeroHourFiles.Same(Path.GetFileName(f), "INIZH.big"))
							extra.Add("Data\\INI\\" + f.Substring(ini.Length + 1));
			}
			catch (Exception) { }
			if (extra.Count > 0)
			{
				string list = extra.Count <= 8 ? string.Join(", ", extra) : string.Join(", ", extra.GetRange(0, 8)) + " and " + (extra.Count - 8) + " more";
				g.Warnings.Add("Your Zero Hour holds files that are not part of the original game (mods, GenTool, Generals Online or other add-ons): " + list
					+ ". They are NOT copied (they could change how the game plays) and stay untouched in your folder.");
				g.ExtrasWarning = g.Warnings[g.Warnings.Count - 1];
			}
		}

		private static string[] SafeFiles(string dir, string mask)
		{
			try { return Directory.GetFiles(dir, mask, SearchOption.AllDirectories); } catch (Exception) { return new string[0]; }
		}

		private static void FindCommunityPatch(GameSource g, IEnumerable<string> candidates)
		{
			List<string> tried = new List<string>();
			if (candidates != null)
				foreach (string c in candidates)
				{
					if (string.IsNullOrEmpty(c)) continue;
					try
					{
						if (!File.Exists(c)) continue;
						tried.Add(c);
						if (ZeroHourFiles.Sha256OfFile(c) == ZeroHourFiles.CommunityPatchSha256)
						{
							g.CommunityPatch = Path.GetFullPath(c);
							g.Files.Add(new CopyItem { Source = g.CommunityPatch, Target = ZeroHourFiles.CommunityPatchTarget, Size = ZeroHourFiles.SizeOf(c),
								Sha256 = ZeroHourFiles.CommunityPatchSha256, From = "Community Patch" });
							return;
						}
					}
					catch (Exception) { }
				}
			if (tried.Count > 0)
				g.Warnings.Add("A Community Patch file was found (" + tried[0] + ") but it is not the version this remaster uses, so it is not copied.");
			if (tried.Count > 0) g.OtherPatchWarning = g.Warnings[g.Warnings.Count - 1];
			g.Warnings.Add("The Generals Online Community Patch (" + ZeroHourFiles.CommunityPatchName + ") was not found. Without it the game uses the original Zero Hour 1.04 balance "
				+ "instead of Generals Online's. If you play Generals Online, choose the file with \"Community Patch...\" (it is in Documents\\" + ZeroHourFiles.GoDataInDocuments
				+ "); you can also add it later (docs: INSTALL.md).");
			g.PatchWarning = g.Warnings[g.Warnings.Count - 1];
		}

		/// <summary>The places the Community Patch usually is: the Generals Online data folder inside Documents, and the Zero
		/// Hour folder itself (some players put it there).</summary>
		public static List<string> CommunityPatchCandidates(string documents, string zeroHourFolder, string chosen)
		{
			List<string> list = new List<string>();
			if (!string.IsNullOrEmpty(chosen)) list.Add(chosen);
			if (!string.IsNullOrEmpty(documents)) list.Add(Path.Combine(Path.Combine(documents, ZeroHourFiles.GoDataInDocuments), ZeroHourFiles.CommunityPatchName));
			if (!string.IsNullOrEmpty(zeroHourFolder))
			{
				list.Add(Path.Combine(zeroHourFolder, ZeroHourFiles.CommunityPatchName));
				foreach (string f in SafeFiles(zeroHourFolder, ZeroHourFiles.CommunityPatchName)) list.Add(f);
			}
			return list;
		}
	}
}
