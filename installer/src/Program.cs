// Zero Hour Remastered setup: entry point.
//
//   ZeroHourRemastered-Setup.exe                 the setup window (find Zero Hour, choose a folder, install)
//   ZeroHourRemastered-Setup.exe --uninstall     remove an install (asks first; offers to keep settings, saves, replays)
//
// Test mode (no window, no message box, no shortcuts, no Start menu, no registry, never looks at this PC's real game
// folders or Documents; output to the console and to --log):
//   --test --source <zero hour folder> --target <folder> [--generals <folder>] [--package <folder|zip>]
//          [--community-patch <file>] [--documents <folder>] [--check-only]
//   --test --scan --scan-root <folder> [--scan-root ...] [--steam-root <folder> ...]
//   --test --uninstall --target <folder> [--keep-userdata]
//   --test --render <folder>     pictures of every setup page, drawn off screen (needs --source/--target as above;
//                                --scan-root adds more found games, --test-scale 1.5 draws as at 150% display scaling)
//   --test --web --source ... --target ... [--base-url http://127.0.0.1:<port>/] [--test-key <public key xml>]
//          [--keep-download] [--test-free-bytes <n>] [--check-only]
//                                web mode: download the zip parts (WebSetup.cs), then install. --base-url replaces
//                                https://github.com/ (http to this PC only), --test-key trusts that key instead of the
//                                built-in one, --test-free-bytes pretends the drive has that much free space.
//                                Without --web, web mode is used anyway when no package is next to the exe and none is given,
//                                also when the exe is inside an installed copy (ZHR_Install.txt next to it).
//   --log <file>                 also write the output there
// Exit code 0 = done, 1 = refused or failed, 2 = bad arguments.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ZeroHourRemastered.Setup
{
	public static class Program
	{
		[DllImport("kernel32.dll")] private static extern bool AttachConsole(int processId);

		private static StreamWriter logFile;

		public static void Out(string s)
		{
			try { Console.WriteLine(s); } catch (Exception) { }
			if (logFile != null) { logFile.WriteLine(s); logFile.Flush(); }
		}

		public static string SelfPath { get { return Assembly.GetExecutingAssembly().Location; } }

		[STAThread]
		public static int Main(string[] args)
		{
			bool test = false, scan = false, uninstall = false, keepUser = false, checkOnly = false, fromTemp = false, web = false, keepDownload = false;
			string source = null, target = null, generals = null, package = null, cp = null, documents = null, log = null, render = null;
			string baseUrl = null, testKey = null, freeBytes = null;
			List<string> scanRoots = new List<string>(), steamRoots = new List<string>();
			for (int i = 0; i < args.Length; ++i)
			{
				string a = args[i].ToLowerInvariant();
				Func<string> next = delegate { if (i + 1 >= args.Length) throw new ArgumentException(args[i] + " needs a value"); return args[++i]; };
				try
				{
					if (a == "--test") test = true;
					else if (a == "--scan") scan = true;
					else if (a == "--uninstall") uninstall = true;
					else if (a == "--keep-userdata") keepUser = true;
					else if (a == "--check-only") checkOnly = true;
					else if (a == "--no-shortcuts") { }
					else if (a == "--from-temp") fromTemp = true;
					else if (a == "--source") source = next();
					else if (a == "--target") target = next();
					else if (a == "--generals") generals = next();
					else if (a == "--package") package = next();
					else if (a == "--community-patch") cp = next();
					else if (a == "--documents") documents = next();
					else if (a == "--log") log = next();
					else if (a == "--render") render = next();
					else if (a == "--scan-root") scanRoots.Add(next());
					else if (a == "--steam-root") steamRoots.Add(next());
					else if (a == "--web") web = true;
					else if (a == "--keep-download") keepDownload = true;
					else if (a == "--base-url") baseUrl = next();
					else if (a == "--test-key") testKey = next();
					else if (a == "--test-scale") Ui.TestScale = float.Parse(next(), System.Globalization.CultureInfo.InvariantCulture);
					else if (a == "--test-free-bytes") freeBytes = next();
					else throw new ArgumentException("unknown switch " + args[i]);
				}
				catch (ArgumentException e)
				{
					if (test) { AttachConsole(-1); Out("bad arguments: " + e.Message); }
					else MessageBox.Show(e.Message, "Zero Hour Remastered setup");
					return 2;
				}
			}

			if (!test && (baseUrl != null || testKey != null || freeBytes != null || web || keepDownload))
			{
				MessageBox.Show("--web, --base-url, --test-key, --test-free-bytes and --keep-download are for test mode (--test) only.", "Zero Hour Remastered setup");
				return 2;
			}

			if (test)
			{
				AttachConsole(-1);
				if (log != null) { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(log))); logFile = new StreamWriter(log, true, new UTF8Encoding(false)); }
				try
				{
					// test-only web settings: a local test server and a test key, never anything else
					if (baseUrl != null)
					{
						Uri bu;
						if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out bu) || !bu.IsLoopback || (bu.Scheme != Uri.UriSchemeHttp && bu.Scheme != Uri.UriSchemeHttps))
						{ Out("bad arguments: --base-url must be http://127.0.0.1:<port>/ (this PC only)"); return 2; }
						WebSetup.TestBaseUrl = bu.AbsoluteUri;
					}
					if (testKey != null) WebSetup.TestKeyXml = File.ReadAllText(testKey);
					if (freeBytes != null) TargetCheck.FreeBytesOverride = long.Parse(freeBytes, System.Globalization.CultureInfo.InvariantCulture);
					if (!web && package == null && !scan && !uninstall && !Package.LocalExists(Path.GetDirectoryName(SelfPath))) web = true;
				}
				catch (Exception e) { Out("bad arguments: " + e.Message); if (logFile != null) logFile.Dispose(); return 2; }
				try { return TestMode(scan, uninstall, keepUser, checkOnly, source, target, generals, package, cp, documents, render, scanRoots, steamRoots, web, keepDownload); }
				catch (Exception e) { Out("FAILED: " + e); return 1; }
				finally { if (logFile != null) logFile.Dispose(); }
			}

			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(false);
			if (uninstall)
				return UninstallWindow(target, fromTemp);
			Application.Run(new SetupForm(null));
			return 0;
		}

		// ---------------- test mode ----------------

		private static int TestMode(bool scan, bool uninstall, bool keepUser, bool checkOnly, string source, string target, string generals, string package, string cp,
			string documents, string render, List<string> scanRoots, List<string> steamRoots, bool web, bool keepDownload)
		{
			Out("Zero Hour Remastered setup " + Assembly.GetExecutingAssembly().GetName().Version + " (test mode: no shortcuts, no registry, no window)");
			if (scan)
			{
				if (scanRoots.Count == 0 && steamRoots.Count == 0) { Out("test mode scans only the roots given with --scan-root / --steam-root"); return 2; }
				ScanRoots r = new ScanRoots();
				r.Search.AddRange(scanRoots);
				r.Steam.AddRange(steamRoots);
				List<string> gen = new List<string>();
				Stopwatch sw = Stopwatch.StartNew();
				List<FoundGame> found = Scanner.Find(r, gen);
				Out("scan took " + sw.ElapsedMilliseconds + " ms");
				foreach (FoundGame f in found)
				{
					string g = Scanner.FindGenerals(f.Folder, gen);
					Out("FOUND zerohour=" + f.Folder + " | store=" + f.Store + " | generals=" + (g ?? "(none)"));
				}
				foreach (string g in gen) Out("GENERALS " + g);
				Out("found " + found.Count);
				return 0;
			}
			if (uninstall)
			{
				if (target == null) { Out("--uninstall needs --target"); return 2; }
				string why = Uninstaller.Run(target, keepUser, false, Out);
				Out(why == null ? "UNINSTALLED " + target : "REFUSED " + why);
				return why == null ? 0 : 1;
			}
			if (source == null || target == null) { Out("needs --source and --target (or --scan / --uninstall)"); return 2; }
			GameSource g2 = SourceCheck.Check(source, generals, null, SourceCheck.CommunityPatchCandidates(documents, source, cp));
			Report(g2);
			List<string> warnings = new List<string>();
			string refusal = TargetCheck.Refusal(target, g2, warnings);
			foreach (string w in warnings) Out("TARGET WARNING " + w);
			Out(refusal == null ? "TARGET OK " + target : "TARGET REFUSED " + refusal);
			List<GameSource> others = new List<GameSource>();
			if (render != null)
			{
				ScanRoots more = new ScanRoots();
				more.Search.AddRange(scanRoots);
				foreach (FoundGame f in Scanner.Find(more, null))
					if (!ZeroHourFiles.Same(f.Folder, g2.ZeroHourFolder ?? "")) others.Add(SourceCheck.Check(f.Folder, generals, null, SourceCheck.CommunityPatchCandidates(documents, f.Folder, cp)));
				SetupForm.RenderPages(render, g2, target, null, others);
				Out("pages drawn into " + render);
			}
			if (!g2.Ok || refusal != null) return 1;
			Package pkg = null;
			string downloadFolder = null;
			try
			{
				if (web && package == null)
				{
					string notSet = WebSetup.NotSetUp();
					if (notSet != null) { Out("WEB NOT SET UP " + notSet); return 1; }
					Out("MANIFEST " + WebSetup.ManifestUrl);
					SetupManifest m;
					try { m = WebSetup.Fetch(); }
					catch (Exception e) { Out("MANIFEST REFUSED " + WebSetup.Plain(e)); return 1; }
					Out("MANIFEST OK version " + m.Version + ", package " + m.PackageVersion + ": " + m.Parts.Count + " parts, download " + WebSetup.MbText(m.DownloadBytes)
						+ ", unpacked " + (m.PackageBytes > 0 ? WebSetup.MbText(m.PackageBytes) : "unknown"));
					if (render != null) { SetupForm.RenderPages(render, g2, target, m, others); Out("web pages drawn into " + render); }
					downloadFolder = WebSetup.DownloadFolder(target);
					long have = WebSetup.AlreadyHave(m, downloadFolder);
					Out("NEEDED " + Installer.Gb(WebSetup.NeededBytes(m, target, g2)) + " (download + install), free " + Installer.Gb(TargetCheck.FreeBytes(target))
						+ ", already downloaded " + WebSetup.MbText(have));
					string space = WebSetup.SpaceRefusal(m, target, g2);
					if (space != null) { Out("SPACE REFUSED " + space); return 1; }
					if (checkOnly) return 0;
					Downloader d = new Downloader();
					d.Log = Out;
					int lastTenth = -1;
					d.Progress = delegate (long done, long total, double bps, string what)
					{
						int tenth = total > 0 ? (int)(done * 10 / total) : 0;
						if (tenth != lastTenth) { lastTenth = tenth; Out("  " + WebSetup.ProgressText(done, total, bps) + (what != null ? "  (" + what + ")" : "")); }
					};
					Stopwatch dw = Stopwatch.StartNew();
					string derr = d.Run(m, downloadFolder);
					if (derr != null) { Out("DOWNLOAD FAILED " + derr); return 1; }
					Out(string.Format("DOWNLOADED in {0:0.0} s: fetched {1} bytes this run, {2} resumed, {3} retries, {4} parts downloaded again", dw.Elapsed.TotalSeconds,
						d.Fetched, d.Resumed, d.Retries, d.Redownloads));
					pkg = Package.FromZips(Package.PartsOf(d.FirstPart));
					Out("PACKAGE " + pkg.Where + " version " + pkg.Version + ": " + pkg.Files.Count + " files, " + Installer.Gb(pkg.Bytes));
				}
				else if (package != null || !checkOnly)
				{
					pkg = Package.Open(package, Path.GetDirectoryName(SelfPath));
					Out("PACKAGE " + pkg.Where + " version " + pkg.Version + ": " + pkg.Files.Count + " files, " + Installer.Gb(pkg.Bytes));
				}
				InstallOptions o = new InstallOptions { Target = target, Source = g2, Package = pkg, SetupExe = SelfPath };
				Out("NEEDED " + Installer.Gb(Installer.NeededBytes(o)) + ", free " + Installer.Gb(TargetCheck.FreeBytes(target)));
				if (checkOnly) return 0;
				Installer inst = new Installer();
				inst.Log = Out;
				Stopwatch sw = Stopwatch.StartNew();
				string err = inst.Run(o);
				Out(err == null ? string.Format("INSTALLED {0} in {1:0.0} s (copied {2}, kept {3}, retries {4})", target, sw.Elapsed.TotalSeconds, inst.Copied, inst.Skipped, inst.Retries)
					: "INSTALL FAILED " + err);
				if (err == null && downloadFolder != null)
				{
					if (keepDownload) Out("DOWNLOAD KEPT " + downloadFolder);
					else
					{
						pkg.Dispose();
						string why = WebSetup.DeleteDownload(downloadFolder);
						Out(why == null ? "DOWNLOAD DELETED " + downloadFolder : "DOWNLOAD NOT DELETED " + why);
					}
				}
				return err == null ? 0 : 1;
			}
			finally { if (pkg != null) pkg.Dispose(); }
		}

		private static void Report(GameSource g)
		{
			Out("SOURCE zerohour=" + g.ZeroHourFolder + " store=" + g.Store + " language=" + g.Language + " generals=" + (g.GeneralsFolder ?? "(none)")
				+ " communityPatch=" + (g.CommunityPatch ?? "(none)") + " files=" + g.Files.Count + " bytes=" + g.Bytes);
			foreach (string p in g.Problems) Out("PROBLEM " + p);
			foreach (string w in g.Warnings) Out("WARNING " + w);
			foreach (string n in g.Notes) Out("NOTE " + n);
		}

		// ---------------- uninstall (window) ----------------

		private static int UninstallWindow(string target, bool fromTemp)
		{
			if (target == null) target = Path.GetDirectoryName(SelfPath);
			if (!File.Exists(Path.Combine(target, TargetCheck.RecordName)))
			{
				MessageBox.Show("No Zero Hour Remastered install was found in " + target + ". Nothing was removed.", "Uninstall Zero Hour Remastered", MessageBoxButtons.OK, MessageBoxIcon.Information);
				return 1;
			}
			// a program cannot delete its own exe: run a temporary copy from %TEMP%
			if (!fromTemp && TargetCheck.Inside(SelfPath, target))
			{
				string tmp = Path.Combine(Path.GetTempPath(), "ZHR_Uninstall_" + Process.GetCurrentProcess().Id + ".exe");
				File.Copy(SelfPath, tmp, true);
				Process.Start(Uninstaller.TemporaryCopy(tmp, target));
				return 0;
			}
			DialogResult r = MessageBox.Show("Remove Zero Hour Remastered from\n" + target + " ?\n\nYour own Zero Hour, Steam / EA app and Generals Online are not touched.\n\n"
				+ "Keep your Remastered settings, saves, replays (GameData\\UserData) and added mods (Mods)?\n\nYes = remove the game but keep them\nNo = remove everything\nCancel = do nothing",
				"Uninstall Zero Hour Remastered", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
			if (r == DialogResult.Cancel) return 1;
			StringBuilder sb = new StringBuilder();
			string why = Uninstaller.Run(target, r == DialogResult.Yes, true, delegate (string s) { sb.AppendLine(s); });
			MessageBox.Show(why == null ? "Zero Hour Remastered was removed.\n\n" + sb : "Not finished: " + why + "\n\n" + sb, "Uninstall Zero Hour Remastered",
				MessageBoxButtons.OK, why == null ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
			if (fromTemp)
			{
				// delete the temporary copy once this process has ended
				try { Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 >nul & del \"" + SelfPath + "\"") { CreateNoWindow = true, UseShellExecute = false }); } catch (Exception) { }
			}
			return why == null ? 0 : 1;
		}
	}
}
