// Zero Hour Remastered setup: the look of the window (colours, sizes, the few drawn controls). Colours follow the launcher.
// Every size is in design pixels (96 dpi) times Ui.Scale, fonts included, so the window grows as a whole at 125% / 150%
// display scaling and no text is cut off.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ZeroHourRemastered.Setup
{
	internal static class Ui
	{
		public static readonly Color Back = Color.FromArgb(24, 27, 31), Box = Color.FromArgb(34, 38, 44), BoxHot = Color.FromArgb(44, 49, 56), Line = Color.FromArgb(70, 76, 86),
			Text = Color.FromArgb(236, 238, 241), Dim = Color.FromArgb(172, 178, 187), Accent = Color.FromArgb(247, 147, 30), AccentHot = Color.FromArgb(255, 179, 0),
			Ink = Color.FromArgb(8, 7, 6), Bad = Color.FromArgb(255, 122, 104), Good = Color.FromArgb(112, 208, 128), Warn = Color.FromArgb(245, 196, 92);

		public static float Scale = 1f;
		/// <summary>Test mode only (--test-scale): draw as if Windows' display scaling were this.</summary>
		public static float TestScale;

		/// <summary>Windows' display scaling, made smaller when a window of this size would not fit on the screen.</summary>
		public static void Measure(int width, int height)
		{
			if (TestScale > 0) { Scale = TestScale; return; }
			float s = 1f;
			try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) s = g.DpiX / 96f; } catch (Exception) { }
			try
			{
				Rectangle a = Screen.PrimaryScreen.WorkingArea;
				s = Math.Min(s, Math.Min((a.Width - 20) / (float)width, (a.Height - 48) / (float)height));
			}
			catch (Exception) { }
			Scale = Math.Max(0.75f, s);
		}

		public static int S(int v) { return (int)Math.Round(v * Scale); }
		public static void Put(Control c, int x, int y, int w, int h) { c.SetBounds(S(x), S(y), S(w), S(h)); }

		private static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
		public static Font Font(float px, bool bold)
		{
			string key = px + (bold ? "b" : "") + Scale;
			Font f;
			if (!fonts.TryGetValue(key, out f)) fonts[key] = f = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", px * Scale, FontStyle.Regular, GraphicsUnit.Pixel);
			return f;
		}

		public static void DrawText(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags more)
		{
			TextRenderer.DrawText(g, s, f, r, c, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | more);
		}

		public static int Width(string s, Font f) { return TextRenderer.MeasureText(s, f, new Size(10000, 100), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width; }

		/// <summary>A drawn tick (no symbol font needed).</summary>
		public static void Tick(Graphics g, int x, int y, int size, Color c)
		{
			SmoothingMode old = g.SmoothingMode;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using (Pen p = new Pen(c, Math.Max(2f, size / 6f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
				g.DrawLines(p, new[] { new PointF(x + size * 0.08f, y + size * 0.55f), new PointF(x + size * 0.38f, y + size * 0.85f), new PointF(x + size * 0.95f, y + size * 0.18f) });
			g.SmoothingMode = old;
		}

		public static void Frame(Graphics g, Rectangle r, Color fill, Color line, int width)
		{
			using (SolidBrush b = new SolidBrush(fill)) g.FillRectangle(b, r);
			using (SolidBrush b = new SolidBrush(line))
			{
				g.FillRectangle(b, r.X, r.Y, r.Width, width); g.FillRectangle(b, r.X, r.Bottom - width, r.Width, width);
				g.FillRectangle(b, r.X, r.Y, width, r.Height); g.FillRectangle(b, r.Right - width, r.Y, width, r.Height);
			}
		}

		[DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr h, string app, string ids);
		/// <summary>Dark scroll bars (Windows 10 1809 and later; anything older keeps the normal ones).</summary>
		public static void DarkScroll(Control c)
		{
			c.HandleCreated += delegate { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch (Exception) { } };
		}
	}

	/// <summary>A box with a heading and lines that start with a green tick.</summary>
	internal sealed class TickBox : Control
	{
		private readonly string head;
		private readonly string[] lines;

		public TickBox(string head, params string[] lines)
		{
			this.head = head; this.lines = lines;
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
			SetStyle(ControlStyles.Selectable, false);
			TabStop = false;
			AccessibleRole = AccessibleRole.StaticText;
			AccessibleName = head + ". " + string.Join(" ", lines);
		}

		public static int HeightFor(int lines) { return 48 + lines * 27; }

		protected override void OnPaint(PaintEventArgs e)
		{
			Ui.Frame(e.Graphics, ClientRectangle, Ui.Box, Ui.Line, 1);
			Ui.DrawText(e.Graphics, head, Ui.Font(16, true), new Rectangle(Ui.S(16), Ui.S(10), Width - Ui.S(32), Ui.S(24)), Ui.Good, TextFormatFlags.EndEllipsis);
			for (int i = 0; i < lines.Length; ++i)
			{
				int y = Ui.S(38 + i * 27);
				Ui.Tick(e.Graphics, Ui.S(18), y + Ui.S(5), Ui.S(14), Ui.Good);
				Ui.DrawText(e.Graphics, lines[i], Ui.Font(14.5f, false), new Rectangle(Ui.S(44), y, Width - Ui.S(54), Ui.S(24)), Ui.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
			}
		}
	}

	/// <summary>One Zero Hour that was found: a big choice with its shop, its folder and what the check said.</summary>
	internal sealed class GameCard : RadioButton
	{
		public readonly FoundGame Game;
		public GameSource Checked2;      // the result of its check
		public bool Best;
		private bool hot;

		public GameCard(FoundGame game)
		{
			Game = game;
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
			AutoSize = UseMnemonic = false;
			Cursor = Cursors.Hand;
			Describe();
		}

		public static string ShopName(string store)
		{
			if (store == "other") return "Zero Hour on this PC";
			if (store == "EA app or CD") return "EA or CD version";
			if (store == "EA app / Origin" || store == "Origin / EA app") return "EA app version";
			return store + " version";
		}

		/// <summary>The shop, plus what tells this copy apart: "...Zero Hour - Backup" is "EA or CD version - Backup".</summary>
		private string Title()
		{
			Match m = Regex.Match(Game.Folder, @"Zero Hour\s*[-_(]+\s*([^\\)]+)");
			return ShopName(Game.Store) + (m.Success ? " - " + m.Groups[1].Value.Trim() : "");
		}

		/// <summary>The folder, shortened to fit. The game's own folder name at the end says nothing new, so it goes first.</summary>
		private static string ShortPath(string p, Font f, int width)
		{
			p = p.TrimEnd('\\');
			int cut = p.LastIndexOf('\\');
			if (Ui.Width(p, f) <= width || cut < 4) return p;
			string up = p.Substring(0, cut);
			return p.Substring(cut).IndexOf("Zero Hour", StringComparison.OrdinalIgnoreCase) >= 0 && up.IndexOf("Zero Hour", StringComparison.OrdinalIgnoreCase) >= 0 ? up + "\\..." : p;
		}

		/// <summary>What the check said, in two or three words, and its colour.</summary>
		public string Verdict(out Color c)
		{
			c = Ui.Dim;
			if (Checked2 == null) return "Checking...";
			if (!Checked2.Ok) { c = Ui.Bad; return "Can't be used"; }
			if (Checked2.Changed) { c = Ui.Warn; return "Different version"; }
			c = Ui.Good;
			return Best ? "Best choice" : "Works too";
		}

		public void Describe()
		{
			Color c;
			Text = AccessibleName = Title() + ", " + Verdict(out c) + ", " + Game.Folder;
			Invalidate();
		}

		protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
		protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
		protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
		protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
		protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

		protected override void OnPaint(PaintEventArgs e)
		{
			Graphics g = e.Graphics;
			Ui.Frame(g, ClientRectangle, Checked || hot ? Ui.BoxHot : Ui.Box, Checked ? Ui.Accent : Ui.Line, Checked ? Math.Max(2, Ui.S(2)) : 1);
			SmoothingMode old = g.SmoothingMode;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			int d = Ui.S(20), x = Ui.S(16), y = (Height - d) / 2;
			using (Pen p = new Pen(Checked ? Ui.Accent : Ui.Dim, Ui.S(2))) g.DrawEllipse(p, x, y, d, d);
			if (Checked) using (SolidBrush b = new SolidBrush(Ui.Accent)) g.FillEllipse(b, x + d * 0.25f, y + d * 0.25f, d * 0.5f, d * 0.5f);
			g.SmoothingMode = old;
			int left = Ui.S(52), w = Width - left - Ui.S(14);
			Color c;
			string v = Verdict(out c);
			Font vf = Ui.Font(13.5f, true);
			int vw = Ui.Width(v, vf);
			Ui.DrawText(g, v, vf, new Rectangle(Width - Ui.S(14) - vw, Ui.S(8), vw + 2, Ui.S(22)), c, TextFormatFlags.VerticalCenter);
			if (Checked2 != null && Checked2.Ok && !Checked2.Changed) Ui.Tick(g, Width - Ui.S(14) - vw - Ui.S(20), Ui.S(13), Ui.S(13), c);
			Ui.DrawText(g, Title(), Ui.Font(16, true), new Rectangle(left, Ui.S(7), w - vw - Ui.S(30), Ui.S(24)), Ui.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
			Ui.DrawText(g, ShortPath(Game.Folder, Ui.Font(12.5f, false), w), Ui.Font(12.5f, false), new Rectangle(left, Ui.S(32), w, Ui.S(20)), Ui.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.PathEllipsis);
			if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -Ui.S(4), -Ui.S(4)), Ui.Text, Ui.Box);
		}
	}

	/// <summary>The progress bar.</summary>
	internal sealed class Bar : Control
	{
		private int value;
		public Bar()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
			SetStyle(ControlStyles.Selectable, false);
			TabStop = false;
			AccessibleRole = AccessibleRole.ProgressBar;
		}
		/// <summary>0 to 1000.</summary>
		public int Value { get { return value; } set { this.value = Math.Max(0, Math.Min(1000, value)); AccessibleName = this.value / 10 + "%"; Invalidate(); } }
		protected override void OnPaint(PaintEventArgs e)
		{
			Ui.Frame(e.Graphics, ClientRectangle, Ui.Box, Ui.Line, 1);
			int w = (int)((Width - 4L) * value / 1000);
			if (w > 0) using (SolidBrush b = new SolidBrush(Ui.Accent)) e.Graphics.FillRectangle(b, 2, 2, w, Height - 4);
			Ui.DrawText(e.Graphics, value / 10 + "%", Ui.Font(15, true), ClientRectangle, value > 530 ? Ui.Ink : Ui.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
		}
	}
}
