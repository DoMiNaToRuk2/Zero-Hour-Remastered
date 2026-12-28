// Zero Hour Remastered setup: the install folder rules, the copy (with checks), shortcuts and uninstall.
//
// The player's own game is only ever opened for reading (FileAccess.Read). Everything is written inside the install
// folder, plus (not in test mode) the Start menu / desktop shortcuts and the "Apps" entry under HKCU (no admin rights).
// Install record: <install folder>\ZHR_Install.txt. It marks the folder as ours, so a later setup can repair or upgrade
// it and the uninstaller removes only a folder that has it.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace ZeroHourRemastered.Setup
{
	public static class TargetCheck
	{
		public const string RecordName = "ZHR_Install.txt";
		public const string ProductFolder = "Zero Hour Remastered";
		/// <summary>The game uses old-style (ANSI, 260 character) paths: the folder must leave room for the longest file inside.</summary>
		public static int MaxTargetLength = 150;   // tests raise it: their work folder is deep

		/// <summary>The suggested install folder: %LOCALAPPDATA%\Programs\Zero Hour Remastered when the game can use that path
		/// (user names with letters outside the Windows code page cannot), else C:\Games\Zero Hour Remastered.</summary>
		public static string Default()
		{
			string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
			List<string> c = new List<string>();
			if (!string.IsNullOrEmpty(local)) c.Add(Path.Combine(Path.Combine(local, "Programs"), ProductFolder));
			string sys = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
			if (string.IsNullOrEmpty(sys)) sys = "C:\\";
			c.Add(Path.Combine(Path.Combine(sys, "Games"), ProductFolder));
			foreach (string t in c)
			{
				List<string> w = new List<string>();
				if (Refusal(t, null, w) == null) return t;
			}
			return c[c.Count - 1];
		}

		/// <summary>Null if the setup may install into this folder, else why not (plain words). Warnings go into 'warnings'.</summary>
		public static string Refusal(string target, GameSource source, List<string> warnings)
		{
			if (string.IsNullOrEmpty(target) || target.Trim().Length == 0) return "Choose a folder to install into.";
			string full;
			try { full = Path.GetFullPath(target.Trim()).TrimEnd('\\'); }
			catch (Exception e) { return "The folder name is not valid: " + e.Message; }
			if (full.StartsWith("\\\\")) return "Choose a folder on this PC's own drive, not a network folder.";
			if (full.Length <= 3) return "Choose a folder, not a whole drive (for example " + full.TrimEnd('\\') + "\\Games\\" + ProductFolder + ").";
			if (full.Length > MaxTargetLength) return "The folder path is too long for the game (" + full.Length + " characters, at most " + MaxTargetLength + "). Choose a shorter one, such as C:\\Games\\" + ProductFolder + ".";
			string ansi = Encoding.Default.GetString(Encoding.Default.GetBytes(full));
			if (ansi != full) return "The folder path has letters the game cannot use on this Windows (the game is from 2003 and uses old-style paths). Choose a folder with plain letters, such as C:\\Games\\" + ProductFolder + ".";
			foreach (char ch in full) if (ch == ';' || ch == '%' || ch == '"') return "Choose a folder without ; % or \" in its name.";

			string low = full.ToLowerInvariant() + "\\";
			foreach (Environment.SpecialFolder sf in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.Windows,
				Environment.SpecialFolder.CommonApplicationData })
			{
				string p = Environment.GetFolderPath(sf);
				if (!string.IsNullOrEmpty(p) && Inside(full, p))
					return "Do not install into " + p + " (Windows protects it, and the game must be able to write its settings next to itself). Choose a folder such as C:\\Games\\" + ProductFolder + ".";
			}
			string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
			if (!string.IsNullOrEmpty(profile) && ZeroHourFiles.Same(full, profile.TrimEnd('\\'))) return "Choose a folder inside your user folder, not the user folder itself.";
			string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
			if (!string.IsNullOrEmpty(docs) && Inside(full, docs))
				return "Do not install into Documents (Zero Hour and Generals Online keep their own data there). Choose a folder such as C:\\Games\\" + ProductFolder + ".";
			if (low.Contains("\\steamapps\\") || low.Contains("\\steam\\") || low.Contains("\\steamlibrary\\") || low.Contains("\\steam library\\"))
				return "Do not install into a Steam folder: Steam may change or delete files there. Choose a folder such as C:\\Games\\" + ProductFolder + ".";
			if (low.Contains("\\ea games\\") || low.Contains("\\origin games\\") || low.Contains("\\electronic arts\\") || low.Contains("\\ea app\\"))
				return "Do not install into an EA app / Origin games folder: the EA app may change or delete files there. Choose a folder such as C:\\Games\\" + ProductFolder + ".";
			if (source != null)
			{
				foreach (string s in new[] { source.ZeroHourFolder, source.GeneralsFolder })
				{
					if (string.IsNullOrEmpty(s)) continue;
					if (Inside(full, s)) return "Do not install inside your Zero Hour folder (" + s + "): the setup never writes there. Choose another folder.";
					if (Inside(s, full)) return "Your Zero Hour is inside this folder (" + s + "). Choose a separate, new folder.";
				}
			}
			foreach (string v in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
			{
				string od = Environment.GetEnvironmentVariable(v);
				if (!string.IsNullOrEmpty(od) && Inside(full, od))
				{
					warnings.Add("This folder is in OneDrive: OneDrive would upload about 12 GB and may move game files to the cloud while you play. A folder such as C:\\Games\\" + ProductFolder + " is better.");
					break;
				}
			}
			if (Directory.Exists(full))
			{
				string state = FolderState(full);
				if (state == "other")
					return "This folder already holds other files. Choose a new or empty folder (the setup creates it), for example " + Path.Combine(full, ProductFolder) + ".";
				if (state == "ours") warnings.Add("Zero Hour Remastered is already installed here: it will be repaired / updated. Your settings, saves and replays (GameData\\UserData) are kept.");
				if (state == "userdata") warnings.Add("Settings or mods kept from an earlier install were found here (GameData\\UserData, Mods): they are kept.");
			}
			return null;
		}

		public const string ModsFolder = "Mods";

		/// <summary>"none" (missing or empty), "ours" (has the install record), "userdata" (only GameData\UserData, kept by an
		/// uninstall), "other".</summary>
		public static string FolderState(string folder)
		{
			if (!Directory.Exists(folder)) return "none";
			if (File.Exists(Path.Combine(folder, RecordName))) return "ours";
			// the setup's own download folder (web mode) does not count
			try
			{
				string[] entries = Array.FindAll(Directory.GetFileSystemEntries(folder),
					delegate (string e) { return !((ZeroHourFiles.Same(Path.GetFileName(e), WebSetup.DownloadFolderName) || ZeroHourFiles.Same(Path.GetFileName(e), ModsFolder)) && Directory.Exists(e)); });
				bool mods = Directory.Exists(Path.Combine(folder, ModsFolder));	// the player's own mods, kept by an uninstall
				if (entries.Length == 0) return mods ? "userdata" : "none";
				if (entries.Length == 1 && ZeroHourFiles.Same(Path.GetFileName(entries[0]), "GameData") && Directory.Exists(entries[0]))
				{
					string[] inner = Directory.GetFileSystemEntries(entries[0]);
					if (inner.Length == 0) return mods ? "userdata" : "none";
					if (inner.Length == 1 && ZeroHourFiles.Same(Path.GetFileName(inner[0]), "UserData")) return "userdata";
				}
			}
			catch (UnauthorizedAccessException) { }   // a folder Windows does not let us look into
			catch (IOException) { }
			return "other";
		}

		public static bool Inside(string path, string folder)
		{
			try
			{
				string a = Path.GetFullPath(path).TrimEnd('\\') + "\\";
				string b = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
				return a.StartsWith(b, StringComparison.OrdinalIgnoreCase);
			}
			catch (Exception) { return false; }
		}

		/// <summary>Test mode only (--test-free-bytes): pretend the drive has this much free space.</summary>
		internal static long FreeBytesOverride = -1;

		/// <summary>Free bytes on the drive of the folder (or of its nearest existing parent), -1 if unknown.</summary>
		public static long FreeBytes(string folder)
		{
			if (FreeBytesOverride >= 0) return FreeBytesOverride;
			try
			{
				string root = Path.GetPathRoot(Path.GetFullPath(folder));
				return new DriveInfo(root).AvailableFreeSpace;
			}
			catch (Exception) { return -1; }
		}
	}

	public sealed class InstallOptions
	{
		public string Target;
		public GameSource Source;
		public Package Package;
		public bool StartMenu, Desktop, Register;
		/// <summary>The running setup exe (copied into the install folder for uninstall / repair when the package has none).</summary>
		public string SetupExe;
	}

	public delegate void InstallProgress(long done, long total, string what);

	public sealed class Installer
	{
		public const long ReserveBytes = 1L << 30;   // room for settings, replays and the launcher's menu packs
		public InstallProgress Progress;
		public Action<string> Log;
		public volatile bool Cancel;
		public int Copied, Skipped, Retries;
		private long done, total;

		private void Say(string s) { if (Log != null) Log(s); }

		/// <summary>Bytes still to write into the target (files already there and right are not counted).</summary>
		public static long NeededBytes(InstallOptions o)
		{
			long n = ReserveBytes;
			foreach (CopyItem c in o.Source.Files) n += c.Size;
			if (o.Package != null) foreach (PackageFile f in o.Package.Files) n += f.Size;
			// files of an earlier install are replaced in place: count only what is new
			string t = o.Target;
			if (Directory.Exists(t))
			{
				foreach (CopyItem c in o.Source.Files) { FileInfo fi = new FileInfo(Path.Combine(t, c.Target)); if (fi.Exists) n -= Math.Min(fi.Length, c.Size); }
				if (o.Package != null) foreach (PackageFile f in o.Package.Files) { FileInfo fi = new FileInfo(Path.Combine(t, Package.TargetOf(f))); if (fi.Exists) n -= Math.Min(fi.Length, f.Size); }
			}
			return Math.Max(n, ReserveBytes);
		}

		/// <summary>Installs. Returns null when everything was copied and checked, else what went wrong (the folder can be
		/// repaired by running the setup again).</summary>
		public string Run(InstallOptions o)
		{
			List<string> warnings = new List<string>();
			string why = TargetCheck.Refusal(o.Target, o.Source, warnings);
			if (why != null) return why;
			if (!o.Source.Ok) return string.Join(" ", o.Source.Problems.ToArray());
			string target = Path.GetFullPath(o.Target).TrimEnd('\\');
			try
			{
				Directory.CreateDirectory(target);
				string probe = Path.Combine(target, "zhr_write_test.tmp");
				File.WriteAllText(probe, "test");
				File.Delete(probe);
			}
			catch (Exception e) { return "Cannot write to " + target + ": " + e.Message + ". Choose another folder."; }
			List<string> running = RunningFrom(target);
			if (running.Count > 0) return "Close Zero Hour Remastered first (" + string.Join(", ", running.ToArray()) + " is running from this folder).";

			long need = NeededBytes(o);
			long free = TargetCheck.FreeBytes(target);
			if (free >= 0 && free < need)
				return "Not enough free space on " + Path.GetPathRoot(target) + ": " + Gb(need) + " needed, " + Gb(free) + " free. Free some space or choose another drive.";

			total = 0;
			foreach (CopyItem c in o.Source.Files) total += c.Size;
			if (o.Package != null) foreach (PackageFile f in o.Package.Files) total += f.Size;
			done = 0;
			WriteRecord(target, o, "installing", null);
			Say("Installing into " + target);
			Say("Zero Hour: " + o.Source.ZeroHourFolder + " (" + o.Source.Store + ", " + o.Source.Language + ")");
			Say("Generals: " + o.Source.GeneralsFolder);
			List<string> lines = new List<string>();
			try
			{
				foreach (CopyItem c in o.Source.Files)
				{
					if (Cancel) return "Stopped. Run the setup again to finish (files already copied are kept and checked).";
					string sha = CopyChecked(c.Source, null, null, Path.Combine(target, c.Target), c.Size, c.Sha256, c.From + ": " + c.Target);
					lines.Add(sha + " " + c.Size + " " + c.Target);
				}
				if (o.Package != null)
					foreach (PackageFile f in o.Package.Files)
					{
						if (Cancel) return "Stopped. Run the setup again to finish (files already copied are kept and checked).";
						string sha = CopyChecked(f.Path, o.Package, f, Path.Combine(target, Package.TargetOf(f)), f.Size, f.Sha256, "package: " + f.Rel);
						lines.Add(sha + " " + f.Size + " " + Package.TargetOf(f));
					}
				// the setup itself stays in the folder: it is the uninstaller and repairs the install
				string setupCopy = Path.Combine(target, Package.SetupExeName);
				if (!string.IsNullOrEmpty(o.SetupExe) && File.Exists(o.SetupExe) && !ZeroHourFiles.Same(Path.GetFullPath(o.SetupExe), setupCopy))
				{
					bool packaged = false;
					if (o.Package != null) foreach (PackageFile f in o.Package.Files) if (ZeroHourFiles.Same(f.Rel, Package.SetupExeName)) packaged = true;
					if (!packaged)
					{
						string sha = CopyChecked(o.SetupExe, null, null, setupCopy, ZeroHourFiles.SizeOf(o.SetupExe), "", "setup");
						lines.Add(sha + " " + new FileInfo(setupCopy).Length + " " + Package.SetupExeName);
					}
				}
			}
			catch (Exception e)
			{
				Say("FAILED: " + e.Message);
				return e.Message;
			}
			WriteRecord(target, o, "complete", lines);
			if (o.Package != null) RemoveOldNames(target);
			TryDelete(Path.Combine(target, Package.SetupExeName + SetAsideSuffix));   // stays while it is the running setup
			Say(string.Format("Done: {0} files copied, {1} already there and checked, {2} retries.", Copied, Skipped, Retries));
			if (o.StartMenu || o.Desktop || o.Register)
			{
				try { Shortcuts.CreateAll(target, o.StartMenu, o.Desktop, o.Register, o.Package != null ? o.Package.Version : "", total); }
				catch (Exception e) { Say("Shortcuts could not be made: " + e.Message + " (start GameData\\ZeroHourRemasteredLauncher.exe yourself)"); }
			}
			return null;
		}

		/// <summary>An upgrade of an install from before 22 Dec 2026: the game, the launcher and their .pdb files had names that
		/// began with "0Hour". The package has just put them there under their new names, so the old ones go (only those exact
		/// names in GameData, and an old launcher an update had renamed to .old).</summary>
		private void RemoveOldNames(string target)
		{
			string gd = Path.Combine(target, "GameData");
			List<string> old = new List<string>();
			foreach (string n in ZeroHourFiles.OldNames) if (File.Exists(Path.Combine(gd, n))) old.Add(Path.Combine(gd, n));
			if (Directory.Exists(gd)) old.AddRange(Directory.GetFiles(gd, ZeroHourFiles.OldLauncherExe + ".old*"));
			foreach (string f in old)
			{
				try
				{
					Retry(delegate { if (File.Exists(f)) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } return ""; }, f);
					Say("removed " + Path.GetFileName(f) + " (it has a new name now)");
				}
				catch (Exception e) { Say("could not remove the old " + Path.GetFileName(f) + ": " + e.Message + " (you can delete it yourself)"); }
			}
		}

		/// <summary>Copies one file into the target and checks it: the size, and the SHA-256 of what was written read back from
		/// disk against the source's (and against 'expectSha' when given). A file already there with the right content is kept.
		/// Antivirus programs sometimes hold a new file for a moment: each step is tried again a few times.
		/// Returns the SHA-256.</summary>
		private string CopyChecked(string source, Package pkg, PackageFile pf, string target, long size, string expectSha, string what)
		{
			if (Progress != null) Progress(done, total, what);
			Directory.CreateDirectory(Path.GetDirectoryName(target));
			// already there (repair / upgrade)?
			FileInfo have = new FileInfo(target);
			if (have.Exists && have.Length == size)
			{
				string expect = expectSha;
				if (string.IsNullOrEmpty(expect) && source != null) expect = Retry(delegate { return ZeroHourFiles.Sha256OfFile(source); }, what);
				string got = Retry(delegate { return ZeroHourFiles.Sha256OfFile(target); }, what);
				if (!string.IsNullOrEmpty(expect) && got == expect)
				{
					++Skipped;
					done += size;
					return got;
				}
			}
			string part = target + ".zhrpart";
			string result = null;
			for (int attempt = 1; ; ++attempt)
			{
				try
				{
					string copySha = CopyOnce(source, pkg, pf, part, size);
					if (!string.IsNullOrEmpty(expectSha) && copySha != expectSha)
						throw new InvalidDataException("the file in the package is damaged (" + what + "): download the release again");
					string back = ZeroHourFiles.Sha256OfFile(part);
					if (back != copySha) throw new IOException("the copy of " + what + " reads back differently from the original (disk problem?)");
					if (new FileInfo(part).Length != size) throw new IOException("the copy of " + what + " has the wrong size");
					if (File.Exists(target))
					{
						File.SetAttributes(target, FileAttributes.Normal);
						try { File.Delete(target); }
						catch (UnauthorizedAccessException) { if (!ZeroHourFiles.Same(Path.GetFileName(target), Package.SetupExeName)) throw; SetAside(target); }
					}
					File.Move(part, target);
					result = copySha;
					break;
				}
				catch (InvalidDataException) { TryDelete(part); throw; }
				catch (Exception e)
				{
					if (Cancel) { TryDelete(part); throw new IOException("stopped"); }
					if (attempt >= 5 || !(e is IOException || e is UnauthorizedAccessException))
					{
						TryDelete(part);
						throw new IOException("Could not copy " + what + ": " + e.Message + " (if your antivirus blocked it, allow the install folder and run the setup again)");
					}
					++Retries;
					Say("  retrying " + what + " (" + e.Message + ")");
					Thread.Sleep(1000 * attempt);
				}
			}
			++Copied;
			done += size;
			return result;
		}

		public const string SetAsideSuffix = ".old";

		/// <summary>Windows does not let a running program's file be deleted or replaced, only renamed. A setup that updates the
		/// install folder it was started from gets a new name; the next install (or the uninstall) deletes it.</summary>
		private static void SetAside(string path)
		{
			string old = path + SetAsideSuffix;
			if (File.Exists(old)) File.Delete(old);
			File.Move(path, old);
		}

		private string CopyOnce(string source, Package pkg, PackageFile pf, string part, long size)
		{
			long startDone = done;
			using (Stream src = pkg != null ? pkg.OpenFile(pf) : ZeroHourFiles.OpenRead(source))
			using (FileStream dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
			using (SHA256 sha = SHA256.Create())
			{
				byte[] buf = new byte[1 << 20];
				long n = 0;
				int r;
				DateTime last = DateTime.MinValue;
				while ((r = src.Read(buf, 0, buf.Length)) > 0)
				{
					if (Cancel) throw new IOException("stopped");
					sha.TransformBlock(buf, 0, r, null, 0);
					dst.Write(buf, 0, r);
					n += r;
					if (Progress != null && (DateTime.UtcNow - last).TotalMilliseconds > 200) { last = DateTime.UtcNow; Progress(startDone + n, total, null); }
				}
				sha.TransformFinalBlock(buf, 0, 0);
				dst.Flush(true);
				if (n != size) throw new IOException("read " + n + " bytes but expected " + size + " (did the file change while copying?)");
				return ZeroHourFiles.Hex(sha.Hash);
			}
		}

		private string Retry(Func<string> f, string what)
		{
			for (int attempt = 1; ; ++attempt)
			{
				try { return f(); }
				catch (Exception e)
				{
					if (attempt >= 5 || !(e is IOException || e is UnauthorizedAccessException)) throw new IOException("Could not read " + what + ": " + e.Message);
					++Retries;
					Thread.Sleep(1000 * attempt);
				}
			}
		}

		private static void TryDelete(string p) { try { if (File.Exists(p)) { File.SetAttributes(p, FileAttributes.Normal); File.Delete(p); } } catch (Exception) { } }

		public static string Gb(long b) { return (b / (1024.0 * 1024 * 1024)).ToString("0.0") + " GB"; }

		private static void WriteRecord(string target, InstallOptions o, string state, List<string> lines)
		{
			StringBuilder sb = new StringBuilder();
			sb.AppendLine("Zero Hour Remastered install record (written by " + Package.SetupExeName + "; used to repair, update and uninstall this folder).");
			sb.AppendLine("state=" + state);
			sb.AppendLine("version=" + (o.Package != null ? o.Package.Version : ""));
			sb.AppendLine("date=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
			sb.AppendLine("zeroHour=" + o.Source.ZeroHourFolder);
			sb.AppendLine("store=" + o.Source.Store);
			sb.AppendLine("language=" + o.Source.Language);
			sb.AppendLine("generals=" + o.Source.GeneralsFolder);
			sb.AppendLine("communityPatch=" + (o.Source.CommunityPatch ?? "not found"));
			if (lines != null) foreach (string l in lines) sb.AppendLine("file=" + l);
			File.WriteAllText(Path.Combine(target, TargetCheck.RecordName), sb.ToString(), new UTF8Encoding(false));
		}

		// ---- running games ----

		[DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(int access, bool inherit, int processId);
		[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
		[DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

		/// <summary>Programs running from inside the folder (the game, the launcher), except this setup.</summary>
		public static List<string> RunningFrom(string folder)
		{
			List<string> names = new List<string>();
			int self = Process.GetCurrentProcess().Id;
			foreach (Process p in Process.GetProcesses())
			{
				try
				{
					if (p.Id == self) continue;
					IntPtr h = OpenProcess(0x1000, false, p.Id);
					if (h == IntPtr.Zero) continue;
					try
					{
						StringBuilder sb = new StringBuilder(1024);
						int size = sb.Capacity;
						if (QueryFullProcessImageName(h, 0, sb, ref size) && TargetCheck.Inside(sb.ToString(0, size), folder))
							names.Add(Path.GetFileName(sb.ToString(0, size)));
					}
					finally { CloseHandle(h); }
				}
				catch (Exception) { }
				finally { p.Dispose(); }
			}
			return names;
		}
	}

	/// <summary>Start menu / desktop shortcuts and the entry in Windows' installed apps list (HKCU, no admin). Never used in
	/// test mode.</summary>
	public static class Shortcuts
	{
		public const string UninstallKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\ZeroHourRemastered";
		public const string LinkName = "Zero Hour Remastered.lnk";
		public const string LauncherRel = "GameData\\ZeroHourRemasteredLauncher.exe";
		public const string UninstallLinkName = "Uninstall Zero Hour Remastered.lnk";

		public static string StartMenuFolder()
		{
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), TargetCheck.ProductFolder);
		}

		public static string DesktopLink()
		{
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), LinkName);
		}

		public static void CreateAll(string target, bool startMenu, bool desktop, bool register, string version, long bytes)
		{
			string launcher = Path.Combine(target, Shortcuts.LauncherRel);
			string setup = Path.Combine(target, Package.SetupExeName);
			if (startMenu)
			{
				string dir = StartMenuFolder();
				Directory.CreateDirectory(dir);
				Create(Path.Combine(dir, LinkName), launcher, "", Path.GetDirectoryName(launcher), "Zero Hour Remastered: settings and Play");
				Create(Path.Combine(dir, UninstallLinkName), setup, "--uninstall", target, "Remove Zero Hour Remastered (your own Zero Hour stays as it is)");
			}
			if (desktop)
				Create(DesktopLink(), launcher, "", Path.GetDirectoryName(launcher), "Zero Hour Remastered: settings and Play");
			// shortcuts of an earlier install that still open the launcher under its old name (also when the box was not ticked now)
			RepointOld(Path.Combine(StartMenuFolder(), LinkName), target);
			RepointOld(DesktopLink(), target);
			if (register)
			{
				using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(UninstallKey))
				{
					k.SetValue("DisplayName", "Zero Hour Remastered");
					k.SetValue("DisplayVersion", version ?? "");
					k.SetValue("Publisher", "Zero Hour Remastered (fan project)");
					k.SetValue("InstallLocation", target);
					k.SetValue("DisplayIcon", launcher);
					k.SetValue("UninstallString", "\"" + setup + "\" --uninstall");
					k.SetValue("NoModify", 1, Microsoft.Win32.RegistryValueKind.DWord);
					k.SetValue("NoRepair", 1, Microsoft.Win32.RegistryValueKind.DWord);
					k.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, bytes / 1024), Microsoft.Win32.RegistryValueKind.DWord);
				}
			}
		}

		/// <summary>A shortcut that opens this install's launcher under its old name (before 22 Dec 2026) opens the new one; any
		/// other shortcut, or none, is left alone. Returns whether it was changed.</summary>
		public static bool RepointOld(string lnk, string target)
		{
			string to = TargetOf(lnk);
			if (to == null || !ZeroHourFiles.Same(to, Path.Combine(target, "GameData\\" + ZeroHourFiles.OldLauncherExe))) return false;
			string launcher = Path.Combine(target, LauncherRel);
			Create(lnk, launcher, "", Path.GetDirectoryName(launcher), "Zero Hour Remastered: settings and Play");
			return true;
		}

		/// <summary>Makes a .lnk file (Windows Script Host's shortcut object, part of every Windows).</summary>
		public static void Create(string lnk, string targetPath, string arguments, string workingDir, string description)
		{
			Type t = Type.GetTypeFromProgID("WScript.Shell");
			object shell = Activator.CreateInstance(t);
			try
			{
				object link = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
				Type lt = link.GetType();
				lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { targetPath });
				lt.InvokeMember("Arguments", BindingFlags.SetProperty, null, link, new object[] { arguments ?? "" });
				lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { workingDir ?? "" });
				lt.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { description ?? "" });
				if (File.Exists(targetPath) && targetPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
					lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { targetPath + ",0" });
				lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
				Marshal.FinalReleaseComObject(link);
			}
			finally { Marshal.FinalReleaseComObject(shell); }
		}

		/// <summary>Where a .lnk points, or null.</summary>
		public static string TargetOf(string lnk)
		{
			if (!File.Exists(lnk)) return null;
			Type t = Type.GetTypeFromProgID("WScript.Shell");
			object shell = Activator.CreateInstance(t);
			try
			{
				object link = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
				string p = (string)link.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, link, null);
				Marshal.FinalReleaseComObject(link);
				return p;
			}
			catch (Exception) { return null; }
			finally { Marshal.FinalReleaseComObject(shell); }
		}

		/// <summary>Removes the shortcuts and the apps-list entry that point at this install folder (nothing else).</summary>
		public static void RemoveAll(string target, Action<string> log)
		{
			string dir = StartMenuFolder();
			foreach (string n in new[] { LinkName, UninstallLinkName })
			{
				string l = Path.Combine(dir, n);
				string to = TargetOf(l);
				if (to != null && TargetCheck.Inside(to, target)) { File.Delete(l); log("removed " + l); }
			}
			try { if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir); } catch (Exception) { }
			string d = DesktopLink();
			string dt = TargetOf(d);
			if (dt != null && TargetCheck.Inside(dt, target)) { File.Delete(d); log("removed " + d); }
			using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(UninstallKey))
			{
				if (k == null) return;
				string loc = k.GetValue("InstallLocation") as string;
				if (loc == null || !ZeroHourFiles.Same(loc.TrimEnd('\\'), target.TrimEnd('\\'))) return;
			}
			Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
			log("removed the entry in Windows' installed apps list");
		}
	}

	public static class Uninstaller
	{
		/// <summary>How the temporary copy of the setup is started that removes the install folder: from the temp folder, never
		/// from the install folder (it would inherit that as its current folder, and Windows would keep the empty folder).</summary>
		public static ProcessStartInfo TemporaryCopy(string tempExe, string target)
		{
			return new ProcessStartInfo(tempExe, "--uninstall --from-temp --target \"" + target.TrimEnd('\\') + "\"")
				{ UseShellExecute = false, WorkingDirectory = Path.GetTempPath() };
		}

		private static bool IsLink(string folder) { return (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0; }

		/// <summary>Every file and folder below this one. A link to a folder elsewhere is listed, but never gone into: what it
		/// points to is not ours.</summary>
		private static void Walk(string folder, Predicate<string> keep, List<string> files, List<string> folders)
		{
			files.AddRange(Directory.GetFiles(folder));
			foreach (string d in Directory.GetDirectories(folder))
			{
				if (keep(d)) continue;
				folders.Add(d);
				if (!IsLink(d)) Walk(d, keep, files, folders);
			}
		}

		/// <summary>Deletes the install folder (or all of it except GameData\UserData and Mods). Only a folder with the install record
		/// is touched. Returns null when done, else why not.</summary>
		public static string Run(string target, bool keepUserData, bool shortcuts, Action<string> log)
		{
			string full;
			try { full = Path.GetFullPath(target).TrimEnd('\\'); } catch (Exception e) { return e.Message; }
			if (full.Length <= 3) return "Refused: " + full + " is a whole drive.";
			if (!File.Exists(Path.Combine(full, TargetCheck.RecordName)))
				return "Refused: " + full + " has no " + TargetCheck.RecordName + ", so it was not made by this setup. Nothing was deleted.";
			foreach (Environment.SpecialFolder sf in new[] { Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.Desktop,
				Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
			{
				string p = Environment.GetFolderPath(sf);
				if (!string.IsNullOrEmpty(p) && ZeroHourFiles.Same(p.TrimEnd('\\'), full)) return "Refused: " + full + " is a Windows folder.";
			}
			List<string> running = Installer.RunningFrom(full);
			if (running.Count > 0) return "Close Zero Hour Remastered first (" + string.Join(", ", running.ToArray()) + " is running from " + full + ").";
			// Windows does not delete a folder that is some program's current folder: leave it (the Start menu entry starts there)
			try { Directory.SetCurrentDirectory(Path.GetTempPath()); } catch (Exception e) { log("current folder: " + e.Message); }
			string userData = Path.Combine(full, "GameData\\UserData");
			string mods = Path.Combine(full, TargetCheck.ModsFolder);
			int deleted = 0, failed = 0;
			List<string> files = new List<string>(), folders = new List<string>();
			Walk(full, delegate (string d) { return keepUserData && (ZeroHourFiles.Same(d, userData) || ZeroHourFiles.Same(d, mods)); }, files, folders);
			foreach (string f in files)
			{
				if (ZeroHourFiles.Same(f, Path.Combine(full, TargetCheck.RecordName))) continue;
				try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); ++deleted; }
				catch (Exception e) { ++failed; log("could not delete " + f + ": " + e.Message); }
			}
			string[] dirs = folders.ToArray();
			Array.Sort(dirs, delegate (string a, string b) { return b.Length.CompareTo(a.Length); });
			foreach (string d in dirs)
			{
				if (keepUserData && TargetCheck.Inside(userData, d) && Directory.Exists(userData)) continue;
				try { if (IsLink(d) || Directory.GetFileSystemEntries(d).Length == 0) Directory.Delete(d); } catch (Exception) { }
			}
			if (failed > 0) return failed + " file(s) could not be deleted (see above); the install record is kept so you can try again.";
			File.Delete(Path.Combine(full, TargetCheck.RecordName));
			try { if (Directory.GetFileSystemEntries(full).Length == 0) Directory.Delete(full); } catch (Exception) { }
			log(deleted + " files deleted" + (keepUserData ? "; your settings, saves and replays are kept in " + userData + (Directory.Exists(mods) ? " and your mods in " + mods : "") : ""));
			if (shortcuts)
			{
				try { Shortcuts.RemoveAll(full, log); }
				catch (Exception e) { log("shortcuts: " + e.Message); }
			}
			return null;
		}
	}
}
