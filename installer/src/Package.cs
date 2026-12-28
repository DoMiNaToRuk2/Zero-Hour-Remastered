// Zero Hour Remastered setup: our own files (the release package made by tools\make-release.ps1).
//
// Two forms, both next to the setup exe:
//   - the package folder itself (the zip parts extracted into one folder): SHA256SUMS.txt, README.txt, GameData\ ...
//   - the zip parts as downloaded: ZeroHourRemastered-<version>.part1.zip, .part2.zip ... (or one ZeroHourRemastered-<version>.zip).
//     Every part has the same top folder ZeroHourRemastered-<version>/; the setup reads the files straight out of the zips,
//     so the player does not need to unpack anything.
// Neither next to the setup: the setup downloads the zip parts itself (WebSetup.cs, "web mode"). An installed copy is not a
// package (IsInstallFolder): the setup inside it also uses web mode.
// Every file is checked against SHA256SUMS.txt while it is installed. The package never holds EA's files.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace ZeroHourRemastered.Setup
{
	public sealed class PackageFile
	{
		/// <summary>Path inside the package, forward slashes (e.g. GameData/ZeroHourRemastered64.exe).</summary>
		public string Rel;
		public string Sha256;
		public long Size;
		/// <summary>Folder form: the full path. Zip form: the zip and the entry name.</summary>
		public string Path, Zip, Entry;
	}

	public sealed class Package : IDisposable
	{
		public const string SetupExeName = "ZeroHourRemastered-Setup.exe";
		public string Where = "";
		public string Version = "";
		public readonly List<PackageFile> Files = new List<PackageFile>();
		private readonly Dictionary<string, ZipArchive> zips = new Dictionary<string, ZipArchive>(StringComparer.OrdinalIgnoreCase);

		public long Bytes { get { long n = 0; foreach (PackageFile f in Files) n += f.Size; return n; } }

		/// <summary>The package next to the setup (folder first, then zip parts), or the one given. Throws with a plain reason.</summary>
		public static Package Open(string given, string setupFolder)
		{
			if (!string.IsNullOrEmpty(given))
			{
				if (Directory.Exists(given)) return FromFolder(given);
				if (File.Exists(given)) return FromZips(PartsOf(given));
				throw new IOException("The package was not found: " + given);
			}
			if (IsPackageFolder(setupFolder)) return FromFolder(setupFolder);
			List<string> zipsFound = new List<string>();
			foreach (string z in Directory.GetFiles(setupFolder, "ZeroHourRemastered-*.zip"))
				if (IsPackageZip(z)) zipsFound.Add(z);
			if (zipsFound.Count == 0)
				throw new IOException("The game files were not found next to the setup (" + setupFolder + "). Download every ZeroHourRemastered-...part....zip file of the release into the same folder as "
					+ SetupExeName + ", or unpack them there, then start the setup again.");
			zipsFound.Sort(StringComparer.OrdinalIgnoreCase);
			// the newest version only: the parts of one version share the name before .partN
			string first = zipsFound[zipsFound.Count - 1];
			return FromZips(PartsOf(first));
		}

		/// <summary>Whether a zip's name is a package's (whole or a part): not the source zips, not the setup itself zipped
		/// (ZeroHourRemastered-Setup.zip), not an HD add-on.</summary>
		public static bool IsPackageZip(string path)
		{
			string n = System.IO.Path.GetFileName(path);
			return Regex.IsMatch(n, @"^ZeroHourRemastered-(?!Setup|HD).+\.zip$", RegexOptions.IgnoreCase) && !n.EndsWith("-source.zip", StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>An installed copy (it has the install record). It also holds SHA256SUMS.txt and GameData, but it cannot
		/// repair itself: the launcher's updates change files after SHA256SUMS.txt was written, and a damaged file would be its
		/// own source.</summary>
		public static bool IsInstallFolder(string folder) { return File.Exists(System.IO.Path.Combine(folder, TargetCheck.RecordName)); }

		private static bool IsPackageFolder(string folder)
		{
			return File.Exists(System.IO.Path.Combine(folder, "SHA256SUMS.txt")) && Directory.Exists(System.IO.Path.Combine(folder, "GameData")) && !IsInstallFolder(folder);
		}

		/// <summary>Whether the package (folder or zip parts) is next to the setup. If not, the setup downloads it (WebSetup).</summary>
		public static bool LocalExists(string setupFolder)
		{
			try
			{
				if (IsPackageFolder(setupFolder)) return true;
				foreach (string z in Directory.GetFiles(setupFolder, "ZeroHourRemastered-*.zip"))
					if (IsPackageZip(z)) return true;
			}
			catch (Exception) { }
			return false;
		}

		/// <summary>All parts that belong with this zip (name.part1.zip, name.part2.zip ...), or just the zip.</summary>
		public static List<string> PartsOf(string zip)
		{
			List<string> parts = new List<string>();
			Match m = Regex.Match(System.IO.Path.GetFileName(zip), @"^(.*)\.part[0-9]+\.zip$", RegexOptions.IgnoreCase);
			if (!m.Success) { parts.Add(zip); return parts; }
			string dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(zip));
			foreach (string z in Directory.GetFiles(dir, m.Groups[1].Value + ".part*.zip"))
				if (Regex.IsMatch(System.IO.Path.GetFileName(z), "^" + Regex.Escape(m.Groups[1].Value) + @"\.part[0-9]+\.zip$", RegexOptions.IgnoreCase))
					parts.Add(z);
			parts.Sort(StringComparer.OrdinalIgnoreCase);
			return parts;
		}

		public static Package FromFolder(string folder)
		{
			Package p = new Package();
			p.Where = System.IO.Path.GetFullPath(folder).TrimEnd('\\');
			string sums = System.IO.Path.Combine(p.Where, "SHA256SUMS.txt");
			if (!File.Exists(sums)) throw new IOException("Not a Zero Hour Remastered package (no SHA256SUMS.txt): " + p.Where);
			if (IsInstallFolder(p.Where)) throw new IOException("This is an installed copy, not a package: " + p.Where + ". Start its " + SetupExeName + " without a package: it downloads what it needs.");
			Dictionary<string, string> listed = ReadSums(File.ReadAllText(sums));
			foreach (KeyValuePair<string, string> kv in listed)
			{
				string full = System.IO.Path.Combine(p.Where, kv.Key.Replace('/', '\\'));
				if (!File.Exists(full)) throw new IOException("The package is incomplete: " + kv.Key + " is missing. Download and unpack every part of the release into the same folder.");
				p.Files.Add(new PackageFile { Rel = kv.Key, Sha256 = kv.Value, Size = ZeroHourFiles.SizeOf(full), Path = full });
			}
			p.Files.Add(new PackageFile { Rel = "SHA256SUMS.txt", Sha256 = "", Size = ZeroHourFiles.SizeOf(sums), Path = sums });
			p.ReadVersion();
			return p;
		}

		public static Package FromZips(List<string> parts)
		{
			Package p = new Package();
			p.Where = string.Join(", ", parts.ConvertAll(System.IO.Path.GetFileName).ToArray());
			string top = null;
			Dictionary<string, PackageFile> byRel = new Dictionary<string, PackageFile>(StringComparer.OrdinalIgnoreCase);
			byte[] sumsBytes = null;
			foreach (string z in parts)
			{
				ZipArchive a;
				try { a = ZipFile.OpenRead(z); }
				catch (Exception e) { p.Dispose(); throw new IOException(System.IO.Path.GetFileName(z) + " is not a complete zip (download it again): " + e.Message); }
				p.zips[z] = a;
				foreach (ZipArchiveEntry e in a.Entries)
				{
					string name = e.FullName.Replace('\\', '/');
					if (name.EndsWith("/")) continue;
					int slash = name.IndexOf('/');
					if (slash <= 0) { p.Dispose(); throw new IOException(System.IO.Path.GetFileName(z) + " is not a Zero Hour Remastered package part"); }
					string t = name.Substring(0, slash);
					if (top == null) top = t;
					else if (!string.Equals(top, t, StringComparison.OrdinalIgnoreCase)) { p.Dispose(); throw new IOException("The zip parts are of different versions (" + top + " and " + t + "). Keep only the parts of one version next to the setup."); }
					string rel = name.Substring(slash + 1);
					if (byRel.ContainsKey(rel)) { p.Dispose(); throw new IOException(rel + " is in two zip parts"); }
					byRel[rel] = new PackageFile { Rel = rel, Size = e.Length, Zip = z, Entry = e.FullName };
					if (rel == "SHA256SUMS.txt")
						using (Stream s = e.Open()) using (MemoryStream ms = new MemoryStream()) { s.CopyTo(ms); sumsBytes = ms.ToArray(); }
				}
			}
			if (sumsBytes == null) { p.Dispose(); throw new IOException("The first part of the package (with SHA256SUMS.txt) is missing: download every part of the release."); }
			Dictionary<string, string> listed = ReadSums(System.Text.Encoding.ASCII.GetString(sumsBytes));
			foreach (KeyValuePair<string, string> kv in listed)
			{
				PackageFile f;
				if (!byRel.TryGetValue(kv.Key, out f)) { p.Dispose(); throw new IOException("The package is incomplete: " + kv.Key + " is in none of the zip parts. Download every part of the release into the same folder."); }
				f.Sha256 = kv.Value;
				p.Files.Add(f);
			}
			PackageFile sf = byRel["SHA256SUMS.txt"];
			sf.Sha256 = "";
			p.Files.Add(sf);
			p.ReadVersion();
			return p;
		}

		private static Dictionary<string, string> ReadSums(string text)
		{
			Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (string raw in text.Split('\n'))
			{
				string line = raw.TrimEnd('\r');
				if (line.Trim().Length == 0) continue;
				Match m = Regex.Match(line, "^([0-9a-fA-F]{64})  (.+)$");
				if (!m.Success) throw new IOException("SHA256SUMS.txt has a bad line: " + line);
				string rel = m.Groups[2].Value.Replace('\\', '/');
				if (rel.StartsWith("/") || rel.Contains("../") || rel.Contains(":")) throw new IOException("SHA256SUMS.txt names a path outside the package: " + rel);
				d[rel] = m.Groups[1].Value.ToLowerInvariant();
			}
			if (d.Count == 0) throw new IOException("SHA256SUMS.txt is empty");
			return d;
		}

		private void ReadVersion()
		{
			foreach (PackageFile f in Files)
				if (string.Equals(f.Rel, "GameData/ZHR_Version.txt", StringComparison.OrdinalIgnoreCase))
					using (Stream s = OpenFile(f)) using (StreamReader r = new StreamReader(s)) Version = r.ReadToEnd().Trim();
			bool hasGame = false, oldNames = false;
			foreach (PackageFile f in Files)
				if (string.Equals(f.Rel, "GameData/ZeroHourRemastered64.exe", StringComparison.OrdinalIgnoreCase)) hasGame = true;
				else if (string.Equals(f.Rel, "GameData/0HourRemastered64.exe", StringComparison.OrdinalIgnoreCase)) oldNames = true;
			if (!hasGame && oldNames) throw new IOException("This package is from an older release than this setup (" + Version + "). Download the newest zip parts, or move the old ones away and let the setup download the game by itself.");
			if (!hasGame) throw new IOException("The package holds no GameData/ZeroHourRemastered64.exe: it is not a Zero Hour Remastered release.");
		}

		public Stream OpenFile(PackageFile f)
		{
			if (f.Path != null) return ZeroHourFiles.OpenRead(f.Path);
			ZipArchive a = zips[f.Zip];
			lock (a) return a.GetEntry(f.Entry).Open();
		}

		/// <summary>Where a package file goes inside the install folder.</summary>
		public static string TargetOf(PackageFile f) { return f.Rel.Replace('/', '\\'); }

		public void Dispose()
		{
			foreach (ZipArchive a in zips.Values) a.Dispose();
			zips.Clear();
		}
	}
}
