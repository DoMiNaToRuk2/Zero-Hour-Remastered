// Zero Hour Remastered setup: the window (welcome -> your Zero Hour -> install folder -> installing -> finished).
// Made for people who never installed a mod: everything is already chosen, one orange button goes on, and each page says
// in plain words that their own game and Generals Online are safe. The technical details are behind "Advanced".
// The look and the drawn controls are in Look.cs.
// Web mode (no package next to the setup): the welcome page looks up the newest release on GitHub, the install page
// first downloads the zip parts into <install folder>\ZHR_Download (WebSetup.cs), then installs from them.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace ZeroHourRemastered.Setup
{
	public sealed class SetupForm : Form
	{
		private const int W = 760, H = 590, PageW = 712, PageH = 412;
		private const string AskFolder = "Choose your Zero Hour folder (the one with the game's own files in it, such as INIZH.big)";

		private readonly Panel[] pages = new Panel[5];
		private int page;
		private readonly Label title = new Label(), step = new Label(), sub = new Label();
		private readonly Button back = new Button(), next = new Button(), cancel = new Button();
		private readonly ToolTip tips = new ToolTip();

		// page 0
		private readonly Label welcome = new Label(), packageLine = new Label();
		private readonly Button retryWeb = new Button();
		// page 1
		private readonly Panel cards = new Panel(), advanced = new Panel();
		private readonly TickBox safe = SafeBox(), safe0 = SafeBox();
		private readonly Label note = new Label();
		private readonly Button notHere = new Button(), advancedButton = new Button();
		private readonly Button rescan = new Button(), browseGenerals = new Button(), browseCp = new Button();
		private readonly TextBox check = new TextBox();
		private readonly Label howToFind = new Label();
		private readonly Button showFolder = new Button();
		private bool advancedOpen, advancedAuto, scanning, scanned;
		private int checkRun, pageAt;
		private string packageFolder;   // where the downloaded parts of 'package' lie
		// page 2
		private readonly TextBox targetBox = new TextBox();
		private readonly Label targetInfo = new Label(), targetProblem = new Label();
		private readonly Button browseTarget = new Button();
		private readonly CheckBox desktop = new CheckBox(), startMenu = new CheckBox(), deleteDownload = new CheckBox();
		// page 3
		private readonly Bar bar = new Bar();
		private readonly Label nowCopying = new Label(), waitText = new Label();
		private readonly Button details = new Button();
		private readonly TextBox log = new TextBox();
		// page 4
		private readonly Label finished = new Label(), finishedSmall = new Label();
		private readonly TextBox failure = new TextBox();
		private readonly LinkLabel help = new LinkLabel();
		/// <summary>Where players get help (the owner's choice, 2026-12-23).</summary>
		private const string HelpUrl = "https://commandcenter.uk/f/support", HelpShown = "commandcenter.uk/f/support";

		private Package package;
		private string packageError;
		private GameSource source;
		private string chosenGenerals, chosenCp;
		private readonly List<string> scannedGenerals = new List<string>();
		private Installer installer;
		private Downloader downloader;
		private bool webMode;
		private SetupManifest manifest;
		private Thread worker;
		private bool installOk, rendering;

		public SetupForm(Package pkg) : this(pkg, false) { }

		private SetupForm(Package pkg, bool forPictures)
		{
			rendering = forPictures;
			Text = "Zero Hour Remastered setup";
			Ui.Measure(W, H);
			AutoScaleMode = AutoScaleMode.None;   // Look.cs scales everything, fonts too
			Font = Ui.Font(14, false);
			ClientSize = new Size(Ui.S(W), Ui.S(H));
			FormBorderStyle = FormBorderStyle.FixedDialog;
			MaximizeBox = false;
			StartPosition = FormStartPosition.CenterScreen;
			BackColor = Ui.Back;
			ForeColor = Ui.Text;
			try { Icon = Icon.ExtractAssociatedIcon(Program.SelfPath); } catch (Exception) { }

			Text1(title, 21, 16, 600, 40, 27, true, Ui.Text, this);
			Text1(step, 624, 26, 112, 24, 14, false, Ui.Dim, this);
			step.TextAlign = ContentAlignment.TopRight;
			Text1(sub, 24, 58, 712, 26, 16, false, Ui.Text, this);
			for (int i = 0; i < pages.Length; ++i)
			{
				pages[i] = new Panel();
				Ui.Put(pages[i], 24, 98, PageW, PageH);
				pages[i].Visible = false;
				Controls.Add(pages[i]);
			}
			Btn(back, "Back", 24, 532, 100, delegate { Go(page == 4 ? 2 : page - 1); }, this);
			Btn(cancel, "Cancel", 456, 532, 100, delegate { Close(); }, this);
			Btn(next, "Next", 568, 532, 168, delegate { Next(); }, this);
			next.Font = Ui.Font(17, true);
			next.FlatAppearance.BorderSize = 0;
			next.EnabledChanged += delegate { ColourNext(); };
			next.Paint += delegate (object o, PaintEventArgs e)
			{
				if (next.Enabled) return;   // Windows draws a switched-off button's text nearly black here
				Ui.Frame(e.Graphics, next.ClientRectangle, Ui.Box, Ui.Line, 1);
				Ui.DrawText(e.Graphics, next.Text, next.Font, next.ClientRectangle, Ui.Line, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
			};
			AcceptButton = next;
			next.TabIndex = 0; pages[1].TabIndex = 1; pages[2].TabIndex = 2; back.TabIndex = 3; cancel.TabIndex = 4;

			// ---- page 0: welcome ----
			Text1(welcome, 0, 0, PageW, 90, 15, false, Ui.Text, pages[0]);
			Ui.Put(safe0, 0, 98, PageW, TickBox.HeightFor(3));
			Text1(packageLine, 0, 246, PageW, 104, 14, false, Ui.Dim, pages[0]);
			Btn(retryWeb, "Try again", 0, 352, 140, delegate { StartManifest(); }, pages[0]);
			retryWeb.Visible = false;
			pages[0].Controls.Add(safe0);

			// ---- page 1: your Zero Hour ----
			Ui.Put(cards, 0, 0, PageW, 188);
			cards.AutoScroll = true;
			Ui.DarkScroll(cards);
			Link(notHere, "My game isn't in this list", 0, 194, 240, ContentAlignment.MiddleLeft, delegate { BrowseSource(); }, pages[1]);
			Link(advancedButton, "Advanced", 532, 194, 180, ContentAlignment.MiddleRight, delegate { advancedAuto = false; ShowAdvanced(!advancedOpen); }, pages[1]);
			Ui.Put(safe, 0, 230, PageW, TickBox.HeightFor(3));
			Text1(note, 0, 366, PageW, 46, 13.5f, false, Ui.Dim, pages[1]);
			Ui.Put(advanced, 0, 230, PageW, 182);
			Btn(rescan, "Search again", 0, 0, 150, delegate { StartScan(); }, advanced);
			Btn(browseGenerals, "Generals folder...", 160, 0, 170, delegate { BrowseGenerals(); }, advanced);
			Btn(browseCp, "Community Patch...", 340, 0, 180, delegate { BrowseCp(); }, advanced);
			Ui.Put(check, 0, 40, PageW, 142);
			Box(check);
			advanced.Controls.Add(check);
			advanced.Visible = false;
			Text1(howToFind, 0, 0, PageW, 130, 14.5f, false, Ui.Text, pages[1]);
			howToFind.Text = "Steam:  open your Library, right-click Zero Hour, then Manage > Browse local files. That window is the folder.\n\n"
				+ "EA app:  click the ... on the game, then View properties. The folder is shown there.\n\nThen click the button and choose that same folder. We only copy from it.";
			Btn(showFolder, "Show us the folder...", 0, 140, 220, delegate { BrowseSource(); }, pages[1]);
			showFolder.Height = Ui.S(38);
			showFolder.Font = Ui.Font(15, true);
			showFolder.BackColor = Ui.Accent; showFolder.ForeColor = Ui.Ink; showFolder.FlatAppearance.BorderSize = 0; showFolder.FlatAppearance.MouseOverBackColor = Ui.AccentHot;
			howToFind.Visible = showFolder.Visible = false;
			pages[1].Controls.AddRange(new Control[] { cards, safe, advanced });

			// ---- page 2: install folder ----
			Label l2 = new Label();
			Text1(l2, 0, 0, PageW, 24, 15, true, Ui.Text, pages[2]);
			l2.Text = "Your new, separate copy goes here:";
			Ui.Put(targetBox, 0, 30, 560, 28);
			targetBox.Font = Ui.Font(15, false);
			targetBox.BackColor = Ui.Box; targetBox.ForeColor = Ui.Text; targetBox.BorderStyle = BorderStyle.FixedSingle;
			targetBox.AccessibleName = "Install folder";
			pages[2].Controls.Add(targetBox);
			targetBox.TextChanged += delegate { UpdateTarget(); };
			Btn(browseTarget, "Change...", 572, 28, 140, delegate { BrowseTarget(); }, pages[2]);
			Tick(desktop, "Put an icon on my desktop", 78, pages[2]);
			Tick(startMenu, "Add it to the Start menu", 108, pages[2]);
			Tick(deleteDownload, "Delete the downloaded files when it is finished (recommended)", 138, pages[2]);
			deleteDownload.Visible = false;
			Text1(targetProblem, 0, 184, PageW, 96, 15, false, Ui.Bad, pages[2]);
			Text1(targetInfo, 0, 184, PageW, 200, 14.5f, false, Ui.Dim, pages[2]);

			// ---- page 3: installing ----
			Text1(nowCopying, 0, 0, PageW, 26, 16, true, Ui.Text, pages[3]);
			Ui.Put(bar, 0, 34, PageW, 34);
			Text1(waitText, 0, 82, PageW, 50, 14.5f, false, Ui.Dim, pages[3]);
			Link(details, "Show details", 0, 136, 200, ContentAlignment.MiddleLeft, delegate { ShowDetails(!log.Visible); }, pages[3]);
			Ui.Put(log, 0, 172, PageW, 240);
			Box(log);
			log.Visible = false;
			pages[3].Controls.AddRange(new Control[] { bar, log });

			// ---- page 4: finished ----
			Text1(finished, 0, 0, PageW, 200, 16, false, Ui.Text, pages[4]);
			Text1(finishedSmall, 0, 210, PageW, 200, 13.5f, false, Ui.Dim, pages[4]);
			Text1(help, 0, 330, PageW, 28, 15, false, Ui.Text, pages[4]);
			help.Text = "Need help? Post a picture of this window at " + HelpShown;
			help.LinkArea = new LinkArea(help.Text.Length - HelpShown.Length, HelpShown.Length);
			help.LinkColor = help.VisitedLinkColor = Ui.Accent;
			help.ActiveLinkColor = Ui.AccentHot;
			help.LinkClicked += delegate { OpenHelp(); };
			help.Visible = false;
			Ui.Put(failure, 0, 0, PageW, 200);
			Box(failure);
			failure.ForeColor = Ui.Bad;
			failure.Font = Ui.Font(15, false);
			failure.Visible = false;
			pages[4].Controls.Add(failure);

			Activated += delegate { if (page == 2 && !rendering) UpdateTarget(); };   // space may have been freed meanwhile

			package = pkg;
			string here = Path.GetDirectoryName(Program.SelfPath);
			if (package == null && !forPictures)
			{
				if (!Package.LocalExists(here)) webMode = true;
				else
				{
					try { package = Package.Open(null, here); }
					catch (Exception e) { packageError = e.Message; }
				}
			}
			if (webMode)
			{
				packageLine.Text = "Getting the game list, one moment ...";
				if (!forPictures) Load += delegate { StartManifest(); };
			}
			else
			{
				if (package != null) packageLine.Text = LocalLine(package);
				else { packageLine.Text = packageError + "\nThen start this setup again."; packageLine.ForeColor = Ui.Bad; }
			}
			// the setup inside an installed copy repairs / updates that copy
			targetBox.Text = Package.IsInstallFolder(here) ? here : TargetCheck.Default();
			FormClosing += OnClosing;
			SetWelcome();
			Go(0);
		}

		private static TickBox SafeBox()
		{
			return new TickBox("Your own game is safe",
				"We copy what we need into a new folder. Your Zero Hour is not changed or moved.",
				"Generals Online still works exactly as before. Start it the way you always do.",
				"Your mods stay in your old game. They are not copied into the new one.");
		}

		private static void Btn(Button b, string text, int x, int y, int w, EventHandler click, Control parent)
		{
			b.Text = text;
			Ui.Put(b, x, y, w, parent is Form ? 38 : 32);
			b.Font = Ui.Font(parent is Form ? 15 : 14, false);
			b.FlatStyle = FlatStyle.Flat;
			b.BackColor = Ui.Box;
			b.ForeColor = Ui.Text;
			b.FlatAppearance.BorderColor = Ui.Line;
			b.FlatAppearance.MouseOverBackColor = Ui.BoxHot;
			b.UseMnemonic = false;
			b.Click += click;
			parent.Controls.Add(b);
		}

		/// <summary>A button that looks like a link.</summary>
		private static void Link(Button b, string text, int x, int y, int w, ContentAlignment align, EventHandler click, Control parent)
		{
			Btn(b, text, x, y, w, click, parent);
			b.Height = Ui.S(30);
			b.BackColor = Ui.Back;
			b.ForeColor = Ui.Accent;
			b.FlatAppearance.BorderSize = 0;
			b.TextAlign = align;
			b.Padding = Padding.Empty;
			b.Cursor = Cursors.Hand;
		}

		private static void Text1(Label l, int x, int y, int w, int h, float px, bool bold, Color c, Control parent)
		{
			Ui.Put(l, x, y, w, h);
			l.Font = Ui.Font(px, bold);
			l.ForeColor = c;
			l.UseMnemonic = false;
			parent.Controls.Add(l);
		}

		private static void Tick(CheckBox c, string text, int y, Control parent)
		{
			Ui.Put(c, 2, y, PageW - 2, 26);
			c.Text = text;
			c.Font = Ui.Font(15, false);
			c.Checked = true;
			parent.Controls.Add(c);
		}

		private static void Box(TextBox t)
		{
			t.Multiline = true; t.ReadOnly = true; t.ScrollBars = ScrollBars.Vertical; t.WordWrap = true;
			t.BackColor = Ui.Box; t.ForeColor = Ui.Text; t.BorderStyle = BorderStyle.FixedSingle; t.Font = Ui.Font(13, false);
			Ui.DarkScroll(t);
		}

		private void ColourNext()
		{
			next.BackColor = next.Enabled ? Ui.Accent : Ui.Box;
			next.ForeColor = Ui.Ink;
			next.FlatAppearance.MouseOverBackColor = Ui.AccentHot;
		}

		private void Go(int p)
		{
			if (p < 0 || p >= pages.Length) return;
			page = p;
			for (int i = 0; i < pages.Length; ++i) pages[i].Visible = i == p;
			bool failed = p == 4 && !installOk;
			title.Text = new[] { "Install Zero Hour Remastered", "Choose your Zero Hour", "Ready to install", "Installing...", failed ? "The install did not finish" : "All done!" }[p];
			title.ForeColor = failed ? Ui.Bad : p == 4 ? Ui.Good : Ui.Text;
			step.Text = p < 3 ? "Step " + (p + 1) + " of 3" : "";
			back.Visible = p == 1 || p == 2;
			cancel.Text = p == 4 ? "Close" : "Cancel";
			next.Visible = p != 3;
			next.Text = p == 2 ? "Install" : p == 4 ? (installOk ? "Play" : "Try again") : "Next";
			next.Enabled = p == 0 ? package != null || manifest != null : p == 1 ? !scanning && source != null && source.Ok : p == 2 ? TargetOk() : p != 3;
			ColourNext();
			sub.ForeColor = Ui.Text;
			if (p == 0) SayWelcome();
			if (p == 1) { if (!scanned && !scanning && !rendering) StartScan(); else SayFound(); }
			if (p == 2) UpdateTarget();
			if (p == 3) sub.Text = webMode && package == null ? "Downloading and installing the game. This can take a while." : "This takes a few minutes.";
			if (p == 4) sub.Text = failed ? "Your own Zero Hour was not changed." : "Zero Hour Remastered is ready to play.";
			if (!rendering)
			{
				if (next.Enabled && p != 3) next.Select();
				else LeaveCancel();
			}
			pageAt = Environment.TickCount;
		}

		/// <summary>Enter must never press Cancel: when Next is switched off or hidden, Windows moves the focus there.</summary>
		private void LeaveCancel() { if (ActiveControl == cancel) ActiveControl = null; }

		private void Next()
		{
			if (unchecked(Environment.TickCount - pageAt) < 600) return;   // a double click must not skip a page
			if (page == 2) { StartInstall(); return; }
			if (page == 4)
			{
				if (!installOk) { Go(2); return; }
				string launcher = Path.Combine(SafeFull(targetBox.Text), "GameData\\ZeroHourRemasteredLauncher.exe");
				try { Process.Start(new ProcessStartInfo(launcher) { WorkingDirectory = Path.GetDirectoryName(launcher) }); }
				catch (Exception e)
				{
					MessageBox.Show(this, "The launcher could not be started: " + e.Message + "\n\nTry the Zero Hour Remastered icon on your desktop or in the Start menu.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
					return;
				}
				Close();
				return;
			}
			Go(page + 1);
		}

		private void ShowAdvanced(bool open)
		{
			advancedOpen = open;
			advanced.Visible = open;
			safe.Visible = note.Visible = !open;
			advancedButton.Text = open ? "Hide advanced" : "Advanced";
		}

		private void ShowDetails(bool open)
		{
			log.Visible = open;
			details.Text = open ? "Hide details" : "Show details";
		}

		// ---- web mode: the newest release's list ----

		private void SayWelcome()
		{
			if (page != 0) return;
			bool ready = package != null || manifest != null || rendering, bad = !ready && packageLine.ForeColor == Ui.Bad;
			sub.ForeColor = bad ? Ui.Bad : Ui.Text;
			sub.Text = ready ? "The original game with new graphics. Click Next to start." : bad ? "The setup can't start yet. The red text below says why." : "Getting ready, one moment ...";
		}

		private void SetWelcome()
		{
			welcome.Text = "You need:  Zero Hour on this PC (Steam, EA app, Origin, The First Decade or CD)"
				+ (webMode ? ", an internet connection and about 15 GB of free space.\n\nThe game files are 3.7 GB, so how long it takes depends on your internet." : " and about 11 GB of free space.");
		}

		private static string LocalLine(Package p) { return "Ready: version " + p.Version + " (" + Installer.Gb(p.Bytes) + ")."; }

		private static string WebLine(SetupManifest m)
		{
			string s = "Ready: version " + m.PackageVersion + ", " + WebSetup.MbText(m.DownloadBytes) + " to download.";
			if (WebSetup.CompareVersions(m.Version, m.PackageVersion) > 0) s += " The launcher then updates the game to " + m.Version + " by itself.";
			return s;
		}

		private void StartManifest()
		{
			manifest = null;
			retryWeb.Visible = false;
			if (page == 0) next.Enabled = false;
			string notSet = WebSetup.NotSetUp();
			if (notSet != null) { packageLine.Text = notSet; packageLine.ForeColor = Ui.Bad; SayWelcome(); return; }
			packageLine.ForeColor = Ui.Dim;
			packageLine.Text = "Getting the game list, one moment ...";
			Thread t = new Thread(delegate ()
			{
				SetupManifest m = null;
				string err = null;
				try { m = WebSetup.Fetch(); } catch (Exception e) { err = WebSetup.Plain(e); }
				BeginInvoke((MethodInvoker)delegate
				{
					if (m != null) { manifest = m; packageLine.ForeColor = Ui.Dim; packageLine.Text = WebLine(m); }
					else { packageLine.ForeColor = Ui.Bad; packageLine.Text = "The game list could not be loaded.\n" + err; retryWeb.Visible = true; }
					SayWelcome();
					if (page == 0) { next.Enabled = manifest != null; if (next.Enabled) next.Select(); }
				});
			});
			t.IsBackground = true;
			t.Start();
		}

		// ---- source ----

		private static List<string> CpCandidates(string folder, string chosen)
		{
			return SourceCheck.CommunityPatchCandidates(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), folder, chosen);
		}

		/// <summary>Finds every Zero Hour on this PC, checks each one and picks the best.</summary>
		private void StartScan()
		{
			scanning = true;
			source = null;
			int run = ++checkRun;
			ClearCards();
			next.Enabled = false;
			rescan.Enabled = browseGenerals.Enabled = browseCp.Enabled = notHere.Enabled = false;
			SayFound();
			LeaveCancel();
			string gen = chosenGenerals, cp = chosenCp;
			Thread t = new Thread(delegate ()
			{
				List<string> generals = new List<string>();
				List<FoundGame> list;
				try { list = Scanner.Find(ScanRoots.Default(), generals); } catch (Exception) { list = new List<FoundGame>(); }
				Later(delegate { if (run == checkRun && page == 1) sub.Text = list.Count > 1 ? "Found " + list.Count + ". Checking which one is best ..." : "Checking your game ..."; });
				List<GameSource> checkedGames = new List<GameSource>();
				foreach (FoundGame f in list) checkedGames.Add(SafeCheck(f.Folder, gen, generals, cp));
				Later(delegate
				{
					if (run != checkRun) return;
					scannedGenerals.Clear(); scannedGenerals.AddRange(generals);
					scanning = false; scanned = true;
					rescan.Enabled = browseGenerals.Enabled = browseCp.Enabled = notHere.Enabled = true;
					ShowGames(list, checkedGames);
				});
			});
			t.IsBackground = true;
			t.Start();
		}

		private void Later(MethodInvoker what) { try { BeginInvoke(what); } catch (InvalidOperationException) { } }   // the window may be closed already

		private static GameSource SafeCheck(string folder, string gen, List<string> generals, string cp)
		{
			try { return SourceCheck.Check(folder, gen, generals, CpCandidates(folder, cp)); }
			catch (Exception e)
			{
				GameSource g = new GameSource { ZeroHourFolder = folder };
				g.Problems.Add("This folder could not be read: " + e.Message);
				return g;
			}
		}

		private void ClearCards()
		{
			List<Control> old = new List<Control>();
			foreach (Control c in cards.Controls) old.Add(c);
			cards.Controls.Clear();
			foreach (Control c in old) c.Dispose();
		}

		/// <summary>How good a found game is: 0 = original files, more = worse. A folder that calls itself a backup or a mod
		/// comes after the others; one that cannot be used comes last.</summary>
		public static int Rank(GameSource g)
		{
			if (!g.Ok) return 100;
			int n = g.Changed ? 10 : 0;
			string low = (g.ZeroHourFolder ?? "").ToLowerInvariant();
			foreach (string w in new[] { "backup", "back up", "copy", " old", "mod", "test" })
				if (low.Contains(w)) { n += 1; break; }
			return n;
		}

		/// <summary>Shows the found games, the best one first and already chosen.</summary>
		private void ShowGames(List<FoundGame> list, List<GameSource> checkedGames)
		{
			ClearCards();
			List<int> order = new List<int>();
			for (int i = 0; i < list.Count; ++i) order.Add(i);
			order.Sort(delegate (int a, int b) { int c = Rank(checkedGames[a]).CompareTo(Rank(checkedGames[b])); return c != 0 ? c : a.CompareTo(b); });
			foreach (int i in order) AddCard(list[i], checkedGames[i]);
			if (cards.Controls.Count > 0) { ((GameCard)cards.Controls[0]).Best = true; ((GameCard)cards.Controls[0]).Describe(); Choose((GameCard)cards.Controls[0]); }
			else ShowSource(null);
		}

		private GameCard AddCard(FoundGame f, GameSource g)
		{
			GameCard c = new GameCard(f) { Checked2 = g };
			tips.SetToolTip(c, f.Folder);
			c.Click += delegate { Choose(c); };
			c.CheckedChanged += delegate { if (c.Checked) ShowSource(c.Checked2); };
			cards.Controls.Add(c);
			PlaceCards();
			c.Describe();
			return c;
		}

		private void PlaceCards()
		{
			int n = cards.Controls.Count, w = PageW - (n > 3 ? 24 : 0);
			cards.AutoScrollPosition = Point.Empty;
			for (int i = 0; i < n; ++i) Ui.Put(cards.Controls[i], 0, i * 63, w, 58);
		}

		private void Choose(GameCard c)
		{
			c.Checked = true;
			cards.ScrollControlIntoView(c);
			ShowSource(c.Checked2);
		}

		/// <summary>Checks one folder (again), for the one that was browsed to or after a choice in Advanced.</summary>
		private void Recheck(GameCard c)
		{
			int run = ++checkRun;
			string gen = chosenGenerals, cp = chosenCp;
			List<string> generals = new List<string>(scannedGenerals);
			List<GameCard> all = new List<GameCard>();
			all.Add(c);
			foreach (Control o in cards.Controls) if (o != c) all.Add((GameCard)o);   // the choice counts for the others too
			foreach (GameCard k in all) { k.Checked2 = null; k.Describe(); }
			ShowSource(null);
			LeaveCancel();
			Thread t = new Thread(delegate ()
			{
				foreach (GameCard one in all)
				{
					GameCard card = one;
					GameSource g = SafeCheck(card.Game.Folder, gen, generals, cp);
					Later(delegate { if (run != checkRun || card.IsDisposed) return; card.Checked2 = g; card.Describe(); if (card.Checked) ShowSource(g); });
				}
			});
			t.IsBackground = true;
			t.Start();
		}

		private GameCard Chosen()
		{
			foreach (Control c in cards.Controls) if (((GameCard)c).Checked) return (GameCard)c;
			return null;
		}

		private void ShowSource(GameSource g)
		{
			source = g;
			check.Text = g == null ? (Chosen() != null ? "Checking ..." : AskFolder + ".\r\n\r\nSteam: right-click Zero Hour in your library > Manage > Browse local files.\r\nEA app: the game's ... menu > View properties.") : Describe(g);
			check.Select(0, 0);
			SayNote(g);
			if (g != null && !g.Ok) { if (!advancedOpen) { ShowAdvanced(true); advancedAuto = true; } }   // says what is wrong, with the buttons that can fix it
			else if (g != null && advancedAuto) { ShowAdvanced(false); advancedAuto = false; }
			SayFound();
			if (page == 1) next.Enabled = !scanning && g != null && g.Ok;
			if (page == 1 && next.Enabled && !cards.ContainsFocus) next.Select();
		}

		/// <summary>Is there a copy that can be used (original = with the rules the remaster was tested with)?</summary>
		private bool AnyCard(bool original)
		{
			foreach (Control k in cards.Controls)
			{
				GameSource r = ((GameCard)k).Checked2;
				if (r != null && r.Ok && !(original && r.Changed)) return true;
			}
			return false;
		}

		/// <summary>The one line above the list: what to do now.</summary>
		private void SayFound()
		{
			if (page != 1) return;
			int n = cards.Controls.Count;
			sub.ForeColor = Ui.Text;
			if (scanning) sub.Text = "Looking for Zero Hour on this PC ...";
			else if (n == 0) { sub.Text = "We could not find Zero Hour on this PC. Please show us where it is."; sub.ForeColor = Ui.Warn; }
			else if (Chosen() != null && Chosen().Checked2 == null) sub.Text = "Checking this folder ...";
			else if (source != null && !source.Ok) { sub.Text = AnyCard(false) ? "This one can't be used. Please choose one that is not marked in red." : "We found Zero Hour, but something is missing. The box below says what to do."; sub.ForeColor = Ui.Bad; }
			else if (n == 1) sub.Text = "We found your game. Just click Next.";
			else if (Chosen() != null && Chosen().Best) sub.Text = "We found " + n + " and picked the best one for you. Just click Next.";
			else sub.Text = "OK, we will copy the one you chose. Click Next.";
			bool none = n == 0 && !scanning;
			howToFind.Visible = showFolder.Visible = none;
			cards.Visible = !none;
			notHere.Visible = !scanning && !none;
		}

		/// <summary>What the player should know about the chosen game, in plain words. All of it is in Advanced.</summary>
		private void SayNote(GameSource g)
		{
			note.Text = "";
			note.ForeColor = Ui.Dim;
			if (g == null || !g.Ok) return;
			string other = null;
			bool cp = g.CommunityPatch != null;
			foreach (string w in g.Warnings)
				if (w != g.ExtrasWarning && w != g.PatchWarning && w != g.OtherPatchWarning) other = w;
			if (g.ScriptsWarning != null)
			{
				note.ForeColor = Ui.Warn;
				note.Text = "Computer opponents will not work with this copy, because one file is missing. Repair the game in Steam or the EA app first, or choose another copy.";
			}
			else if (g.Changed)
			{
				note.ForeColor = Ui.Warn;
				note.Text = "This copy is a bit different from the one we tested (another language, an older version or a mod), so the game may play a little differently. "
					+ (AnyCard(true) ? "Better choose one with a green tick." : "You can still use it.");
			}
			else if (other != null) { note.ForeColor = Ui.Warn; note.Text = "You can use this copy. A few things may look, sound or play a little differently. Details are in Advanced."; }
			else if (cp) note.Text = "Units will be as strong as in Generals Online. You don't need to do anything.";
			else note.Text = "Units will be as strong as in the original Zero Hour. You don't need to do anything.";
		}

		public static string Describe(GameSource g)
		{
			List<string> s = new List<string>();
			s.Add(g.Ok ? "OK - this Zero Hour can be used." : "This folder cannot be used yet:");
			foreach (string p in g.Problems) s.Add("  PROBLEM: " + p);
			foreach (string w in g.Warnings) s.Add("  NOTE: " + w);   // before the folder details, so they are seen without scrolling
			if (g.ZeroHourFolder != null && g.Problems.Count == 0)
			{
				s.Add("  Zero Hour: " + g.ZeroHourFolder + "  (" + g.Store + ", " + g.Language + ")");
				s.Add("  Generals (base game data): " + (g.GeneralsFolder ?? "not found"));
				s.Add("  Community Patch: " + (g.CommunityPatch ?? "not found"));
				s.Add("  To copy from your game: " + g.Files.Count + " files, " + Installer.Gb(g.Bytes) + " (only read, never changed)");
			}
			foreach (string n in g.Notes) s.Add("  " + n);
			return string.Join("\r\n\r\n", s.ToArray());
		}

		private string PickFolder(string what)
		{
			using (FolderBrowserDialog d = new FolderBrowserDialog())
			{
				d.Description = what;
				d.ShowNewFolderButton = false;
				return d.ShowDialog(this) == DialogResult.OK ? d.SelectedPath : null;
			}
		}

		private void BrowseSource()
		{
			string f = PickFolder(AskFolder);
			if (f == null) return;
			foreach (Control o in cards.Controls)
				if (ZeroHourFiles.Same(((GameCard)o).Game.Folder.TrimEnd('\\'), f.TrimEnd('\\'))) 
				{
					GameCard k = (GameCard)o;
					Choose(k);
					if (k.Checked2 != null && !k.Checked2.Ok) Recheck(k);   // it may have been repaired meanwhile
					return;
				}
			GameCard c = AddCard(new FoundGame { Folder = f, Store = Scanner.StoreOf(f) }, null);
			Choose(c);
			Recheck(c);
		}

		private void BrowseGenerals()
		{
			string f = PickFolder("Choose the folder of Command & Conquer Generals (the base game: it holds INI.big, W3D.big, Textures.big)");
			if (f == null) return;
			string why = ZeroHourFiles.GeneralsRejection(f);
			if (why != null)
			{
				MessageBox.Show(this, "That is not the folder of the first game, Generals: " + why + ".\n\nNothing was changed.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
				return;
			}
			chosenGenerals = f;
			if (Chosen() != null) Recheck(Chosen());
		}

		private void BrowseCp()
		{
			using (OpenFileDialog d = new OpenFileDialog())
			{
				d.Title = "Choose " + ZeroHourFiles.CommunityPatchName + " (Generals Online's Community Patch)";
				d.Filter = "Community Patch|" + ZeroHourFiles.CommunityPatchName + "|All .big files|*.big";
				if (d.ShowDialog(this) != DialogResult.OK) return;
				chosenCp = d.FileName;
			}
			if (Chosen() != null) Recheck(Chosen());
		}

		// ---- target ----

		private bool TargetOk()
		{
			List<string> w = new List<string>();
			return source != null && source.Ok && (package != null || manifest != null) && TargetCheck.Refusal(targetBox.Text, source, w) == null && SpaceOk();
		}

		private bool SpaceOk()
		{
			if (source == null || (package == null && manifest == null)) return false;
			if (package == null) return WebSetup.SpaceRefusal(manifest, SafeFull(targetBox.Text), source) == null;
			long free = TargetCheck.FreeBytes(targetBox.Text);
			InstallOptions o = new InstallOptions { Target = SafeFull(targetBox.Text), Source = source, Package = package };
			return free < 0 || free >= Installer.NeededBytes(o);
		}

		private static string SafeFull(string p) { try { return Path.GetFullPath(p.Trim()); } catch (Exception) { return p; } }

		private void UpdateTarget()
		{
			if (page != 2 && !rendering) return;
			List<string> w = new List<string>();
			string full = SafeFull(targetBox.Text), why = TargetCheck.Refusal(targetBox.Text, source, w);
			long need = 0, free = -1, have = 0;
			if (why == null && source != null && (package != null || manifest != null))
			{
				free = TargetCheck.FreeBytes(full);
				if (package != null) need = Installer.NeededBytes(new InstallOptions { Target = full, Source = source, Package = package });
				else
				{
					need = WebSetup.NeededBytes(manifest, full, source);
					have = WebSetup.AlreadyHave(manifest, WebSetup.DownloadFolder(full));
				}
				if (free >= 0 && free < need)
					why = "There is not enough free space on this drive: it needs " + Installer.Gb(need) + " and has " + Installer.Gb(free) + ". Free some space, or click Change and pick a folder on another drive.";
			}
			List<string> s = new List<string>();
			s.Add("Your own Zero Hour and Generals Online are not touched. You can play both as before.");
			if (need > 0) s.Add("Needs " + Installer.Gb(need) + (package == null ? " while installing" : "") + ". " + (free < 0 ? "" : "You have " + Installer.Gb(free) + " free."));
			if (have > 0) s.Add("Already downloaded: " + WebSetup.MbText(have) + ". It continues from there.");
			foreach (string x in w) s.Add(x);
			s.Add("To remove the game later: Windows Settings > Apps > Zero Hour Remastered.");
			targetProblem.Text = why ?? "";
			targetProblem.Visible = why != null;
			targetInfo.Visible = why == null;
			targetInfo.Text = string.Join("\n\n", s.ToArray());
			deleteDownload.Visible = webMode;
			if (page != 2) return;
			sub.Text = why == null ? "This folder is fine. Just click Install." : "Please choose another folder.";
			sub.ForeColor = why == null ? Ui.Text : Ui.Warn;
			next.Enabled = TargetOk();
		}

		private void BrowseTarget()
		{
			using (FolderBrowserDialog d = new FolderBrowserDialog())
			{
				d.Description = "Choose where to install. A new folder named \"" + TargetCheck.ProductFolder + "\" is made inside the one you pick (unless it is empty).";
				d.ShowNewFolderButton = true;
				if (d.ShowDialog(this) != DialogResult.OK) return;
				string p = d.SelectedPath;
				if (TargetCheck.FolderState(p) == "other" || p.Length <= 3) p = Path.Combine(p, TargetCheck.ProductFolder);
				targetBox.Text = p;
			}
		}

		// ---- install ----

		private void StartInstall()
		{
			if (!TargetOk()) { UpdateTarget(); return; }
			sub.ForeColor = Ui.Text;
			Go(3);
			bar.Value = 0;
			nowCopying.Text = "Starting ...";
			SetWait();
			InstallOptions o = new InstallOptions { Target = SafeFull(targetBox.Text), Source = source, Package = package, StartMenu = startMenu.Checked,
				Desktop = desktop.Checked, Register = true, SetupExe = Program.SelfPath };
			Action<string> say = delegate (string s) { BeginInvoke((MethodInvoker)delegate { log.AppendText(s + "\r\n"); }); };
			bool download = webMode && package == null, deleteAfter = webMode && deleteDownload.Checked;
			string prefix = download ? "Part 2 of 2: " : "";
			installer = new Installer();
			installer.Log = say;
			installer.Progress = delegate (long done, long total, string what)
			{
				BeginInvoke((MethodInvoker)delegate
				{
					if (total > 0) bar.Value = (int)Math.Min(1000, done * 1000 / total);
					if (what != null) nowCopying.Text = prefix + "Installing the game";
				});
			};
			downloader = new Downloader();
			downloader.Log = say;
			downloader.Progress = delegate (long done, long total, double bps, string what)
			{
				BeginInvoke((MethodInvoker)delegate
				{
					if (total > 0) bar.Value = (int)Math.Min(1000, done * 1000 / total);
					nowCopying.Text = DownloadLine(done, total, bps);
				});
			};
			SetupManifest m = manifest;
			worker = new Thread(delegate ()
			{
				string err = null;
				try
				{
					if (download)
					{
						say("Downloading Zero Hour Remastered " + m.PackageVersion + " (" + WebSetup.MbText(m.DownloadBytes) + ") into " + WebSetup.DownloadFolder(o.Target));
						err = WebSetup.SpaceRefusal(m, o.Target, o.Source);
						if (err == null) err = downloader.Run(m, WebSetup.DownloadFolder(o.Target));
						if (err == null)
						{
							package = Package.FromZips(Package.PartsOf(downloader.FirstPart));
							packageFolder = Path.GetDirectoryName(downloader.FirstPart);
							o.Package = package;
						}
					}
					if (err == null) err = installer.Run(o);
					if (err == null && deleteAfter)
					{
						package.Dispose();
						package = null;
						string dl = packageFolder ?? WebSetup.DownloadFolder(o.Target);
						string why = WebSetup.DeleteDownload(dl);
						say(why == null ? "The downloaded files were deleted." : "The downloaded files could not be deleted (" + why + "): delete " + dl + " yourself.");
					}
				}
				catch (Exception e) { err = WebSetup.Plain(e); }
				BeginInvoke((MethodInvoker)delegate { Done(err, o.Target); });
			});
			worker.IsBackground = true;
			worker.Start();
		}

		private static string DownloadLine(long done, long total, double bps)
		{
			return "Part 1 of 2: " + WebSetup.ProgressText(done, total, bps).Replace("the game files: ", "").Replace("  -  ", ",  ");
		}

		private void SetWait()
		{
			waitText.Text = "You can keep using your PC. Leave this window open until it says All done!"
				+ (webMode ? "\nIf your internet drops, run the setup again later: it continues where it stopped." : "");
		}

		private void Done(string err, string target)
		{
			installOk = err == null;
			sub.ForeColor = Ui.Text;
			Go(4);
			finished.Visible = installOk;
			failure.Visible = !installOk;
			help.Visible = !installOk;
			finishedSmall.Height = Ui.S(installOk ? 200 : 112);   // the help line is under it
			if (installOk)
			{
				finished.Text = "Click Play to open the launcher.\n\n"
					+ "The first time, it offers to test your PC. Click Test my PC: it takes about 2 minutes and finds the best settings for you.\n\n"
					+ "To play again later, use " + (desktop.Checked ? "the Zero Hour Remastered icon on your desktop." : startMenu.Checked ? "Zero Hour Remastered in the Start menu."
						: "ZeroHourRemasteredLauncher.exe in the GameData folder.");
				finishedSmall.Text = "Your own Zero Hour was not changed, and Generals Online works as before.\n\nInstalled in: " + target
					+ "\nTo remove it: Windows Settings > Apps > Zero Hour Remastered.";
			}
			else
			{
				failure.Text = err;
				finishedSmall.Text = "Fix the problem, then click Try again (or run this setup again later).\n\n"
					+ (webMode ? "The download continues where it stopped, and files already copied are kept." : "Files already copied are kept.");
			}
		}

		private void OpenHelp()
		{
			try { Process.Start(new ProcessStartInfo(HelpUrl) { UseShellExecute = true }); }
			catch (Exception) { MessageBox.Show(this, "Your web browser could not be opened. Type this address into it:\n\n" + HelpUrl, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
		}

		private void OnClosing(object sender, FormClosingEventArgs e)
		{
			if (worker != null && worker.IsAlive)
			{
				if (MessageBox.Show(this, "Stop the install? Run the setup again later to finish it" + (webMode ? " (the download continues where it stopped)" : "")
					+ ". Your own Zero Hour is not affected.", "Zero Hour Remastered setup", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) { e.Cancel = true; return; }
				installer.Cancel = true;
				if (downloader != null) downloader.Cancel = true;
				worker.Join(10000);
			}
			if (package != null) package.Dispose();
		}

		// ---- testing aid: pictures of the pages, drawn off screen ----

		private static void MakeHandles(Control c)
		{
			IntPtr h = c.Handle;
			foreach (Control child in c.Controls) MakeHandles(child);
		}

		private void Picture(string file)
		{
			MakeHandles(this);   // the form is never shown: child windows exist only once their handles are made
			using (Bitmap bmp = new Bitmap(Width, Height))
			{
				DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
				bmp.Save(file, ImageFormat.Png);
			}
		}

		public static void RenderPages(string folder, GameSource g, string target, SetupManifest web = null, List<GameSource> others = null)
		{
			Directory.CreateDirectory(folder);
			using (SetupForm f = new SetupForm(null, true))
			{
				f.packageLine.Text = "Ready: version 1.0.0 (test picture).";
				f.packageLine.ForeColor = Ui.Dim;
				f.package = null;
				if (web != null) { f.webMode = true; f.manifest = web; f.packageLine.Text = WebLine(web); }
				f.SetWelcome();
				f.scanned = true;
				List<FoundGame> list = new List<FoundGame>();
				List<GameSource> all = new List<GameSource>();
				all.Add(g);
				if (others != null) all.AddRange(others);
				foreach (GameSource o in all) list.Add(new FoundGame { Folder = o.ZeroHourFolder ?? "", Store = o.Store });
				f.ShowGames(list, all);
				f.targetBox.Text = target;
				for (int p = 0; p < 5; ++p)
				{
					f.Go(p);
					if (p == 2) { f.UpdateTarget(); f.next.Enabled = true; }
					if (p == 3)
					{
						f.SetWait();
						f.bar.Value = 420;
						f.nowCopying.Text = web == null ? "Installing the game" : DownloadLine(web.DownloadBytes * 42 / 100, web.DownloadBytes, 12.5 * 1024 * 1024);
					}
					if (p == 4) f.Done(null, target);
					string name = Path.Combine(folder, "setup_page" + (p + 1) + (web != null ? "_web" : ""));
					f.Picture(name + ".png");
					if (p == 1)
					{
						f.ShowAdvanced(!f.advancedOpen); f.Picture(name + "_advanced.png"); f.ShowAdvanced(!f.advancedOpen);
						f.ClearCards(); f.ShowSource(null); f.Picture(name + "_none.png");
						f.ShowGames(list, all);
					}
					if (p == 4) { f.Done("The connection dropped or is too slow. Check your internet connection and try again: the download continues where it stopped.", target); f.Picture(name + "_failed.png"); }
				}
			}
		}
	}
}
