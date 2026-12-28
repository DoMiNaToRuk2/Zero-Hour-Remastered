// Zero Hour Remastered setup: web mode - the setup downloads the game files by itself (docs\INSTALL.md).
//
// Used when the zip parts (or the unpacked package) are NOT next to the setup exe. The setup then reads the newest
// release of the player download repository (Owner/Repo below, the same as launcher\update.json) from GitHub:
//
//   https://github.com/<Owner>/<Repo>/releases/latest/download/zhr-setup.json    (no login, no GitHub API)
//
// That file is written and signed by tools\publish-update.ps1, with the same key and the same scheme as the launcher's
// update list (launcher\src\Updater.cs):
//     line 1:   ZHRSIG1 <base64 RSA-PSS SHA-256 signature of everything after the first line feed>
//     the rest: { "format": 1, "product": "ZeroHourRemastered", "kind": "setup", "version": "1.0.3",
//                 "packageVersion": "1.0.0", "packageBytes": 8100000000, "published": "...", "notes": "...",
//                 "parts": [ { "name": "ZeroHourRemastered-1.0.0.part1.zip", "size": 123, "sha256": "<64 hex>",
//                              "url": "https://github.com/<Owner>/<Repo>/releases/download/v1.0.0/ZeroHourRemastered-1.0.0.part1.zip" } ] }
// The public key is the launcher's (launcher\src\UpdateKey.cs is compiled into the setup too): while it is empty the
// setup never downloads anything and says so. A list that is not signed by that key, or that is the launcher's update
// list ("kind" missing), is refused whole.
//
// Downloading: into <install folder>\ZHR_Download (on the drive the player chose). Each part goes to <name>.partial
// first; an interrupted download (dropped connection, setup closed, PC restarted) continues where it stopped (HTTP
// Range). Every finished part is checked against its SHA-256; a damaged part is deleted and downloaded again (only that
// part). After a successful install the folder is deleted unless the player asked to keep it.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace ZeroHourRemastered.Setup
{
	public sealed class SetupPart
	{
		public string Name, Sha256, Url;
		public long Size;
	}

	public sealed class SetupManifest
	{
		public int Format;
		public string Version = "", PackageVersion = "", Published = "", Notes = "";
		/// <summary>Bytes of the package's files once unpacked (what the install writes from the parts); -1 = not given.</summary>
		public long PackageBytes = -1;
		public readonly List<SetupPart> Parts = new List<SetupPart>();
		public long DownloadBytes { get { long n = 0; foreach (SetupPart p in Parts) n += p.Size; return n; } }
	}

	public delegate void DownloadProgress(long done, long total, double bytesPerSecond, string what);

	public static class WebSetup
	{
		/// <summary>The player download repository: keep equal to launcher\update.json (a unit test checks it).</summary>
		public const string Owner = "DoMiNaToRuk2", Repo = "Zero-Hour-Remastered";
		public const string ManifestAsset = "zhr-setup.json";
		public const string SignatureTag = "ZHRSIG1 ";
		public const string Kind = "setup";
		public const string DownloadFolderName = "ZHR_Download";
		public const int ManifestFormat = 1;
		public const long MaxManifestBytes = 256 * 1024, MaxPartBytes = 2L * 1024 * 1024 * 1024 - 1;

		/// <summary>Test mode only (--test-key): the public key to trust instead of the built-in one.</summary>
		internal static string TestKeyXml;
		/// <summary>Test mode only (--base-url): replaces https://github.com/ (http to this PC only).</summary>
		internal static string TestBaseUrl;
		/// <summary>How often one part is tried before giving up (tries that made progress do not count), and the wait.</summary>
		internal static int Attempts = 8, RetryDelayMs = 2000;

		private static readonly Regex VersionText = new Regex(@"^[A-Za-z0-9._-]{1,40}$");
		private static readonly Regex PartName = new Regex(@"^(ZeroHourRemastered-[A-Za-z0-9._-]{1,60}?)(\.part[0-9]{1,3})?\.zip$", RegexOptions.IgnoreCase);

		public static string TrustedKey { get { return TestKeyXml ?? ZeroHourRemastered.Launcher.UpdateKey.PublicKeyXml; } }
		public static string ReleasesPage { get { return "https://github.com/" + Owner + "/" + Repo + "/releases"; } }

		public static string ManifestUrl
		{
			get
			{
				string b = TestBaseUrl ?? "https://github.com/";
				return b.TrimEnd('/') + "/" + Owner + "/" + Repo + "/releases/latest/download/" + ManifestAsset;
			}
		}

		/// <summary>Null when this setup may download; else why not, in plain words.</summary>
		public static string NotSetUp()
		{
			if (string.IsNullOrEmpty(TrustedKey))
				return "This copy of the setup cannot download the game by itself (the download is not set up yet: it was built without the "
					+ "Zero Hour Remastered signing key). Download every ZeroHourRemastered-...part....zip file from " + ReleasesPage
					+ " into the same folder as " + Package.SetupExeName + ", then start the setup again.";
			return null;
		}

		/// <summary>https:// anywhere, or plain http:// to this PC only (tests).</summary>
		public static bool AllowedAddress(string url)
		{
			Uri u;
			if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
			if (u.Scheme == Uri.UriSchemeHttps) return true;
			return u.Scheme == Uri.UriSchemeHttp && u.IsLoopback;
		}

		// ---- the list ----

		/// <summary>Downloads the newest release's list and checks it. Throws with a plain reason.</summary>
		public static SetupManifest Fetch()
		{
			string why = NotSetUp();
			if (why != null) throw new InvalidOperationException(why);
			Uri u = new Uri(ManifestUrl);
			return Verify(FetchSmall(u), u);
		}

		public static SetupManifest Verify(byte[] signed, Uri source)
		{
			int nl = Array.IndexOf(signed, (byte)'\n');
			string first = nl < 0 ? "" : Encoding.ASCII.GetString(signed, 0, nl).TrimEnd('\r');
			if (!first.StartsWith(SignatureTag, StringComparison.Ordinal))
				throw new InvalidDataException("the download list on GitHub has no signature, so it was refused (nothing was downloaded)");
			byte[] sig;
			try { sig = Convert.FromBase64String(first.Substring(SignatureTag.Length).Trim()); }
			catch (FormatException) { throw new InvalidDataException("the download list's signature is damaged, so it was refused (nothing was downloaded)"); }
			byte[] body = new byte[signed.Length - nl - 1];
			Buffer.BlockCopy(signed, nl + 1, body, 0, body.Length);
			if (!SignatureValid(body, sig, TrustedKey))
				throw new InvalidDataException("the download list is not signed by the Zero Hour Remastered key (it may have been tampered with), so it was refused. Nothing was downloaded.");
			return Parse(Encoding.UTF8.GetString(body), source);
		}

		/// <summary>The same check as the launcher's update list (Updater.SignatureValid).</summary>
		public static bool SignatureValid(byte[] data, byte[] signature, string publicKeyXml)
		{
			if (string.IsNullOrEmpty(publicKeyXml)) return false;
			try
			{
				RSAParameters p = new RSAParameters();
				p.Modulus = Convert.FromBase64String(XmlField(publicKeyXml, "Modulus"));
				p.Exponent = Convert.FromBase64String(XmlField(publicKeyXml, "Exponent"));
				if (p.Modulus.Length < 256) return false;   // at least 2048 bits
				using (RSACng rsa = new RSACng())
				{
					rsa.ImportParameters(p);
					return rsa.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
				}
			}
			catch (Exception) { return false; }
		}

		private static string XmlField(string xml, string name)
		{
			Match m = Regex.Match(xml, "<" + name + ">([^<]*)</" + name + ">");
			if (!m.Success) throw new FormatException("no " + name);
			return m.Groups[1].Value.Trim();
		}

		public static SetupManifest Parse(string json, Uri source)
		{
			Dictionary<string, object> d;
			try { d = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>; }
			catch (Exception) { d = null; }
			if (d == null) throw new InvalidDataException("the download list is not readable");
			SetupManifest m = new SetupManifest();
			m.Format = (int)Num(d, "format");
			if (Str(d, "product") != "ZeroHourRemastered") throw new InvalidDataException("the download list is not for Zero Hour Remastered");
			if (Str(d, "kind") != Kind) throw new InvalidDataException("the download list is not a setup list");
			if (m.Format < 1 || m.Format > ManifestFormat)
				throw new InvalidDataException("the download list has format " + m.Format + " (this setup reads format " + ManifestFormat + "): download the newest setup from " + ReleasesPage);
			m.Version = Str(d, "version");
			m.PackageVersion = Str(d, "packageVersion");
			if (m.PackageVersion.Length == 0) m.PackageVersion = m.Version;
			if (!VersionText.IsMatch(m.Version) || !VersionText.IsMatch(m.PackageVersion)) throw new InvalidDataException("the download list has no valid version");
			m.PackageBytes = Num(d, "packageBytes");
			m.Published = Str(d, "published");
			m.Notes = Str(d, "notes");
			object[] parts = d.ContainsKey("parts") ? d["parts"] as object[] : null;
			if (parts == null || parts.Length == 0 || parts.Length > 64) throw new InvalidDataException("the download list names no files");
			HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			string baseName = null;
			foreach (object o in parts)
			{
				Dictionary<string, object> e = o as Dictionary<string, object>;
				if (e == null) throw new InvalidDataException("the download list has a bad entry");
				SetupPart p = new SetupPart { Name = Str(e, "name"), Size = Num(e, "size"), Sha256 = Str(e, "sha256").ToLowerInvariant() };
				Match nm = PartName.Match(p.Name);
				if (!nm.Success || p.Name.EndsWith("-source.zip", StringComparison.OrdinalIgnoreCase))
					throw new InvalidDataException("the download list names a file the setup does not take (" + p.Name + ")");
				if (baseName == null) baseName = nm.Groups[1].Value;
				else if (!string.Equals(baseName, nm.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("the download list mixes two packages");
				if ((parts.Length > 1) != nm.Groups[2].Success) throw new InvalidDataException("the download list's file names do not fit together");
				if (!seen.Add(p.Name)) throw new InvalidDataException("the download list names " + p.Name + " twice");
				if (p.Size <= 0 || p.Size > MaxPartBytes || !Regex.IsMatch(p.Sha256, "^[0-9a-f]{64}$"))
					throw new InvalidDataException("the download list has a bad size or SHA-256 for " + p.Name);
				Uri abs;
				string url = Str(e, "url");
				if (url.Length == 0 || !Uri.TryCreate(source, url, out abs) || !AllowedAddress(abs.AbsoluteUri))
					throw new InvalidDataException("the download list has a bad address for " + p.Name);
				p.Url = abs.AbsoluteUri;
				m.Parts.Add(p);
			}
			m.Parts.Sort(delegate (SetupPart a, SetupPart b) { return PartNumber(a.Name).CompareTo(PartNumber(b.Name)); });
			return m;
		}

		private static int PartNumber(string name)
		{
			Match m = Regex.Match(name, @"\.part([0-9]+)\.zip$", RegexOptions.IgnoreCase);
			return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
		}

		private static string Str(Dictionary<string, object> d, string key)
		{
			object o;
			return d.TryGetValue(key, out o) && o != null ? Convert.ToString(o, CultureInfo.InvariantCulture) : "";
		}

		private static long Num(Dictionary<string, object> d, string key)
		{
			object o;
			if (!d.TryGetValue(key, out o) || o == null) return -1;
			try { return Convert.ToInt64(o, CultureInfo.InvariantCulture); } catch (Exception) { return -1; }
		}

		// ---- the internet ----

		internal static HttpWebRequest Request(Uri u, int timeoutMs)
		{
			// .NET Framework 4.x may still default to TLS 1.0 on older Windows: GitHub needs TLS 1.2
			ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
			HttpWebRequest req = (HttpWebRequest)WebRequest.Create(u);
			req.UserAgent = "ZeroHourRemasteredSetup/" + typeof(WebSetup).Assembly.GetName().Version;
			req.Timeout = timeoutMs;
			req.ReadWriteTimeout = 60000;
			req.AllowAutoRedirect = true;   // GitHub sends release files from another address (a redirect); Range is kept
			req.MaximumAutomaticRedirections = 10;
			req.KeepAlive = true;
			try { req.Proxy = WebRequest.DefaultWebProxy; if (req.Proxy != null) req.Proxy.Credentials = CredentialCache.DefaultCredentials; } catch (Exception) { }
			return req;
		}

		private static byte[] FetchSmall(Uri u)
		{
			if (!AllowedAddress(u.AbsoluteUri)) throw new InvalidOperationException("only https:// addresses are used");
			Exception last = null;
			for (int attempt = 1; attempt <= 3; ++attempt)
			{
				try
				{
					HttpWebRequest req = Request(u, 20000);
					using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
					using (Stream s = resp.GetResponseStream())
					using (MemoryStream ms = new MemoryStream())
					{
						byte[] buf = new byte[16384];
						int n;
						while ((n = s.Read(buf, 0, buf.Length)) > 0)
						{
							ms.Write(buf, 0, n);
							if (ms.Length > MaxManifestBytes) throw new InvalidDataException("the download list is larger than expected, so it was refused");
						}
						return ms.ToArray();
					}
				}
				catch (InvalidDataException) { throw; }
				catch (WebException e)
				{
					last = e;
					HttpWebResponse r = e.Response as HttpWebResponse;
					if (r != null && (int)r.StatusCode == 404) throw;   // no release yet: trying again will not help
				}
				if (attempt < 3) Thread.Sleep(RetryDelayMs);
			}
			throw last;
		}

		/// <summary>An error in plain words (no internet, GitHub down, disk full ...).</summary>
		public static string Plain(Exception e)
		{
			WebException we = e as WebException;
			if (we != null)
			{
				HttpWebResponse r = we.Response as HttpWebResponse;
				if (r != null)
				{
					int code = (int)r.StatusCode;
					if (code == 404) return "The download was not found on GitHub (error 404): the release may not be published yet, or was changed. Try again later, or download it by hand from " + ReleasesPage + ".";
					if (code == 403 || code == 429) return "GitHub refused the download for now (error " + code + ", often: too many downloads from this internet connection). Wait an hour and try again.";
					if (code >= 500) return "GitHub is having problems right now (error " + code + "). Try again in a few minutes.";
					return "GitHub answered with error " + code + ". Try again later, or download it by hand from " + ReleasesPage + ".";
				}
				switch (we.Status)
				{
					case WebExceptionStatus.NameResolutionFailure:
					case WebExceptionStatus.ProxyNameResolutionFailure:
					case WebExceptionStatus.ConnectFailure:
						return "Could not reach GitHub (github.com). Check that this PC is connected to the internet, then try again.";
					case WebExceptionStatus.TrustFailure:
					case WebExceptionStatus.SecureChannelFailure:
						return "A secure connection to GitHub could not be made. Check that this PC's date and time are right; an antivirus or a company network may be blocking it.";
					case WebExceptionStatus.Timeout:
					case WebExceptionStatus.ReceiveFailure:
					case WebExceptionStatus.ConnectionClosed:
					case WebExceptionStatus.KeepAliveFailure:
					case WebExceptionStatus.SendFailure:
						return "The connection to GitHub dropped or is too slow. Check your internet connection and try again: the download continues where it stopped.";
				}
				return "The download failed (" + we.Message + "). Check your internet connection and try again: the download continues where it stopped.";
			}
			if (DiskFull(e)) return "The disk is full. Free some space (or choose a folder on another drive) and try again: the download continues where it stopped.";
			if (e is UnauthorizedAccessException) return "The setup may not write there (" + e.Message + "). Choose another folder.";
			return e.Message;
		}

		public static bool DiskFull(Exception e)
		{
			for (Exception x = e; x != null; x = x.InnerException)
			{
				int h = x.HResult & 0xFFFF;
				if (x is IOException && (h == 0x70 || h == 0x27)) return true;   // ERROR_DISK_FULL, ERROR_HANDLE_DISK_FULL
			}
			return false;
		}

		// ---- the download folder ----

		public static string DownloadFolder(string target) { return Path.Combine(Path.GetFullPath(target.Trim()).TrimEnd('\\'), DownloadFolderName); }

		/// <summary>Bytes of this list already on disk (finished parts of the right size and partial downloads).</summary>
		public static long AlreadyHave(SetupManifest m, string folder)
		{
			long n = 0;
			foreach (SetupPart p in m.Parts)
			{
				FileInfo f = new FileInfo(Path.Combine(folder, p.Name)), part = new FileInfo(Path.Combine(folder, p.Name + ".partial"));
				if (f.Exists && f.Length == p.Size) n += p.Size;
				else if (part.Exists && part.Length <= p.Size) n += part.Length;
			}
			return n;
		}

		/// <summary>Bytes still needed on the install drive: the rest of the download + the install (Installer.NeededBytes with the
		/// package's unpacked size from the list).</summary>
		public static long NeededBytes(SetupManifest m, string target, GameSource source)
		{
			string full = Path.GetFullPath(target.Trim());
			long install = Installer.NeededBytes(new InstallOptions { Target = full, Source = source, Package = null });
			long pkg = m.PackageBytes > 0 ? m.PackageBytes : m.DownloadBytes * 2;   // unknown: the parts compress to about 45%
			return install + pkg + Math.Max(0, m.DownloadBytes - AlreadyHave(m, DownloadFolder(full)));
		}

		/// <summary>Null when the drive has room for the download and the install; else why not.</summary>
		public static string SpaceRefusal(SetupManifest m, string target, GameSource source)
		{
			long need = NeededBytes(m, target, source), free = TargetCheck.FreeBytes(target);
			if (free < 0 || free >= need) return null;
			return "Not enough free space on " + Path.GetPathRoot(Path.GetFullPath(target.Trim())) + ": " + Installer.Gb(need) + " needed (download "
				+ Installer.Gb(m.DownloadBytes) + " + install), " + Installer.Gb(free) + " free. Free some space or choose a folder on another drive.";
		}

		/// <summary>Deletes the download folder (after a successful install). Returns null or why not.</summary>
		public static string DeleteDownload(string folder)
		{
			if (!Directory.Exists(folder)) return null;
			if (!string.Equals(Path.GetFileName(folder.TrimEnd('\\')), DownloadFolderName, StringComparison.OrdinalIgnoreCase)) return "refused: not the download folder";
			try { Directory.Delete(folder, true); return null; }
			catch (Exception e) { return e.Message; }
		}

		/// <summary>"1.0.10" vs "1.0.9" part by part as numbers, like the launcher (Updater.CompareVersions).</summary>
		public static int CompareVersions(string a, string b)
		{
			string[] x = (a ?? "0").Split('.', '-'), y = (b ?? "0").Split('.', '-');
			for (int i = 0; i < Math.Max(x.Length, y.Length); ++i)
			{
				long p = 0, q = 0;
				if (i < x.Length) long.TryParse(x[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out p);
				if (i < y.Length) long.TryParse(y[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out q);
				if (p != q) return p < q ? -1 : 1;
			}
			return 0;
		}

		public static string SpeedText(double bytesPerSecond)
		{
			if (bytesPerSecond <= 0) return "";
			double mb = bytesPerSecond / (1024 * 1024);
			return mb >= 10 ? mb.ToString("0", CultureInfo.InvariantCulture) + " MB/s" : mb.ToString("0.0", CultureInfo.InvariantCulture) + " MB/s";
		}

		public static string TimeLeftText(long left, double bytesPerSecond)
		{
			if (bytesPerSecond <= 1 || left <= 0) return "";
			double s = left / bytesPerSecond;
			if (s < 60) return "less than a minute left";
			if (s < 3600) return "about " + Math.Ceiling(s / 60) + " min left";
			int h = (int)(s / 3600), min = (int)Math.Ceiling((s - h * 3600) / 60);
			if (min == 60) { ++h; min = 0; }
			return "about " + h + " h " + min + " min left";
		}

		public static string MbText(long bytes)
		{
			double gb = bytes / (1024.0 * 1024 * 1024);
			if (gb >= 1) return gb.ToString("0.00", CultureInfo.InvariantCulture) + " GB";
			return (bytes / (1024.0 * 1024)).ToString("0", CultureInfo.InvariantCulture) + " MB";
		}

		public static string ProgressText(long done, long total, double bps)
		{
			string s = "Downloading the game files: " + MbText(done) + " of " + MbText(total);
			string sp = SpeedText(bps), t = TimeLeftText(total - done, bps);
			if (sp.Length > 0) s += "  -  " + sp;
			if (t.Length > 0) s += "  -  " + t;
			return s;
		}
	}

	/// <summary>Downloads the parts of a list into a folder: resume, retries, SHA-256 check, a damaged part again.</summary>
	public sealed class Downloader
	{
		public DownloadProgress Progress;
		public Action<string> Log;
		public volatile bool Cancel;
		public int Retries, Redownloads, Resumed;
		public long Fetched;
		/// <summary>The first part's full path once everything is downloaded and checked.</summary>
		public string FirstPart;

		private long done, total;
		private readonly Queue<KeyValuePair<DateTime, long>> samples = new Queue<KeyValuePair<DateTime, long>>();
		private DateTime lastReport = DateTime.MinValue;

		private void Say(string s) { if (Log != null) Log(s); }

		private double Speed()
		{
			DateTime now = DateTime.UtcNow;
			samples.Enqueue(new KeyValuePair<DateTime, long>(now, done));
			while (samples.Count > 2 && (now - samples.Peek().Key).TotalSeconds > 8) samples.Dequeue();
			KeyValuePair<DateTime, long> first = samples.Peek();
			double dt = (now - first.Key).TotalSeconds;
			return dt > 0.5 ? (done - first.Value) / dt : 0;
		}

		private void Report(string what, bool force)
		{
			if (Progress == null) return;
			if (!force && (DateTime.UtcNow - lastReport).TotalMilliseconds < 250) return;
			lastReport = DateTime.UtcNow;
			Progress(done, total, Speed(), what);
		}

		/// <summary>Null when every part is on disk and checked; else what went wrong (plain words). Run again to continue.</summary>
		public string Run(SetupManifest m, string folder)
		{
			try
			{
				Directory.CreateDirectory(folder);
				// files of another version (an older list) are not needed any more
				HashSet<string> mine = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				foreach (SetupPart p in m.Parts) { mine.Add(p.Name); mine.Add(p.Name + ".partial"); mine.Add(p.Name + ".ok"); }
				foreach (string f in Directory.GetFiles(folder))
					if (!mine.Contains(Path.GetFileName(f))) { try { File.Delete(f); Say("removed an old download: " + Path.GetFileName(f)); } catch (Exception) { } }
				total = m.DownloadBytes;
				done = WebSetup.AlreadyHave(m, folder);
				if (done > 0) Say("already downloaded: " + WebSetup.MbText(done) + " of " + WebSetup.MbText(total) + " (continuing)");
				int i = 0;
				foreach (SetupPart p in m.Parts)
				{
					++i;
					string err = One(p, folder, "part " + i + " of " + m.Parts.Count);
					if (err != null) return err;
				}
				FirstPart = Path.Combine(folder, m.Parts[0].Name);
				Report(null, true);
				return null;
			}
			catch (Exception e) { return WebSetup.Plain(e); }
		}

		private string One(SetupPart p, string folder, string label)
		{
			string final = Path.Combine(folder, p.Name), partial = final + ".partial", ok = final + ".ok";
			if (File.Exists(final))
			{
				FileInfo fi = new FileInfo(final);
				string mark = p.Sha256 + " " + p.Size + " " + fi.LastWriteTimeUtc.Ticks;
				if (fi.Length == p.Size && File.Exists(ok) && File.ReadAllText(ok).Trim() == mark) { Say(p.Name + ": already downloaded and checked"); return null; }
				if (fi.Length == p.Size)
				{
					Report("Checking " + label, true);
					if (ZeroHourFiles.Sha256OfFile(final) == p.Sha256) { File.WriteAllText(ok, mark); Say(p.Name + ": already downloaded, checked"); return null; }
				}
				Say(p.Name + ": the file on disk is not right: downloading it again");
				done -= Math.Min(fi.Length, p.Size);
				File.Delete(final);
				if (File.Exists(ok)) File.Delete(ok);
			}
			int failures = 0, damaged = 0;
			while (true)
			{
				if (Cancel) return "Stopped. Start the setup again to continue: what was downloaded is kept.";
				long before = File.Exists(partial) ? new FileInfo(partial).Length : 0;
				try
				{
					Fetch(p, partial, label);
				}
				catch (Exception e)
				{
					if (Cancel || e is OperationCanceledException) return "Stopped. Start the setup again to continue: what was downloaded is kept.";
					if (WebSetup.DiskFull(e) || e is UnauthorizedAccessException) return WebSetup.Plain(e);
					long after = File.Exists(partial) ? new FileInfo(partial).Length : 0;
					if (after > before) failures = 0;   // it was moving: keep going
					++failures;
					HttpWebResponse r = e is WebException ? ((WebException)e).Response as HttpWebResponse : null;
					int code = r != null ? (int)r.StatusCode : 0;
					bool hopeless = code == 404 || code == 410 || code == 401;
					if (failures >= WebSetup.Attempts || (hopeless && failures >= 2))
					{
						Say(p.Name + ": giving up after " + failures + " tries: " + e.Message);
						return WebSetup.Plain(e);
					}
					++Retries;
					Say(p.Name + ": " + e.Message + " - trying again (" + failures + ")");
					for (int w = 0; w < Math.Min(failures, 5) * WebSetup.RetryDelayMs / 100; ++w)
					{
						if (Cancel) return "Stopped. Start the setup again to continue: what was downloaded is kept.";
						Thread.Sleep(100);
					}
					continue;
				}
				Report("Checking " + label, true);
				string sha = ZeroHourFiles.Sha256OfFile(partial);
				if (sha != p.Sha256)
				{
					++damaged;
					++Redownloads;
					done -= p.Size;
					File.Delete(partial);
					Say(p.Name + ": arrived damaged (SHA-256 " + sha.Substring(0, 12) + "..., expected " + p.Sha256.Substring(0, 12) + "...): downloading this part again");
					if (damaged >= 3)
						return p.Name + " arrived damaged " + damaged + " times. Something between this PC and GitHub changes the download (an antivirus, proxy or a bad network card?). Try again later or from another network.";
					continue;
				}
				File.Move(partial, final);
				File.WriteAllText(ok, p.Sha256 + " " + p.Size + " " + new FileInfo(final).LastWriteTimeUtc.Ticks);
				Say(p.Name + ": downloaded and checked (" + WebSetup.MbText(p.Size) + ")");
				return null;
			}
		}

		/// <summary>Fetches the part into 'partial', continuing after the bytes already there.</summary>
		private void Fetch(SetupPart p, string partial, string label)
		{
			long have = File.Exists(partial) ? new FileInfo(partial).Length : 0;
			if (have > p.Size) { File.Delete(partial); have = 0; }   // AlreadyHave did not count it
			if (have == p.Size) return;
			Uri u = new Uri(p.Url);
			if (!WebSetup.AllowedAddress(u.AbsoluteUri)) throw new InvalidDataException("address refused: " + u.Scheme);
			HttpWebRequest req = WebSetup.Request(u, 30000);
			if (have > 0) req.AddRange(have);
			HttpWebResponse resp;
			try { resp = (HttpWebResponse)req.GetResponse(); }
			catch (WebException e)
			{
				HttpWebResponse r = e.Response as HttpWebResponse;
				if (r != null && (int)r.StatusCode == 416) { r.Close(); done -= have; File.Delete(partial); }   // does not fit the file on the server: start again
				throw;
			}
			using (resp)
			using (Stream s = resp.GetResponseStream())
			{
				bool resume = have > 0 && resp.StatusCode == HttpStatusCode.PartialContent;
				if (resume)
				{
					// "bytes <start>-<end>/<total>": the server must continue exactly where the file stops
					Match cr = Regex.Match(resp.Headers["Content-Range"] ?? "", @"bytes\s+([0-9]+)-");
					if (!cr.Success || long.Parse(cr.Groups[1].Value, CultureInfo.InvariantCulture) != have) resume = false;
				}
				if (have > 0)
				{
					if (resume) { ++Resumed; Say(p.Name + ": continuing at " + WebSetup.MbText(have)); }
					else { done -= have; have = 0; Say(p.Name + ": the server cannot continue a download: starting this part again"); }
				}
				using (FileStream fs = new FileStream(partial, resume ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16))
				{
					byte[] buf = new byte[1 << 16];
					int n;
					while ((n = s.Read(buf, 0, buf.Length)) > 0)
					{
						if (Cancel) throw new OperationCanceledException();
						if (have + n > p.Size) throw new IOException("the server sent more than " + p.Size + " bytes for " + p.Name);
						fs.Write(buf, 0, n);
						have += n;
						done += n;
						Fetched += n;
						Report("Downloading " + label, false);
					}
					fs.Flush(true);
				}
			}
			if (have != p.Size) throw new WebException("the connection ended early (" + WebSetup.MbText(have) + " of " + WebSetup.MbText(p.Size) + ")", WebExceptionStatus.ConnectionClosed);
		}
	}
}
