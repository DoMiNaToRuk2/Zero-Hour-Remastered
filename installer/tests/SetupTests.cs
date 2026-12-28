// Zero Hour Remastered setup: tests with small fake game folders (never the real Steam / EA installs).
//
//   bin\SetupTests.exe <empty work folder>
// Builds fake Steam / EA app / The First Decade / CD layouts, a "Generals Online + mods" folder, a German one, broken
// ones and a fake package in the work folder, then checks the scanner, the source check, the install folder rules, the
// package reader (folder and zip parts), install + check, repair, upgrade and uninstall, and web mode's signed download
// list (no internet: the download itself is tested with a local test server, docs\RELEASE_CHECKLIST.md). Exit code = number of failures.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace ZeroHourRemastered.Setup.Tests
{
	public static class SetupTests
	{
		private static int failures, passes;
		private static string work;

		private static void Check(bool ok, string what)
		{
			if (ok) { ++passes; Console.WriteLine("PASS " + what); }
			else { ++failures; Console.WriteLine("FAIL " + what); }
		}

		public static int Main(string[] args)
		{
			if (args.Length != 1) { Console.WriteLine("usage: SetupTests <empty work folder>"); return 99; }
			work = args[0].TrimEnd('\\');   // as given: a short (8.3) work folder keeps the fake layouts under 260 characters
			if (Directory.Exists(work) && Directory.GetFileSystemEntries(work).Length > 0) { Console.WriteLine("the work folder must be empty: " + work); return 99; }
			Directory.CreateDirectory(work);
			TargetCheck.MaxTargetLength = 200;   // the work folder is deep; the 150 limit itself is checked with a 240-character path
			try
			{
				TestVdf();
				TestScanner();
				TestSourceCheck();
				TestTargetRules();
				TestPackageAndInstall();
				TestOldNames();
				TestInsideInstall();
				TestWeb();
			}
			catch (Exception e) { ++failures; Console.WriteLine("FAIL exception: " + e); }
			Console.WriteLine(string.Format("{0} passed, {1} failed", passes, failures));
			return failures;
		}

		// ---- fake data ----

		private static void Big(string path, string content)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllBytes(path, Encoding.ASCII.GetBytes("BIGF" + content + Path.GetFileName(path)));
		}

		private static void Loose(string path)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllText(path, "loose " + Path.GetFileName(path));
		}

		/// <summary>A fake Zero Hour folder: every retail archive of one language plus the loose data.</summary>
		private static void FakeZeroHour(string zh, string lang)
		{
			foreach (string n in ZeroHourFiles.ZeroHourRequired) Big(Path.Combine(zh, n), "zh");
			foreach (string n in ZeroHourFiles.ZeroHourOptional) Big(Path.Combine(zh, n), "zh");
			foreach (string f in ZeroHourFiles.ZeroHourLanguage) Big(Path.Combine(zh, string.Format(f, lang)), "zh");
			foreach (string n in new[] { "SkirmishScripts.scb", "MultiplayerScripts.scb", "Scripts.ini" }) Loose(Path.Combine(zh, "Data\\Scripts\\" + n));
			Loose(Path.Combine(zh, "Data\\Cursors\\sccpointer.ani"));
			Loose(Path.Combine(zh, "Data\\WaterPlane\\caust00.tga"));
			Loose(Path.Combine(zh, "Data\\Movies\\VS_small.bik"));
			Loose(Path.Combine(zh, "Data\\" + lang + "\\Movies\\EA_LOGO.BIK"));
			Loose(Path.Combine(zh, "Generals.exe"));
			Loose(Path.Combine(zh, "mss32.dll"));
			Loose(Path.Combine(zh, "MSS\\mssmp3.asi"));
		}

		private static void FakeGenerals(string g, string lang)
		{
			foreach (string n in ZeroHourFiles.GeneralsRequired) Big(Path.Combine(g, n == "Maps.big" ? "maps.big" : n), "gen");
			foreach (string n in ZeroHourFiles.GeneralsOptional) Big(Path.Combine(g, n), "gen");
			foreach (string f in ZeroHourFiles.GeneralsLanguage) Big(Path.Combine(g, string.Format(f, lang)), "gen");
			Loose(Path.Combine(g, "Data\\Movies\\gen.bik"));   // base Generals' loose files are not needed
		}

		// ---- tests ----

		private static void TestVdf()
		{
			string vdf = "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\"\n\t\t\"label\"\t\t\"\"\n\t}\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"E:\\\\SteamLibrary\"\n\t\t\"apps\"\n\t\t{\n\t\t\t\"2732960\"\t\t\"1234\"\n\t\t}\n\t}\n}\n";
			List<string> p = Scanner.ParseLibraryFolders(vdf);
			Check(p.Count == 2 && p[0] == "C:\\Program Files (x86)\\Steam" && p[1] == "E:\\SteamLibrary", "libraryfolders.vdf (new format): 2 libraries, app ids ignored");
			List<string> old = Scanner.ParseLibraryFolders("\"LibraryFolders\"\n{\n\t\"TimeNextStatsReport\"\t\t\"1600000000\"\n\t\"1\"\t\t\"D:\\\\Games\\\\SteamLibrary\"\n}\n");
			Check(old.Count == 1 && old[0] == "D:\\Games\\SteamLibrary", "libraryfolders.vdf (old format)");
		}

		private static string steamZh, eaZh, tfdZh, cdZh, cdGen, remastered;

		private static void TestScanner()
		{
			string root = Path.Combine(work, "s");
			// Steam: the default Steam folder names a second library that holds the game (app 2732960 layout)
			string steam = Path.Combine(root, "Steam");
			string lib2 = Path.Combine(root, "D\\SteamLibrary");
			Directory.CreateDirectory(Path.Combine(steam, "steamapps\\common"));
			File.WriteAllText(Path.Combine(steam, "steamapps\\libraryfolders.vdf"), "\"libraryfolders\"\n{\n\"0\"\n{\n\"path\"\t\t\"" + steam.Replace("\\", "\\\\") + "\"\n}\n\"1\"\n{\n\"path\"\t\t\"" + lib2.Replace("\\", "\\\\") + "\"\n}\n}\n");
			steamZh = Path.Combine(lib2, "steamapps\\common\\Command & Conquer Generals - Zero Hour");
			FakeZeroHour(steamZh, "English");
			FakeGenerals(Path.Combine(steamZh, "ZH_Generals"), "English");
			// EA app / Origin (Ultimate Collection layout)
			string ea = Path.Combine(root, "EA");   // stands for Program Files\\EA Games (kept short: the test folder is deep)
			eaZh = Path.Combine(ea, "Command and Conquer Generals Zero Hour\\Command and Conquer Generals Zero Hour");
			FakeZeroHour(eaZh, "English");
			Directory.CreateDirectory(Path.Combine(eaZh, "__Installer"));
			FakeGenerals(Path.Combine(ea, "Command and Conquer Generals Zero Hour\\Command and Conquer Generals"), "English");
			// The First Decade
			string tfd = Path.Combine(root, "EA86\\Command & Conquer The First Decade");
			tfdZh = Path.Combine(tfd, "Command & Conquer(tm) Generals Zero Hour");
			FakeZeroHour(tfdZh, "German");
			FakeGenerals(Path.Combine(tfd, "Command & Conquer(tm) Generals"), "German");
			// CD: Generals in a separate top folder
			string cd = Path.Combine(root, "Games");
			cdZh = Path.Combine(cd, "Zero Hour");
			FakeZeroHour(cdZh, "English");
			cdGen = Path.Combine(root, "OtherDrive\\Old Games\\Generals");
			FakeGenerals(cdGen, "English");
			// a Zero Hour Remastered folder must not be offered as "your Zero Hour"
			remastered = Path.Combine(cd, "Zero Hour Remastered\\GameData");
			FakeZeroHour(remastered, "English");
			Loose(Path.Combine(remastered, "ZeroHourRemastered64.exe"));

			ScanRoots r = new ScanRoots();
			r.Steam.Add(steam);
			r.Steam.Add(Path.Combine(root, "NoSteamHere"));
			r.Search.Add(ea);
			r.Search.Add(Path.Combine(root, "EA86"));
			r.Search.Add(cd);
			r.Search.Add(Path.Combine(root, "OtherDrive"));
			List<string> gen = new List<string>();
			List<FoundGame> found = Scanner.Find(r, gen);
			Func<string, FoundGame> get = delegate (string f) { foreach (FoundGame x in found) if (ZeroHourFiles.Same(x.Folder, f)) return x; return null; };
			Check(found.Count == 4, "scanner finds the 4 Zero Hour folders (found " + found.Count + ": " + string.Join("; ", found.ConvertAll(x => x.Folder).ToArray()) + ")");
			Check(get(steamZh) != null && get(steamZh).Store == "Steam", "Steam game in a second library found through libraryfolders.vdf");
			Check(get(eaZh) != null && get(eaZh).Store == "EA app / Origin", "EA app game found (store " + (get(eaZh) != null ? get(eaZh).Store : "-") + ")");
			Check(get(tfdZh) != null && get(tfdZh).Store == "The First Decade", "The First Decade game found");
			Check(get(cdZh) != null, "CD game found");
			Check(get(remastered) == null, "a Zero Hour Remastered folder is not offered");
			Check(ZeroHourFiles.Same(Scanner.FindGenerals(steamZh, gen), Path.Combine(steamZh, "ZH_Generals")), "Steam: Generals = ZH_Generals");
			Check(ZeroHourFiles.Same(Scanner.FindGenerals(eaZh, gen), Path.Combine(ea, "Command and Conquer Generals Zero Hour\\Command and Conquer Generals")), "EA app: Generals = the sibling folder");
			Check(ZeroHourFiles.Same(Scanner.FindGenerals(tfdZh, gen), Path.Combine(tfd, "Command & Conquer(tm) Generals")), "First Decade: Generals = the sibling folder");
			string cdPick = Scanner.FindGenerals(cdZh, gen);
			Check(cdPick != null && ZeroHourFiles.GeneralsRejection(cdPick) == null && gen.Exists(x => ZeroHourFiles.Same(x, cdGen)), "CD: a base Generals folder found elsewhere by the scan is used (" + cdPick + ")");
		}

		private static void TestSourceCheck()
		{
			GameSource g = SourceCheck.Check(steamZh, null, null, null);
			Check(g.Ok && g.Language == "English", "Steam layout passes (problems: " + string.Join(" | ", g.Problems.ToArray()) + ")");
			Check(g.Files.Exists(c => c.Target == "GameData\\INIZH.big") && g.Files.Exists(c => c.Target == "GameData\\ZH_Generals\\maps.big")
				&& g.Files.Exists(c => c.Target == "GameData\\Data\\Scripts\\SkirmishScripts.scb") && g.Files.Exists(c => c.Target == "GameData\\Data\\English\\Movies\\EA_LOGO.BIK"),
				"copy list: ZH archives, Generals archives into ZH_Generals, scripts, movies");
			Check(!g.Files.Exists(c => c.Target.EndsWith("Generals.exe")) && !g.Files.Exists(c => c.Target.Contains("ZH_Generals\\Data")), "EA's exes and base Generals' loose files are not copied");
			Check(g.Files.Exists(c => c.Target == "GameData\\mss32.dll") && g.Files.Exists(c => c.Target == "GameData\\MSS\\mssmp3.asi"), "EA's 32-bit media DLLs copied");
			Check(g.Warnings.Exists(w => w.Contains("Community Patch")), "no Community Patch: a warning, not a problem");

			// which copy the window picks by itself: original files first, backups and mods later, unusable ones last
			GameSource a = new GameSource { ZeroHourFolder = "C:\\EA Games\\Zero Hour" }, b = new GameSource { ZeroHourFolder = "C:\\EA Games\\Zero Hour - Backup" },
				d = new GameSource { ZeroHourFolder = "C:\\Zero Hour", Changed = true }, e = new GameSource { ZeroHourFolder = "C:\\Zero Hour" };
			e.Problems.Add("broken");
			Check(SetupForm.Rank(a) < SetupForm.Rank(b) && SetupForm.Rank(b) < SetupForm.Rank(d) && SetupForm.Rank(d) < SetupForm.Rank(e), "the best copy is picked: original, backup, changed, unusable");
			Check(g.Warnings.Contains(g.PatchWarning) && g.OtherPatchWarning == null && g.ExtrasWarning == null, "the window knows which warning is which");

			GameSource de = SourceCheck.Check(tfdZh, null, null, null);
			Check(de.Ok && de.Language == "German" && de.Files.Exists(c => c.Target == "GameData\\GermanZH.big") && de.Files.Exists(c => c.Target == "GameData\\ZH_Generals\\German.big"),
				"German First Decade install: German archives copied");

			// Generals Online + mods: extra files are reported and not copied
			string go = Path.Combine(work, "layouts\\GO modified\\Zero Hour");
			FakeZeroHour(go, "English");
			FakeGenerals(Path.Combine(go, "ZH_Generals"), "English");
			Big(Path.Combine(go, "!ControlBarHD.big"), "mod");
			Big(Path.Combine(go, "zzz_SuperWeapons.big"), "mod");
			Loose(Path.Combine(go, "d3d8.dll"));
			Big(Path.Combine(go, "Mods\\Rise\\Rise.big"), "mod");
			Loose(Path.Combine(go, "Data\\INI\\Object\\AmericaTank.ini"));
			Big(Path.Combine(go, "Data\\INI\\INIZH.big"), "dup");
			Loose(Path.Combine(go, "GeneralsOnlineZH_60.exe"));
			Big(Path.Combine(go, "ZH_Generals\\GenOnlineMod.big"), "mod");
			GameSource gm = SourceCheck.Check(go, null, null, null);
			Check(gm.Ok && gm.ExtrasWarning != null, "GO-modified folder passes");
			Check(gm.Warnings.Exists(w => w.Contains("!ControlBarHD.big") && w.Contains("zzz_SuperWeapons.big") && w.Contains("d3d8.dll") && w.Contains("Rise.big") && w.Contains("AmericaTank.ini")),
				"GO-modified: mods, GenTool and loose INI are named in a warning");
			foreach (CopyItem c in gm.Files) if (c.Target.Contains("ControlBar") || c.Target.Contains("zzz_") || c.Target.Contains("Rise") || c.Target.Contains("d3d8") || c.Target.Contains("Data\\INI\\") || c.Target.Contains("GenOnlineMod") || c.Target.Contains("GeneralsOnline")) Console.WriteLine("  copied by mistake: " + c.Target);
			Check(!gm.Files.Exists(c => c.Target.Contains("ControlBar") || c.Target.Contains("zzz_") || c.Target.Contains("Rise") || c.Target.Contains("d3d8") || c.Target.Contains("Data\\INI\\") || c.Target.Contains("GenOnlineMod") || c.Target.Contains("GeneralsOnline")),
				"GO-modified: none of them is copied");

			// unknown language
			string ru = Path.Combine(work, "layouts\\Russian");
			foreach (string n in ZeroHourFiles.ZeroHourRequired) Big(Path.Combine(ru, n), "zh");
			Big(Path.Combine(ru, "RussianZH.big"), "zh");
			FakeGenerals(Path.Combine(ru, "ZH_Generals"), "English");
			GameSource gr = SourceCheck.Check(ru, null, null, null);
			Check(!gr.Ok && gr.Problems.Exists(p => p.Contains("language")), "unknown language: a plain problem");

			// no base Generals anywhere
			string nog = Path.Combine(work, "lonely\\a\\b\\Zero Hour");
			FakeZeroHour(nog, "English");
			GameSource gn = SourceCheck.Check(nog, null, null, null);
			Check(!gn.Ok && gn.Problems.Exists(p => p.Contains("Generals")), "missing base Generals: a plain problem");
			GameSource gn2 = SourceCheck.Check(nog, cdGen, null, null);
			Check(gn2.Ok && ZeroHourFiles.Same(gn2.GeneralsFolder, cdGen), "missing base Generals: fixed by choosing its folder");
			GameSource gn3 = SourceCheck.Check(nog, steamZh, null, null);
			Check(!gn3.Ok, "a Zero Hour folder is refused as the Generals folder");

			// the Generals folder chosen as Zero Hour, a folder one level too high, a damaged archive, a missing required archive
			GameSource gg = SourceCheck.Check(cdGen, null, null, null);
			Check(!gg.Ok && gg.Problems[0].Contains("first game"), "Generals folder chosen as Zero Hour: explained");
			GameSource gr2 = SourceCheck.Check(Path.Combine(work, "s\\EA\\Command and Conquer Generals Zero Hour"), null, null, null);
			Check(!gr2.Ok && gr2.Problems[0].Contains("one folder deeper"), "parent folder chosen: told to open the inner folder");
			string bad = Path.Combine(work, "layouts\\damaged\\Zero Hour");
			FakeZeroHour(bad, "English");
			FakeGenerals(Path.Combine(bad, "ZH_Generals"), "English");
			File.WriteAllText(Path.Combine(bad, "TexturesZH.big"), "<html>not a big file</html>");
			File.Delete(Path.Combine(bad, "WindowZH.big"));
			GameSource gb = SourceCheck.Check(bad, null, null, null);
			Check(!gb.Ok && gb.Problems.Exists(p => p.Contains("TexturesZH.big") && p.Contains("not a valid")) && gb.Problems.Exists(p => p.Contains("WindowZH.big is missing")),
				"damaged / missing archives: problems name them");
			GameSource gx = SourceCheck.Check(remastered, null, null, null);
			Check(!gx.Ok && gx.Problems[0].Contains("Zero Hour Remastered folder"), "a Remastered folder is refused as the source");

			// a Community Patch with the wrong content is not copied
			string wrongCp = Path.Combine(work, "layouts\\docs\\" + ZeroHourFiles.GoDataInDocuments + "\\" + ZeroHourFiles.CommunityPatchName);
			Big(wrongCp, "other version");
			GameSource gc = SourceCheck.Check(steamZh, null, null, SourceCheck.CommunityPatchCandidates(Path.Combine(work, "layouts\\docs"), steamZh, null));
			Check(gc.Ok && gc.CommunityPatch == null && gc.Warnings.Exists(w => w.Contains("not the version")), "Community Patch of another version: found, not copied, explained");
		}

		private static void TestTargetRules()
		{
			GameSource g = SourceCheck.Check(steamZh, null, null, null);
			List<string> w = new List<string>();
			Func<string, string> refuse = delegate (string t) { w.Clear(); return TargetCheck.Refusal(t, g, w); };
			string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
			Check(refuse(Path.Combine(pf, "Zero Hour Remastered")) != null, "Program Files refused");
			Check(refuse(Path.Combine(steamZh, "Remastered")) != null, "inside the source refused");
			Check(refuse(Path.Combine(work, "s")) != null, "a folder holding the source refused");
			Check(refuse("D:\\SteamLibrary\\Zero Hour Remastered") != null, "Steam library refused");
			Check(refuse("C:\\Program Files (x86)\\Origin Games\\ZHR") != null && refuse("E:\\EA Games\\ZHR") != null, "EA / Origin games folders refused");
			Check(refuse("C:\\") != null && refuse("D:\\") != null, "a whole drive refused");
			TargetCheck.MaxTargetLength = 150;
			Check(refuse("C:\\Games\\" + new string('a', 145)) != null && refuse("C:\\Games\\" + new string('a', 140)) == null, "the 150-character limit (the game's old-style paths need room for the longest file)");
			TargetCheck.MaxTargetLength = 200;
			Check(refuse("\\\\server\\share\\ZHR") != null, "network folder refused");
			string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
			Check(refuse(Path.Combine(docs, "ZHR")) != null, "Documents refused (checked by name only)");
			string cyr = "C:\\Games\\\u0418\u0433\u0440\u0430";
			bool ansiCyr = Encoding.Default.GetString(Encoding.Default.GetBytes(cyr)) == cyr;
			Check(ansiCyr ? refuse(cyr) == null : refuse(cyr) != null, "letters outside the Windows code page " + Encoding.Default.CodePage + (ansiCyr ? " (Cyrillic fits here: accepted)" : " refused"));
			string other = Path.Combine(work, "targets\\other");
			Loose(Path.Combine(other, "my notes.txt"));
			Check(refuse(other) != null, "a folder with other files refused");
			Check(refuse(Path.Combine(work, "targets\\new folder")) == null, "a new folder accepted");
			string ud = Path.Combine(work, "targets\\kept");
			Loose(Path.Combine(ud, "GameData\\UserData\\Options.ini"));
			Check(refuse(ud) == null && w.Exists(x => x.Contains("kept")), "a folder with only kept UserData accepted");
			string od = Path.Combine(work, "targets\\OneDrive");
			string before = Environment.GetEnvironmentVariable("OneDrive");
			Environment.SetEnvironmentVariable("OneDrive", od);
			Check(refuse(Path.Combine(od, "Games\\ZHR")) == null && w.Exists(x => x.Contains("OneDrive")), "OneDrive: allowed with a warning");
			Environment.SetEnvironmentVariable("OneDrive", before);
			string def = TargetCheck.Default();
			Check(def.EndsWith("\\Zero Hour Remastered") && TargetCheck.Refusal(def, null, new List<string>()) == null, "default folder " + def + " passes the rules");
		}

		private static string MakePackage(string folder, string version, string exeContent)
		{
			Directory.CreateDirectory(folder);
			Dictionary<string, string> files = new Dictionary<string, string>
			{
				{ "README.txt", "readme" }, { "SOURCE.txt", "source" }, { "Licences/THIRD_PARTY.md", "licences" },
				{ "GameData/ZeroHourRemastered64.exe", exeContent }, { "GameData/ZeroHourRemasteredLauncher.exe", "launcher" },
				{ "GameData/ZHR_Version.txt", version }, { "GameData/RemasterHD/0HR_HDTerrain.hdbig", new string('t', 300000) },
				{ "GameData/RemasterHD/Normals/terrain/a_nrm.dds", "nrm" }, { "GameData/x64/OpenAL32.dll", "openal" },
				{ "GameData/Data/genonline_zerohour@2026.12.5.gpk", "gpk" },
			};
			StringBuilder sums = new StringBuilder();
			List<string> keys = new List<string>(files.Keys);
			keys.Sort(StringComparer.Ordinal);
			foreach (string k in keys)
			{
				string p = Path.Combine(folder, k.Replace('/', '\\'));
				Directory.CreateDirectory(Path.GetDirectoryName(p));
				File.WriteAllText(p, files[k]);
				sums.Append(ZeroHourFiles.Sha256OfFile(p) + "  " + k + "\n");
			}
			File.WriteAllText(Path.Combine(folder, "SHA256SUMS.txt"), sums.ToString());
			return folder;
		}

		private static void Zip(string folder, string zip, Func<string, bool> take)
		{
			string top = Path.GetFileName(folder);
			using (ZipArchive z = ZipFile.Open(zip, ZipArchiveMode.Create))
				foreach (string f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
				{
					string rel = f.Substring(folder.Length + 1).Replace('\\', '/');
					if (take(rel)) z.CreateEntryFromFile(f, top + "/" + rel);
				}
		}

		private static Dictionary<string, string> Snapshot(string folder)
		{
			Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (string f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
			{
				FileInfo fi = new FileInfo(f);
				d[f] = fi.Length + " " + fi.LastWriteTimeUtc.Ticks + " " + ZeroHourFiles.Sha256OfFile(f);
			}
			return d;
		}

		private static bool SameSnapshot(Dictionary<string, string> a, Dictionary<string, string> b)
		{
			if (a.Count != b.Count) return false;
			foreach (KeyValuePair<string, string> kv in a) { string v; if (!b.TryGetValue(kv.Key, out v) || v != kv.Value) return false; }
			return true;
		}

		private static void TestPackageAndInstall()
		{
			string pkgDir = MakePackage(Path.Combine(work, "pkg\\ZeroHourRemastered-1.0.0"), "1.0.0", "game v1");
			// zip parts: part1 = everything but the HD pack, part2 = the HD pack
			Zip(pkgDir, Path.Combine(work, "pkg\\ZeroHourRemastered-1.0.0.part1.zip"), rel => !rel.Contains("RemasterHD"));
			Zip(pkgDir, Path.Combine(work, "pkg\\ZeroHourRemastered-1.0.0.part2.zip"), rel => rel.Contains("RemasterHD"));
			using (Package p = Package.Open(pkgDir, work))
				Check(p.Version == "1.0.0" && p.Files.Count == 11, "package folder read (" + p.Files.Count + " files, version " + p.Version + ")");
			using (Package p = Package.Open(Path.Combine(work, "pkg\\ZeroHourRemastered-1.0.0.part2.zip"), work))
				Check(p.Version == "1.0.0" && p.Files.Count == 11, "package zip parts read together (" + p.Files.Count + " files)");
			File.Move(Path.Combine(work, "pkg\\ZeroHourRemastered-1.0.0.part2.zip"), Path.Combine(work, "pkg\\part2_elsewhere.zip"));
			bool threw = false;
			try { using (Package.Open(Path.Combine(work, "pkg\\ZeroHourRemastered-1.0.0.part1.zip"), work)) { } } catch (IOException e) { threw = e.Message.Contains("every part"); }
			Check(threw, "a missing zip part is explained");
			File.Move(Path.Combine(work, "pkg\\part2_elsewhere.zip"), Path.Combine(work, "pkg\\ZeroHourRemastered-1.0.0.part2.zip"));

			// install from the zip parts, the source must not change
			Dictionary<string, string> before = Snapshot(steamZh);
			GameSource g = SourceCheck.Check(steamZh, null, null, null);
			string target = Path.Combine(work, "install\\Zero Hour Remastered");
			string selfExe = Path.Combine(work, "pkg\\fake-setup.exe");
			File.WriteAllText(selfExe, "setup");
			Installer inst = new Installer();
			string err;
			using (Package p = Package.Open(Path.Combine(work, "pkg\\ZeroHourRemastered-1.0.0.part1.zip"), work))
				err = inst.Run(new InstallOptions { Target = target, Source = g, Package = p, SetupExe = selfExe });
			Check(err == null, "install from zip parts (" + err + ")");
			Check(SameSnapshot(before, Snapshot(steamZh)), "the player's Zero Hour folder is byte for byte, date for date unchanged");
			bool allThere = true;
			foreach (CopyItem c in g.Files) if (ZeroHourFiles.Sha256OfFile(Path.Combine(target, c.Target)) != ZeroHourFiles.Sha256OfFile(c.Source)) allThere = false;
			Check(allThere && File.Exists(Path.Combine(target, "GameData\\ZH_Generals\\INI.big")) && File.Exists(Path.Combine(target, "GameData\\RemasterHD\\Normals\\terrain\\a_nrm.dds"))
				&& File.Exists(Path.Combine(target, "GameData\\ZeroHourRemastered64.exe")) && File.Exists(Path.Combine(target, Package.SetupExeName)) && File.Exists(Path.Combine(target, TargetCheck.RecordName)),
				"every file is in place and equal to its source; the setup and the install record are there");
			Check(Directory.GetFiles(target, "*.zhrpart", SearchOption.AllDirectories).Length == 0, "no half-copied files left");

			// repair: a missing and a damaged file are put right, the rest is kept
			File.Delete(Path.Combine(target, "GameData\\INIZH.big"));
			File.WriteAllText(Path.Combine(target, "GameData\\ZH_Generals\\W3D.big"), "BIGFdamaged!!");
			File.WriteAllText(Path.Combine(target, "GameData\\RemasterHD\\0HR_HDTerrain.hdbig"), new string('x', 300000));
			Loose(Path.Combine(target, "GameData\\UserData\\Options.ini"));
			Loose(Path.Combine(target, "GameData\\UserData\\Replays\\my game.rep"));
			Installer rep = new Installer();
			using (Package p = Package.Open(pkgDir, work))
				err = rep.Run(new InstallOptions { Target = target, Source = g, Package = p, SetupExe = selfExe });
			Check(err == null && rep.Copied == 3, "repair copies only the 3 broken files (copied " + rep.Copied + ", kept " + rep.Skipped + ")");
			Check(File.ReadAllText(Path.Combine(target, "GameData\\UserData\\Options.ini")) == "loose Options.ini", "repair keeps UserData");

			// a damaged package file is refused
			string pkg2 = MakePackage(Path.Combine(work, "pkg2\\ZeroHourRemastered-1.0.1"), "1.0.1", "game v2");
			File.WriteAllText(Path.Combine(pkg2, "GameData\\ZeroHourRemastered64.exe"), "game v2 TAMPERED");
			Installer up = new Installer();
			using (Package p = Package.Open(pkg2, work))
				err = up.Run(new InstallOptions { Target = target, Source = g, Package = p, SetupExe = selfExe });
			Check(err != null && err.Contains("damaged"), "a damaged package file stops the install (" + err + ")");
			Check(File.ReadAllText(Path.Combine(target, "GameData\\ZeroHourRemastered64.exe")) == "game v1", "... and the installed file is left as it was");
			// upgrade to a good newer package
			File.WriteAllText(Path.Combine(pkg2, "GameData\\ZeroHourRemastered64.exe"), "game v2");
			using (Package p = Package.Open(pkg2, work))
				err = up.Run(new InstallOptions { Target = target, Source = g, Package = p, SetupExe = selfExe });
			Check(err == null && File.ReadAllText(Path.Combine(target, "GameData\\ZHR_Version.txt")) == "1.0.1" && File.ReadAllText(Path.Combine(target, "GameData\\ZeroHourRemastered64.exe")) == "game v2",
				"upgrade to 1.0.1 over the old install");

			// install refuses a folder that holds other files; uninstall refuses a folder without the record
			string other = Path.Combine(work, "targets\\other");
			using (Package p = Package.Open(pkgDir, work))
				err = new Installer().Run(new InstallOptions { Target = other, Source = g, Package = p, SetupExe = selfExe });
			Check(err != null && File.Exists(Path.Combine(other, "my notes.txt")) && Directory.GetFileSystemEntries(other).Length == 1, "install into a folder with other files refused, nothing written");
			string u0 = Uninstaller.Run(other, false, false, delegate { });
			Check(u0 != null && File.Exists(Path.Combine(other, "my notes.txt")), "uninstall refuses a folder the setup did not make");

			// uninstall keeping UserData, then install again into the kept folder, then remove everything
			string mods = Path.Combine(target, "Mods"), elsewhere = Path.Combine(work, "elsewhere");
			Directory.CreateDirectory(Path.Combine(mods, "My Mod"));
			File.WriteAllText(Path.Combine(mods, "My Mod\\a.big"), "x");
			Directory.CreateDirectory(elsewhere);
			File.WriteAllText(Path.Combine(elsewhere, "not ours.txt"), "x");
			foreach (string link in new string[] { Path.Combine(mods, "Linked"), Path.Combine(target, "GameData\\Linked") })
				System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + elsewhere + "\" >nul") { UseShellExecute = false }).WaitForExit();
			Check(File.Exists(Path.Combine(mods, "Linked\\not ours.txt")), "(the test's folder links work)");
			string u1 = Uninstaller.Run(target, true, false, delegate { });
			Check(File.Exists(Path.Combine(mods, "My Mod\\a.big")) && !Directory.Exists(Path.Combine(target, "GameData\\Linked")) && File.Exists(Path.Combine(elsewhere, "not ours.txt")),
				"uninstall keeping settings also keeps the player's mods; a link goes, what it points to stays");
			Check(u1 == null && File.Exists(Path.Combine(target, "GameData\\UserData\\Replays\\my game.rep")) && !File.Exists(Path.Combine(target, "GameData\\INIZH.big"))
				&& TargetCheck.FolderState(target) == "userdata", "uninstall keeping UserData: only UserData (and Mods) are left");
			using (Package p = Package.Open(pkgDir, work))
				err = new Installer().Run(new InstallOptions { Target = target, Source = g, Package = p, SetupExe = selfExe });
			Check(err == null && File.ReadAllText(Path.Combine(target, "GameData\\UserData\\Options.ini")) == "loose Options.ini", "install again over kept UserData keeps it");
			string u2 = Uninstaller.Run(target, false, false, delegate { });
			Check(u2 == null && !Directory.Exists(target), "uninstall removes the whole folder");
			Check(File.Exists(Path.Combine(elsewhere, "not ours.txt")), "... but nothing behind a folder link in it");
			Check(SameSnapshot(before, Snapshot(steamZh)), "the player's Zero Hour folder is still unchanged after install, repair, upgrade and uninstall");

			// not enough space is checked before anything is written (fake: ask for more than any drive has)
			GameSource huge = SourceCheck.Check(steamZh, null, null, null);
			huge.Files[0].Size = long.MaxValue / 4;
			string t2 = Path.Combine(work, "install\\space");
			err = new Installer().Run(new InstallOptions { Target = t2, Source = huge, Package = null, SetupExe = selfExe });
			Check(err != null && err.Contains("Not enough free space") && !File.Exists(Path.Combine(t2, TargetCheck.RecordName)), "low disk space: refused before copying");

			// a linked file in the player's folder (mod managers make them): a link itself has size 0, the file behind it does not.
			// Making file links needs administrator rights or developer mode: without them only the error a wrong size gives is checked.
			string lzh = Path.Combine(work, "layouts\\linked\\Zero Hour"), cursor = Path.Combine(lzh, "Data\\Cursors\\sccpointer.ani"), realCursor = Path.Combine(elsewhere, "real.ani");
			FakeZeroHour(lzh, "English");
			FakeGenerals(Path.Combine(lzh, "ZH_Generals"), "English");
			File.WriteAllBytes(realCursor, new byte[19784]);
			File.Delete(cursor);
			System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink \"" + cursor + "\" \"" + realCursor + "\" >nul 2>nul") { UseShellExecute = false }).WaitForExit();
			bool linked = File.Exists(cursor);
			if (!linked) { Console.WriteLine("SKIP real file link (no rights to make one)"); File.Copy(realCursor, cursor); }
			GameSource gl = SourceCheck.Check(lzh, null, null, null);
			CopyItem lc = gl.Files.Find(c => c.Target.EndsWith("sccpointer.ani"));
			Check(gl.Ok && lc.Size == 19784, "a linked cursor file counts with its real size (" + lc.Size + (linked ? ", real link)" : ", plain copy)"));
			err = new Installer().Run(new InstallOptions { Target = Path.Combine(work, "install\\linked"), Source = gl, Package = null, SetupExe = selfExe });
			Check(err == null && new FileInfo(Path.Combine(work, "install\\linked\\GameData\\Data\\Cursors\\sccpointer.ani")).Length == 19784, "... and is copied as a real file (" + err + ")");
			lc.Size = 0;
			err = new Installer().Run(new InstallOptions { Target = Path.Combine(work, "install\\linked0"), Source = gl, Package = null, SetupExe = selfExe });
			Check(err != null && err.Contains("read 19784 bytes but expected 0"), "... the size of the link itself gives the error players saw");

			// shortcuts (into the test folder only, never the real Start menu or desktop)
			string lnk = Path.Combine(work, "links\\test.lnk");
			Directory.CreateDirectory(Path.GetDirectoryName(lnk));
			Shortcuts.Create(lnk, selfExe, "--uninstall", work, "test");
			Check(File.Exists(lnk) && ZeroHourFiles.Same(Shortcuts.TargetOf(lnk), selfExe), "a .lnk shortcut is made and read back");
		}

		// ---- upgrade of an install made before 22 Dec 2026 (file names "0Hour...") ----

		private static void TestOldNames()
		{
			// which zips next to the setup are the package
			foreach (string n in new[] { "ZeroHourRemastered-1.0.0.part1.zip", "ZeroHourRemastered-1.0.0-preview1.part4.zip", "ZeroHourRemastered-local-test.zip" })
				Check(Package.IsPackageZip(n), "a package zip: " + n);
			foreach (string n in new[] { "0HourRemastered-1.0.0.part1.zip", "ZeroHourRemastered-Setup.zip", "ZeroHourRemastered-Setup (1).zip", "ZeroHourRemastered-1.0.0-source.zip",
				"ZeroHourRemastered-1.0.0-thirdparty-source.zip", "ZeroHourRemastered-HD4x-1.0.zip" })
				Check(!Package.IsPackageZip(n), "not a package zip: " + n);
			string dl = Path.Combine(work, "downloads");
			Directory.CreateDirectory(dl);
			File.WriteAllText(Path.Combine(dl, "ZeroHourRemastered-Setup.zip"), "x");
			File.WriteAllText(Path.Combine(dl, "0HourRemastered-1.0.0-preview1.part1.zip"), "x");
			Check(!Package.LocalExists(dl), "the zipped setup and the old test version's parts next to the setup: it downloads the game (web mode)");
			File.WriteAllText(Path.Combine(dl, "ZeroHourRemastered-1.0.0.part1.zip"), "x");
			Check(Package.LocalExists(dl), "a new part next to the setup is used");

			// an old install: the same folder as the setup of that time left it
			GameSource g = SourceCheck.Check(steamZh, null, null, null);
			string target = Path.Combine(work, "oldinst\\Zero Hour Remastered"), gd = Path.Combine(target, "GameData");
			string selfExe = Path.Combine(work, "pkg\\fake-setup.exe");
			string pkgDir = MakePackage(Path.Combine(work, "pkgnew\\ZeroHourRemastered-1.0.0"), "1.0.0", "game new");
			string oldPkg = MakePackage(Path.Combine(work, "pkgold\\0HourRemastered-1.0.0-preview1"), "1.0.0-preview1", "game old");
			string sums = File.ReadAllText(Path.Combine(oldPkg, "SHA256SUMS.txt"));
			File.WriteAllText(Path.Combine(oldPkg, "SHA256SUMS.txt"), sums.Replace("ZeroHourRemastered", "0HourRemastered"));
			File.Move(Path.Combine(oldPkg, "GameData\\ZeroHourRemastered64.exe"), Path.Combine(oldPkg, "GameData\\0HourRemastered64.exe"));
			File.Move(Path.Combine(oldPkg, "GameData\\ZeroHourRemasteredLauncher.exe"), Path.Combine(oldPkg, "GameData\\0HourRemasteredLauncher.exe"));
			string msg = null;
			try { using (Package.Open(oldPkg, work)) { } } catch (IOException e) { msg = e.Message; }
			Check(msg != null && msg.Contains("older release"), "the old test version's package is refused by the new setup (" + msg + ")");

			string err;
			using (Package p = Package.Open(pkgDir, work))
				err = new Installer().Run(new InstallOptions { Target = target, Source = g, Package = p, SetupExe = selfExe });
			Check(err == null, "stand-in for the old install (" + err + ")");
			foreach (string n in new[] { "64.exe", "Launcher.exe" }) File.Move(Path.Combine(gd, "ZeroHourRemastered" + n), Path.Combine(gd, "0HourRemastered" + n));
			foreach (string n in new[] { "0HourRemastered64.pdb", "0HourRemastered.exe", "0HourRemastered.pdb", "0HourRemasteredLauncher.exe.old", "mymod.txt", "0HourRemastered_mine.exe",
				"UserData\\Options.ini", "UserData\\Save\\a.sav", "UserData\\Replays\\my game.rep", "ZHR_Update\\settings.ini" }) Loose(Path.Combine(gd, n));
			File.WriteAllText(Path.Combine(gd, "ZHR_Version.txt"), "1.0.0-preview1");
			Check(ZeroHourFiles.IsRemasteredFolder(gd) && TargetCheck.FolderState(target) == "ours", "the old install is recognised as ours");
			Dictionary<string, string> user = Snapshot(Path.Combine(gd, "UserData"));

			// a failed upgrade keeps the old game working
			string bad = MakePackage(Path.Combine(work, "pkgbad\\ZeroHourRemastered-1.0.0"), "1.0.0", "game new");
			File.WriteAllText(Path.Combine(bad, "GameData\\x64\\OpenAL32.dll"), "damaged file");
			using (Package p = Package.Open(bad, work))
				err = new Installer().Run(new InstallOptions { Target = target, Source = g, Package = p, SetupExe = selfExe });
			Check(err != null && File.Exists(Path.Combine(gd, "0HourRemastered64.exe")) && File.Exists(Path.Combine(gd, "0HourRemasteredLauncher.exe")), "an upgrade that fails leaves the old programs in place (" + err + ")");

			using (Package p = Package.Open(pkgDir, work))
				err = new Installer().Run(new InstallOptions { Target = target, Source = g, Package = p, SetupExe = selfExe });
			Check(err == null && File.ReadAllText(Path.Combine(gd, "ZeroHourRemastered64.exe")) == "game new" && File.Exists(Path.Combine(gd, "ZeroHourRemasteredLauncher.exe")), "upgrade over the old install (" + err + ")");
			string[] left = Directory.GetFiles(gd, "0HourRemastered*");
			Check(left.Length == 1 && Path.GetFileName(left[0]) == "0HourRemastered_mine.exe", "no file with an old name is left (one launcher, one game); a file of the player's own stays");
			Check(SameSnapshot(user, Snapshot(Path.Combine(gd, "UserData"))) && File.Exists(Path.Combine(gd, "mymod.txt")) && File.Exists(Path.Combine(gd, "ZHR_Update\\settings.ini")), "settings, saves, replays and other files are unchanged");

			// shortcuts of the old install (in the test folder only)
			string lnk = Path.Combine(work, "links\\old.lnk"), other = Path.Combine(work, "links\\other.lnk");
			Directory.CreateDirectory(Path.GetDirectoryName(lnk));
			Shortcuts.Create(lnk, Path.Combine(gd, "0HourRemasteredLauncher.exe"), "", gd, "old");
			Shortcuts.Create(other, selfExe, "", work, "other");
			Check(Shortcuts.RepointOld(lnk, target) && ZeroHourFiles.Same(Shortcuts.TargetOf(lnk), Path.Combine(target, Shortcuts.LauncherRel)), "a shortcut to the old launcher opens the new one");
			Check(!Shortcuts.RepointOld(other, target) && ZeroHourFiles.Same(Shortcuts.TargetOf(other), selfExe) && !Shortcuts.RepointOld(Path.Combine(work, "links\\none.lnk"), target), "other shortcuts are left alone");
			string u = Uninstaller.Run(target, false, false, delegate { });
			Check(u == null && !Directory.Exists(target), "uninstall after the upgrade removes everything");
		}

		// ---- the setup started from inside an installed copy; the uninstaller's current folder ----

		private static void TestInsideInstall()
		{
			GameSource g = SourceCheck.Check(steamZh, null, null, null);
			string target = Path.Combine(work, "inside\\Zero Hour Remastered"), gd = Path.Combine(target, "GameData");
			string pkgDir = MakePackage(Path.Combine(work, "pkgin\\ZeroHourRemastered-1.0.0"), "1.0.0", "game v1");
			string selfExe = Path.Combine(target, Package.SetupExeName), err;
			Check(Package.LocalExists(pkgDir), "a package folder next to the setup is used");
			using (Package p = Package.Open(null, pkgDir))
				err = new Installer().Run(new InstallOptions { Target = target, Source = g, Package = p, SetupExe = Path.Combine(work, "pkg\\fake-setup.exe") });
			Check(err == null && File.Exists(Path.Combine(target, "SHA256SUMS.txt")) && File.Exists(selfExe), "installed, with SHA256SUMS.txt and the setup in it (" + err + ")");

			// a launcher update changed the game after SHA256SUMS.txt was written; another file got damaged
			File.WriteAllText(Path.Combine(gd, "ZeroHourRemastered64.exe"), "game v1 updated by the launcher");
			File.WriteAllText(Path.Combine(gd, "x64\\OpenAL32.dll"), "damaged");
			Check(!Package.LocalExists(target), "the setup inside an installed copy does not take it for its package (web mode)");
			string msg = null;
			try { using (Package.Open(null, target)) { } } catch (IOException e) { msg = e.Message; }
			Check(msg != null && msg.Contains("not found next to the setup"), "... nor opens it (" + msg + ")");
			msg = null;
			try { using (Package.Open(target, work)) { } } catch (IOException e) { msg = e.Message; }
			Check(msg != null && msg.Contains("installed copy"), "an installed copy given as the package is refused (" + msg + ")");
			string zip = Path.Combine(target, "ZeroHourRemastered-1.0.0.zip");
			File.WriteAllText(zip, "x");
			Check(Package.LocalExists(target), "zip parts the player put next to it are still used");
			File.Delete(zip);

			// repair with a newer package (the setup in the folder being the running program: docs\RELEASE_CHECKLIST.md section 2, 5a)
			string pkg2 = MakePackage(Path.Combine(work, "pkgin2\\ZeroHourRemastered-1.0.1"), "1.0.1", "game v2");
			File.WriteAllText(Path.Combine(pkg2, Package.SetupExeName), "the new setup");
			File.AppendAllText(Path.Combine(pkg2, "SHA256SUMS.txt"), ZeroHourFiles.Sha256OfFile(Path.Combine(pkg2, Package.SetupExeName)) + "  " + Package.SetupExeName + "\n");
			File.WriteAllText(selfExe + Installer.SetAsideSuffix, "the setup an earlier update set aside");
			using (Package p = Package.Open(pkg2, work))
				err = new Installer().Run(new InstallOptions { Target = target, Source = g, Package = p, SetupExe = selfExe });
			Check(err == null && File.ReadAllText(Path.Combine(gd, "ZeroHourRemastered64.exe")) == "game v2" && File.ReadAllText(Path.Combine(gd, "x64\\OpenAL32.dll")) != "damaged",
				"repaired from a real package (" + err + ")");
			Check(File.ReadAllText(selfExe) == "the new setup" && !File.Exists(selfExe + Installer.SetAsideSuffix), "the setup in the folder is the package's one, no old one left");

			// the uninstaller: started from the Start menu its current folder is the install folder
			Check(!TargetCheck.Inside(Uninstaller.TemporaryCopy("x.exe", target).WorkingDirectory, target) && Uninstaller.TemporaryCopy("x.exe", target + "\\").Arguments.EndsWith("\"" + target + "\""),
				"the temporary uninstaller starts from the temp folder");
			string cur = Directory.GetCurrentDirectory();
			Directory.SetCurrentDirectory(target);
			string u;
			try { u = Uninstaller.Run(target, false, false, delegate { }); }
			finally { Directory.SetCurrentDirectory(cur); }
			Check(u == null && !Directory.Exists(target), "uninstall with the install folder as current folder leaves no empty folder (" + u + ")");
		}

		// ---- web mode: the signed download list (no internet here) ----

		private static byte[] SignList(RSACng key, string json)
		{
			byte[] body = Encoding.UTF8.GetBytes(json);
			byte[] sig = key.SignData(body, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
			byte[] head = Encoding.ASCII.GetBytes(WebSetup.SignatureTag + Convert.ToBase64String(sig) + "\n");
			byte[] all = new byte[head.Length + body.Length];
			Buffer.BlockCopy(head, 0, all, 0, head.Length);
			Buffer.BlockCopy(body, 0, all, head.Length, body.Length);
			return all;
		}

		private static string ListJson(string kind, string part2Name, string part2Url)
		{
			string sha = new string('a', 64);
			return "{\"format\":1,\"product\":\"ZeroHourRemastered\"" + (kind != null ? ",\"kind\":\"" + kind + "\"" : "") + ",\"version\":\"1.0.3\",\"packageVersion\":\"1.0.0\",\"packageBytes\":5000,"
				+ "\"parts\":[{\"name\":\"" + part2Name + "\",\"size\":20,\"sha256\":\"" + sha + "\",\"url\":\"" + part2Url + "\"},"
				+ "{\"name\":\"ZeroHourRemastered-1.0.0.part1.zip\",\"size\":10,\"sha256\":\"" + sha + "\",\"url\":\"ZeroHourRemastered-1.0.0.part1.zip\"}]}";
		}

		private static string Refused(byte[] signed)
		{
			try { WebSetup.Verify(signed, new Uri("https://github.com/o/r/releases/download/v1.0.3/zhr-setup.json")); return null; }
			catch (InvalidDataException e) { return e.Message; }
		}

		private static void TestWeb()
		{
			string savedKey = WebSetup.TestKeyXml;
			using (RSACng key = new RSACng(3072), other = new RSACng(3072))
			{
				WebSetup.TestKeyXml = key.ToXmlString(false);
				Uri src = new Uri("https://github.com/o/r/releases/download/v1.0.3/zhr-setup.json");
				SetupManifest m = WebSetup.Verify(SignList(key, ListJson("setup", "ZeroHourRemastered-1.0.0.part2.zip", "https://example.org/p2.zip")), src);
				Check(m.Parts.Count == 2 && m.Parts[0].Name.EndsWith("part1.zip") && m.Parts[0].Url == "https://github.com/o/r/releases/download/v1.0.3/ZeroHourRemastered-1.0.0.part1.zip"
					&& m.DownloadBytes == 30 && m.PackageVersion == "1.0.0" && m.Version == "1.0.3" && m.PackageBytes == 5000, "web: a signed list is read (parts in order, relative address resolved)");
				byte[] good = SignList(key, ListJson("setup", "ZeroHourRemastered-1.0.0.part2.zip", "https://example.org/p2.zip"));
				byte[] tampered = (byte[])good.Clone();
				int at = Array.LastIndexOf(tampered, (byte)'2');
				tampered[at] = (byte)'9';   // a size changed after signing
				string why = Refused(tampered);
				Check(why != null && why.Contains("not signed"), "web: a list changed after signing is refused (" + why + ")");
				why = Refused(SignList(other, ListJson("setup", "ZeroHourRemastered-1.0.0.part2.zip", "https://example.org/p2.zip")));
				Check(why != null && why.Contains("not signed"), "web: a list signed with another key is refused");
				why = Refused(Encoding.UTF8.GetBytes(ListJson("setup", "ZeroHourRemastered-1.0.0.part2.zip", "https://example.org/p2.zip")));
				Check(why != null && why.Contains("no signature"), "web: an unsigned list is refused");
				why = Refused(SignList(key, ListJson(null, "ZeroHourRemastered-1.0.0.part2.zip", "https://example.org/p2.zip")));
				Check(why != null && why.Contains("not a setup list"), "web: the launcher's update list (no kind) is not taken as a setup list");
				why = Refused(SignList(key, ListJson("setup", "..\\\\evil.part2.zip", "https://example.org/p2.zip")));
				Check(why != null && why.Contains("does not take"), "web: a part name with a path is refused (" + why + ")");
				why = Refused(SignList(key, ListJson("setup", "ZeroHourRemastered-1.0.1.part2.zip", "https://example.org/p2.zip")));
				Check(why != null && why.Contains("mixes"), "web: parts of two packages are refused");
				why = Refused(SignList(key, ListJson("setup", "ZeroHourRemastered-1.0.0.part2.zip", "http://example.org/p2.zip")));
				Check(why != null && why.Contains("bad address"), "web: plain http to another PC is refused");
				why = Refused(SignList(key, ListJson("setup", "ZeroHourRemastered-1.0.0.part2.zip", "http://127.0.0.1:8000/p2.zip")));
				Check(why == null, "web: http to this PC (test server) is allowed");
				WebSetup.TestKeyXml = null;
				if (ZeroHourRemastered.Launcher.UpdateKey.PublicKeyXml.Length == 0)
				{
					Check(WebSetup.NotSetUp() != null && Refused(good) != null, "web: without a built-in key the setup says the download is not set up and trusts nothing");
				}
				else Check(WebSetup.NotSetUp() == null, "web: the built-in key is there");
			}
			WebSetup.TestKeyXml = savedKey;

			// the same repository as the launcher's update.json
			string uj = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(SetupTests).Assembly.Location), "..\\..\\launcher\\update.json"));
			if (File.Exists(uj))
			{
				string t = File.ReadAllText(uj);
				Check(t.Contains("\"owner\": \"" + WebSetup.Owner + "\"") && t.Contains("\"repo\": \"" + WebSetup.Repo + "\""), "web: setup and launcher use the same GitHub repository (" + WebSetup.Owner + "/" + WebSetup.Repo + ")");
			}
			else Check(false, "launcher\\update.json not found at " + uj);

			// the download folder inside a new install folder does not make it "other"
			string t1 = Path.Combine(work, "webtarget");
			Directory.CreateDirectory(Path.Combine(t1, WebSetup.DownloadFolderName));
			File.WriteAllText(Path.Combine(t1, WebSetup.DownloadFolderName + "\\ZeroHourRemastered-1.0.0.part1.zip.partial"), "0123456789");
			Check(TargetCheck.FolderState(t1) == "none", "web: a folder holding only the setup's download folder counts as new");
			File.WriteAllText(Path.Combine(t1, "other.txt"), "x");
			Check(TargetCheck.FolderState(t1) == "other", "web: ... but not with other files in it");
			File.Delete(Path.Combine(t1, "other.txt"));

			// space: download left + install
			SetupManifest sm = new SetupManifest { PackageVersion = "1.0.0", Version = "1.0.0", PackageBytes = 3000L << 20 };
			sm.Parts.Add(new SetupPart { Name = "ZeroHourRemastered-1.0.0.part1.zip", Size = 1000L << 20, Sha256 = new string('a', 64), Url = "https://x/" });
			Check(WebSetup.AlreadyHave(sm, WebSetup.DownloadFolder(t1)) == 10, "web: a partial download is counted");
			GameSource gs = SourceCheck.Check(steamZh, null, null, null);
			long need = WebSetup.NeededBytes(sm, t1, gs);
			Check(need == Installer.NeededBytes(new InstallOptions { Target = t1, Source = gs }) + (3000L << 20) + (1000L << 20) - 10, "web: space needed = download left + package + game data + reserve");
			TargetCheck.FreeBytesOverride = need - 1;
			string sp = WebSetup.SpaceRefusal(sm, t1, gs);
			TargetCheck.FreeBytesOverride = need;
			string sp2 = WebSetup.SpaceRefusal(sm, t1, gs);
			TargetCheck.FreeBytesOverride = -1;
			Check(sp != null && sp.Contains("Not enough free space") && sp2 == null, "web: not enough space is refused before downloading");
			Check(WebSetup.DeleteDownload(t1) != null && Directory.Exists(t1), "web: only a folder named " + WebSetup.DownloadFolderName + " is deleted as the download");
			Check(WebSetup.DeleteDownload(WebSetup.DownloadFolder(t1)) == null && !Directory.Exists(WebSetup.DownloadFolder(t1)), "web: the download folder is deleted after the install");

			// words
			Check(WebSetup.TimeLeftText(600L << 20, 10 << 20) == "about 1 min left" && WebSetup.TimeLeftText(30L << 30, 1 << 20) == "about 8 h 32 min left"
				&& WebSetup.SpeedText(12.5 * (1 << 20)) == "13 MB/s" && WebSetup.MbText(3L << 29) == "1.50 GB", "web: progress words (" + WebSetup.ProgressText(1L << 30, 3L << 30, 8 << 20) + ")");
			Check(WebSetup.Plain(new System.Net.WebException("x", System.Net.WebExceptionStatus.NameResolutionFailure)).Contains("internet")
				&& WebSetup.Plain(new IOException("disk", unchecked((int)0x80070070))).Contains("disk is full"), "web: errors in plain words (no internet, disk full)");
		}
	}
}
