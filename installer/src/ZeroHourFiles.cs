// Zero Hour Remastered setup: which files of the player's own Zero Hour the game needs, and how to find and check them.
//
// The lists follow what the game itself loads (go-merge28, ArchiveFileSystem.cpp addRetailNames, BIGFileSystem.cpp,
// GenOnlineGameFolder.cpp GeneralsFolderRejection, registry.cpp GetRegistryLanguage):
//   - the Zero Hour archives sit next to the game exe (GameData); the exe needs INIZH.big there;
//   - the base Generals archives sit in GameData\ZH_Generals and must hold INI, Textures, W3D, Terrain and Maps.big
//     and no Zero Hour archive;
//   - only the retail archive names count (with the language of the game); any other .big is a mod and is never copied;
//   - loose files the game reads from the game folder: Data\Scripts (skirmish AI), Data\Cursors, Data\WaterPlane, and
//     the movies (Data\Movies, Data\<Language>\Movies);
//   - the Community Patch (500_900_CommunityPatch_CoreINI.big, pinned by its SHA-256) goes to
//     GameData\UserData\GeneralsOnlineGameData; it is not ours to hand out, so it comes from the player's own Generals
//     Online data.
// Nothing here writes anything. The player's folders are only read.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ZeroHourRemastered.Setup
{
	/// <summary>One file to copy from the player's game into the new game folder.</summary>
	public sealed class CopyItem
	{
		/// <summary>Full path of the source file (never written).</summary>
		public string Source;
		/// <summary>Path inside the install folder, with backslashes (e.g. GameData\INIZH.big).</summary>
		public string Target;
		public long Size;
		/// <summary>SHA-256 the file must have after copying ("" = the source's own, worked out while copying).</summary>
		public string Sha256 = "";
		/// <summary>Where it comes from, for the log: "Zero Hour", "Generals", "Community Patch", "package".</summary>
		public string From = "";
	}

	public static class ZeroHourFiles
	{
		/// <summary>The languages the game knows (registry.cpp GetRegistryLanguage), as they appear in file names.</summary>
		public static readonly string[] Languages = { "English", "German", "French", "Spanish", "Italian", "Korean", "Chinese", "Polish", "Brazilian" };

		/// <summary>Zero Hour archives without a language. The first ones must be there; the rest are copied when present.</summary>
		public static readonly string[] ZeroHourRequired = { "INIZH.big", "W3DZH.big", "TexturesZH.big", "TerrainZH.big", "MapsZH.big", "WindowZH.big" };
		public static readonly string[] ZeroHourOptional = { "AudioZH.big", "SpeechZH.big", "MusicZH.big", "Music.big", "ShadersZH.big", "gensecZH.big",
			"PatchData.big", "PatchINI.big", "PatchWindow.big", "PatchZH.big" };
		/// <summary>Zero Hour archives of one language: {0} = the language.</summary>
		public static readonly string[] ZeroHourLanguage = { "{0}ZH.big", "Audio{0}ZH.big", "Speech{0}ZH.big", "W3D{0}ZH.big" };

		/// <summary>Base Generals archives (GameData\ZH_Generals). The first five are what the game checks.</summary>
		public static readonly string[] GeneralsRequired = { "INI.big", "Textures.big", "W3D.big", "Terrain.big", "Maps.big" };
		public static readonly string[] GeneralsOptional = { "Audio.big", "Music.big", "Patch.big", "PatchData.big", "PatchINI.big", "PatchWindow.big",
			"Speech.big", "Window.big", "gensec.big", "shaders.big" };
		public static readonly string[] GeneralsLanguage = { "{0}.big", "Audio{0}.big", "Speech{0}.big" };

		/// <summary>Loose files of the Zero Hour folder the game reads: folder (relative) and file mask. {0} = a language.</summary>
		public static readonly string[][] LooseData = {
			new[] { "Data\\Scripts", "SkirmishScripts.scb" },
			new[] { "Data\\Scripts", "MultiplayerScripts.scb" },
			new[] { "Data\\Scripts", "Scripts.ini" },
			new[] { "Data\\Cursors", "*.ani" },
			new[] { "Data\\WaterPlane", "*.tga" },
			new[] { "Data\\Movies", "*.bik" },
			new[] { "Data\\{0}\\Movies", "*.bik" },
		};

		/// <summary>EA's 32-bit sound and video DLLs: only an old 32-bit game of ours would use them (none is in the package any more). Copied when present.</summary>
		public static readonly string[] ThirtyTwoBitDlls = { "mss32.dll", "binkw32.dll" };
		public const string MilesFolder = "MSS";

		/// <summary>The Community Patch the game loads (PLAN.md hard rule 4; tools\community-patch.sha256).</summary>
		public const string CommunityPatchName = "500_900_CommunityPatch_CoreINI.big";
		public const string CommunityPatchSha256 = "6a02aca9aebe6602b3e4bb76bf6e2cf35086a33fec7c6f000d8e7a4048629775";
		public const string CommunityPatchTarget = "GameData\\UserData\\GeneralsOnlineGameData\\" + CommunityPatchName;
		/// <summary>Where Generals Online keeps it on a player's PC (inside Documents).</summary>
		public const string GoDataInDocuments = "Command and Conquer Generals Zero Hour Data\\GeneralsOnlineGameData";

		/// <summary>The files of Steam's Zero Hour 1.04 (English) this remaster was tested with. A different hash is not an
		/// error (another language or edition) but is reported, because these decide how the game plays.</summary>
		public static readonly Dictionary<string, string> TestedSha256 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			{ "INIZH.big", "1a6d41a7a2cb31e67ad2f868aca9264ad069c275e0074f8a0d970a336071e9a0" },
			{ "Data\\Scripts\\SkirmishScripts.scb", "8f93862b751f289b052206b87170cc840044cb66660fbf6ae30d5782c1d73776" },
			{ "Data\\Scripts\\MultiplayerScripts.scb", "86d6bd295dd56dc17c6c1289f9a530506c755b0dbc3e868448d93dd468738ab6" },
			{ "Data\\Scripts\\Scripts.ini", "2c72d91a77929fd5f2b6f590b4af5ef1c099379bf9c6e39b0f249022a54b7554" },
			{ "ZH_Generals\\INI.big", "bff8d621088b25fd8b041c8acca020a020fabc66f972ab2bd131fc67d905a72c" },
		};

		/// <summary>Scripts.ini as the EA app / Origin copy has it: only the map editor's labels differ from Steam's.</summary>
		public const string EaScriptsIniSha256 = "1f9d24d8904d4c2b89b4606f93f770cadcf815ede0f5e1581c4091de49e13294";

		/// <summary>True if 'name' (a file name) is one of the retail Zero Hour archive names of any known language.</summary>
		public static bool IsZeroHourRetail(string name)
		{
			foreach (string n in ZeroHourRequired) if (Same(n, name)) return true;
			foreach (string n in ZeroHourOptional) if (Same(n, name)) return true;
			foreach (string lang in Languages)
				foreach (string f in ZeroHourLanguage) if (Same(string.Format(f, lang), name)) return true;
			return false;
		}

		public static bool IsGeneralsRetail(string name)
		{
			foreach (string n in GeneralsRequired) if (Same(n, name)) return true;
			foreach (string n in GeneralsOptional) if (Same(n, name)) return true;
			foreach (string lang in Languages)
				foreach (string f in GeneralsLanguage) if (Same(string.Format(f, lang), name)) return true;
			return false;
		}

		public static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

		/// <summary>The file's real name on disk (Steam ships maps.big where the list says Maps.big), or null.</summary>
		public static string FindFile(string folder, string name)
		{
			try
			{
				string p = Path.Combine(folder, name);
				if (File.Exists(p))
				{
					foreach (string f in Directory.GetFiles(folder, name))
						if (Same(Path.GetFileName(f), name))
							return f;
					return p;
				}
			}
			catch (Exception) { }
			return null;
		}

		/// <summary>The Zero Hour game rule: INIZH.big is there.</summary>
		public static bool LooksLikeZeroHour(string folder)
		{
			return FindFile(folder, "INIZH.big") != null;
		}

		/// <summary>Our files' names before 22 Dec 2026 (in GameData): an upgrade removes them.</summary>
		public const string OldLauncherExe = "0HourRemasteredLauncher.exe";
		public static readonly string[] OldNames = { "0HourRemastered64.exe", "0HourRemastered64.pdb", "0HourRemastered.exe", "0HourRemastered.pdb", OldLauncherExe };

		/// <summary>True for a Zero Hour Remastered game folder (ours): its exes are there (also under their old names).</summary>
		public static bool IsRemasteredFolder(string folder)
		{
			try
			{
				foreach (string old in OldNames) if (File.Exists(Path.Combine(folder, old))) return true;
				return File.Exists(Path.Combine(folder, "ZeroHourRemastered64.exe")) || File.Exists(Path.Combine(folder, "ZeroHourRemastered.exe"))
					|| File.Exists(Path.Combine(folder, "ZeroHourRemasteredLauncher.exe"));
			}
			catch (Exception) { return false; }
		}

		/// <summary>Null if the folder is a usable base Generals data folder (the game's own rule), else why not.</summary>
		public static string GeneralsRejection(string folder)
		{
			if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
				return "the folder does not exist";
			if (FindFile(folder, "INIZH.big") != null || FindFile(folder, "W3DZH.big") != null)
				return "it holds Zero Hour archives";
			foreach (string r in GeneralsRequired)
				if (FindFile(folder, r) == null)
					return "missing " + r;
			return null;
		}

		/// <summary>The languages whose main archive is in a Zero Hour folder (e.g. EnglishZH.big).</summary>
		public static List<string> ZeroHourLanguages(string folder)
		{
			List<string> found = new List<string>();
			foreach (string lang in Languages)
				if (FindFile(folder, lang + "ZH.big") != null)
					found.Add(lang);
			return found;
		}

		public static List<string> GeneralsLanguages(string folder)
		{
			List<string> found = new List<string>();
			foreach (string lang in Languages)
				if (FindFile(folder, lang + ".big") != null)
					found.Add(lang);
			return found;
		}

		// ---- hashing ----

		public static string Sha256OfFile(string path)
		{
			using (FileStream s = OpenRead(path))
			using (SHA256 sha = SHA256.Create())
				return Hex(sha.ComputeHash(s));
		}

		/// <summary>Opens a file for reading only, letting other programs keep it open (Steam, the EA app, antivirus).</summary>
		public static FileStream OpenRead(string path)
		{
			return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.SequentialScan);
		}

		/// <summary>The size of what is read from this file. FileInfo.Length is 0 for a symbolic link (some mod managers put links
		/// in the game folder), while reading it gives the whole file it points to.</summary>
		public static long SizeOf(string path)
		{
			using (FileStream s = OpenRead(path)) return s.Length;
		}

		public static string Hex(byte[] h)
		{
			StringBuilder sb = new StringBuilder(h.Length * 2);
			foreach (byte b in h) sb.Append(b.ToString("x2"));
			return sb.ToString();
		}

		/// <summary>The first 4 bytes of a .big (BIGF or BIG4), or null when the file cannot be read.</summary>
		public static string BigMagic(string path)
		{
			try
			{
				using (FileStream s = OpenRead(path))
				{
					byte[] b = new byte[4];
					if (s.Read(b, 0, 4) != 4)
						return "";
					return Encoding.ASCII.GetString(b);
				}
			}
			catch (Exception)
			{
				return null;
			}
		}
	}
}
