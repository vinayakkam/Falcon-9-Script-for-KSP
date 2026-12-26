// Launch control: a slim strip at the left edge of the screen, outside KSP. During the countdown the launch director
// answers GO or NO GO for every station here, holds and resumes the count, or scrubs the launch. It also shows live data
// and graphs of the rocket, and after the separation of every stage.
//
// - It is excluded from screen capture (Windows 10 2004 or newer): it does not appear in shared screens, streams and
//   recordings.
// - It stays out of the way: see-through until the mouse is on it, a click on the arrow folds it into a small tab, it can
//   be dragged, and it opens on a second screen if there is one. It never takes the keyboard focus from KSP.
//
// Usage: LaunchControl.exe <folder Ships/Script/falcon> <process id of KSP>
//   reads  control.txt (written by FalconTools four times a second):
//            clock, hold, holdat, holdset, final, "station=NAME;answer;check" and
//            "craft=tag;LABEL;" + the values of enum V, empty if unknown
//   writes count.txt   (read by the mission script): "go NAME", "nogo NAME", "hold", "resume", "scrub"
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LaunchControl
{
    // Values of a craft, in the order of the file.
    enum V { Altitude, Speed, Vertical, Gees, Pressure, Throttle, Thrust, Twr, Propellant, Battery, Mass, Tilt, Pad, Apoapsis, Periapsis, Count }

    class Craft
    {
        public string Tag, Label;
        public double[] Now;
        public readonly List<double> Time = new List<double>();
        public readonly List<double[]> Past = new List<double[]>();
    }

    class Style
    {
        public static readonly Color Back = Color.FromArgb(14, 17, 22), RowBack = Color.FromArgb(24, 29, 37), Idle = Color.FromArgb(44, 51, 63);
        public static readonly Color Green = Color.FromArgb(38, 166, 91), Red = Color.FromArgb(205, 58, 48), Amber = Color.FromArgb(240, 180, 60);
        public static readonly Color Dim = Color.FromArgb(140, 150, 165);

        public static Color Of(string tag)
        {
            return tag == "upper" ? Color.FromArgb(95, 175, 255) : tag == "core" ? Color.White
                : tag == "side1" ? Color.FromArgb(255, 170, 70) : Color.FromArgb(120, 225, 150);
        }
    }

    // Table and graphs, drawn by hand so that they don't flicker.
    class DataView : Control
    {
        public List<Craft> Crafts = new List<Craft>();
        public double Clock;
        public bool Short;      // during the countdown: only the values that matter on the pad
        public float K = 1;

        public DataView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        class Line { public string Name; public V Value; public string Format; public double Scale = 1; }

        static readonly Line[] Table =
        {
            new Line { Name = "Altitude km", Value = V.Altitude, Format = "0.0", Scale = 0.001 },
            new Line { Name = "Speed m/s", Value = V.Speed, Format = "0" },
            new Line { Name = "Vertical m/s", Value = V.Vertical, Format = "0" },
            new Line { Name = "Thrust kN", Value = V.Thrust, Format = "0" },
            new Line { Name = "TWR", Value = V.Twr, Format = "0.00" },
            new Line { Name = "Propellant %", Value = V.Propellant, Format = "0" },
            new Line { Name = "Battery %", Value = V.Battery, Format = "0" },
            new Line { Name = "Mass t", Value = V.Mass, Format = "0.0" },
            new Line { Name = "Tilt deg", Value = V.Tilt, Format = "0" },
            new Line { Name = "To pad km", Value = V.Pad, Format = "0.00", Scale = 0.001 },
            new Line { Name = "Apoapsis km", Value = V.Apoapsis, Format = "0.0", Scale = 0.001 },
            new Line { Name = "Periapsis km", Value = V.Periapsis, Format = "0.0", Scale = 0.001 },
        };

        static readonly V[] OnPad = { V.Propellant, V.Battery, V.Mass, V.Tilt };

        static readonly Line[] Graphs =
        {
            new Line { Name = "ALTITUDE km", Value = V.Altitude, Format = "0", Scale = 0.001 },
            new Line { Name = "SPEED m/s", Value = V.Speed, Format = "0" },
            new Line { Name = "ACCELERATION g", Value = V.Gees, Format = "0.0" },
            new Line { Name = "AIR PRESSURE kPa", Value = V.Pressure, Format = "0" },
            new Line { Name = "THROTTLE %", Value = V.Throttle, Format = "0" },
            new Line { Name = "PROPELLANT %", Value = V.Propellant, Format = "0" },
        };

        const int RowHeight = 16, GraphHeight = 74;

        public static int HeightFor(bool pad) { return pad ? 20 + 4 * RowHeight + 6 : 20 + 12 * RowHeight + 8 + 3 * (GraphHeight + 6); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Style.Back);
            g.ScaleTransform(K, K);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            float w = Width / K, y = 0;
            using (Font f = new Font("Bahnschrift", 11, GraphicsUnit.Pixel))
            using (StringFormat right = new StringFormat { Alignment = StringAlignment.Far })
            using (Brush dim = new SolidBrush(Style.Dim), white = new SolidBrush(Color.White))
            {
                List<Craft> now = Crafts.Where(c => c.Now != null).ToList();
                float first = 82, col = (w - first) / Math.Max(1, now.Count);
                for (int i = 0; i < now.Count; i++)
                    using (Brush b = new SolidBrush(Style.Of(now[i].Tag))) g.DrawString(now[i].Label, f, b, first + (i + 1) * col, y, right);
                y += 18;
                foreach (Line l in Table)
                {
                    if (Short && !OnPad.Contains(l.Value)) continue;
                    g.DrawString(l.Name, f, dim, 0, y);
                    for (int i = 0; i < now.Count; i++)
                    {
                        double v = now[i].Now[(int)l.Value];
                        g.DrawString(double.IsNaN(v) ? "-" : (v * l.Scale).ToString(l.Format, CultureInfo.InvariantCulture), f, white, first + (i + 1) * col, y, right);
                    }
                    y += RowHeight;
                }
                if (Short) return;
                y += 6;
                float gw = (w - 6) / 2;
                for (int i = 0; i < Graphs.Length; i++)
                    Graph(g, Graphs[i], new RectangleF(i % 2 * (gw + 6), y + i / 2 * (GraphHeight + 6), gw, GraphHeight), f, dim, right);
            }
        }

        void Graph(Graphics g, Line l, RectangleF r, Font f, Brush dim, StringFormat right)
        {
            using (Brush b = new SolidBrush(Style.RowBack)) g.FillRectangle(b, r);
            double end = Math.Max(30, Clock), max = 0;
            foreach (Craft c in Crafts)
                foreach (double[] p in c.Past) { double v = p[(int)l.Value] * l.Scale; if (v > max) max = v; }
            max = l.Value == V.Throttle || l.Value == V.Propellant ? 100 : Nice(max);
            g.DrawString(l.Name, f, dim, r.X + 2, r.Y + 1);
            g.DrawString(max.ToString("0.##", CultureInfo.InvariantCulture), f, dim, r.Right - 2, r.Y + 1, right);
            RectangleF a = new RectangleF(r.X + 3, r.Y + 17, r.Width - 6, r.Height - 21);
            using (Pen p = new Pen(Style.Idle)) { g.DrawLine(p, a.Left, a.Bottom, a.Right, a.Bottom); g.DrawLine(p, a.Left, a.Top, a.Right, a.Top); }
            foreach (Craft c in Crafts)
            {
                // at most one point per pixel
                List<PointF> line = new List<PointF>();
                for (int i = 0; i < c.Time.Count; i++)
                {
                    double v = c.Past[i][(int)l.Value] * l.Scale;
                    float x = a.Left + (float)(c.Time[i] / end) * a.Width;
                    if (double.IsNaN(v) || c.Time[i] < 0 || i < c.Time.Count - 1 && line.Count > 0 && x < line[line.Count - 1].X + 0.8f) continue;
                    line.Add(new PointF(x, a.Bottom - (float)Math.Max(0, Math.Min(1, v / max)) * a.Height));
                }
                if (line.Count > 1) using (Pen p = new Pen(Style.Of(c.Tag), 1.5f)) g.DrawLines(p, line.ToArray());
            }
        }

        static double Nice(double v)
        {
            if (v <= 0.5) return 0.5;
            double ten = Math.Pow(10, Math.Floor(Math.Log10(v)));
            foreach (double m in new[] { 1, 1.5, 2, 3, 4, 5, 6, 8, 10 }) if (v <= m * ten) return m * ten;
            return v;
        }
    }

    public class ControlForm : Form
    {
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        const uint ExcludeFromCapture = 0x11;
        const int Wide = 320, Edge = 10, RowStep = 35;
        const double SeeThrough = 0.78, Solid = 0.97;

        class Row { public string Name; public Label Check; public Button Go, NoGo; }

        // A booster on its own: the flight controller can abort its landing (it comes down in the sea) and blow it up.
        class Booster { public string Tag; public Label State; public Button Abort, Fts; public DateTime AbortAsked, FtsAsked; public bool Fired; }

        readonly string dir;
        readonly Process game;
        readonly Label clock = new Label(), status = new Label(), hidden = new Label();
        readonly Panel list = new Panel(), flight = new Panel();
        readonly List<Booster> boosters = new List<Booster>();
        readonly Button hold = new Button(), scrub = new Button(), fold = new Button();
        readonly DataView data = new DataView();
        readonly List<Row> rows = new List<Row>();
        readonly Queue<string> toSend = new Queue<string>();
        readonly Timer timer = new Timer { Interval = 100 };
        readonly float k;                   // pixels per unit: 1 at 96 dpi, larger on a screen of its own
        readonly bool ownScreen;
        DateTime lastSeen = DateTime.UtcNow, scrubAsked = DateTime.MinValue;
        double time = double.NaN;
        bool holding, folded, over;
        Point grab;
        string stamp = "";

        public ControlForm(string dir, Process game)
        {
            this.dir = dir;
            this.game = game;
            Screen screen = Screen.AllScreens.FirstOrDefault(x => !x.Primary);
            ownScreen = screen != null;
            if (!ownScreen) screen = Screen.PrimaryScreen;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f * (ownScreen ? 1.4f : 1);
            Text = "Launch control";
            BackColor = Style.Back;
            ForeColor = Color.White;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(screen.Bounds.Left, screen.Bounds.Top + P(24));
            Opacity = ownScreen ? 1 : SeeThrough;

            Setup(clock, 0, 6, Wide, 38, 24, Color.White, ContentAlignment.MiddleCenter);
            Setup(status, 0, 44, Wide, 18, 9, Style.Dim, ContentAlignment.MiddleCenter);
            Controls.Add(list);
            Controls.Add(flight);
            Setup(hold, Style.Idle, 9);
            Setup(scrub, Style.Idle, 9);
            Setup(fold, Style.Back, 9);
            fold.Text = "\u25C4";
            hold.Click += (o, e) => Send(holding ? "resume" : "hold");
            scrub.Click += (o, e) =>
            {
                if (over || time > 0) Close();
                else if ((DateTime.UtcNow - scrubAsked).TotalSeconds < 4) Send("scrub");
                else scrubAsked = DateTime.UtcNow;
            };
            fold.Click += (o, e) => { folded = !folded; fold.Text = folded ? "\u25BA" : "\u25C4"; Arrange(); };
            data.K = k;
            Controls.Add(data);
            Setup(hidden, 0, 0, Wide, 16, 7.5f, Style.Dim, ContentAlignment.MiddleCenter);
            fold.BringToFront();
            foreach (Control c in new Control[] { this, clock, status, hidden, data })
            {
                c.MouseDown += (o, e) => grab = Cursor.Position - (Size)Location;
                c.MouseMove += (o, e) => { if (e.Button == MouseButtons.Left) Location = Cursor.Position - (Size)grab; };
            }
            Arrange();
            timer.Tick += (o, e) => Tick();
            timer.Start();
        }

        int P(float v) { return (int)Math.Round(v * k); }

        void Setup(Label l, int x, int y, int w, int h, float size, Color color, ContentAlignment align, Control parent = null)
        {
            l.SetBounds(P(x), P(y), P(w), P(h));
            l.Font = new Font("Bahnschrift", P(size * 96 / 72), GraphicsUnit.Pixel);
            l.ForeColor = color;
            l.TextAlign = align;
            l.UseMnemonic = false;
            (parent ?? this).Controls.Add(l);
        }

        void Setup(Button b, Color color, float size, Control parent = null)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Font = new Font("Bahnschrift", P(size * 96 / 72), FontStyle.Bold, GraphicsUnit.Pixel);
            b.BackColor = color;
            b.ForeColor = Color.White;
            b.TabStop = false;
            (parent ?? this).Controls.Add(b);
        }

        bool Counting { get { return !(time > 0) && !over; } }

        void Arrange()
        {
            foreach (Control c in new Control[] { clock, status, list, flight, hold, scrub, data, hidden }) c.Visible = !folded;
            fold.SetBounds(folded ? 0 : P(Wide - 26), folded ? 0 : P(4), P(22), P(folded ? 60 : 22));
            if (folded) { ClientSize = new Size(P(22), P(60)); return; }
            int y = 68;
            bool count = Counting;
            list.Visible = count && rows.Count > 0;
            hold.Visible = count;
            flight.Visible = !count && boosters.Count > 0;
            if (flight.Visible)
            {
                flight.SetBounds(P(Edge), P(y), P(Wide - 2 * Edge), P(boosters.Count * RowStep));
                y += boosters.Count * RowStep + 6;
            }
            if (count)
            {
                list.SetBounds(P(Edge), P(y), P(Wide - 2 * Edge), P(rows.Count * RowStep));
                y += rows.Count * RowStep + (rows.Count > 0 ? 6 : 0);
                hold.SetBounds(P(Edge), P(y), P(186), P(32));
                scrub.SetBounds(P(Edge + 192), P(y), P(Wide - 2 * Edge - 192), P(32));
                y += 40;
            }
            int h = DataView.HeightFor(count);
            data.Short = count;
            data.SetBounds(P(Edge), P(y), P(Wide - 2 * Edge), P(h));
            y += h;
            if (!count) { scrub.SetBounds(P(Wide - Edge - 80), P(y), P(80), P(24)); y += 26; }
            hidden.SetBounds(0, P(y), P(Wide), P(16));
            ClientSize = new Size(P(Wide), P(y + 20));
            data.Invalidate();
        }

        // ---- never in front of KSP's keyboard, never in a screen capture
        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x80;   // WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            bool ok = SetWindowDisplayAffinity(Handle, ExcludeFromCapture);
            hidden.Text = ok ? "Not visible in screen sharing and recordings" : "WARNING: VISIBLE in screen sharing";
            hidden.ForeColor = ok ? Style.Dim : Style.Amber;
        }

        // ---- data
        void Tick()
        {
            if (game != null && game.HasExited) { Close(); return; }
            if (!ownScreen)
            {
                double want = Bounds.Contains(Cursor.Position) ? Solid : SeeThrough;
                if (Math.Abs(Opacity - want) > 0.01) Opacity = want;
            }
            string count = Path.Combine(dir, "count.txt");
            try
            {
                if (toSend.Count > 0 && !File.Exists(count))   // one at a time: the script deletes the file when it has read it
                {
                    File.WriteAllText(count + ".tmp", toSend.Peek());
                    File.Move(count + ".tmp", count);
                    toSend.Dequeue();
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            string[] lines = null;
            try { lines = File.ReadAllLines(Path.Combine(dir, "control.txt")); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            if (lines == null || lines.Length == 0 || lines[lines.Length - 1] != "end")
            {
                if ((DateTime.UtcNow - lastSeen).TotalSeconds < 3 || over) return;
                if (!(time > 0)) { Close(); return; }   // scrubbed
                over = true;                            // the graphs of a mission stay until they are closed
                Put(status, "Mission over");
                Arrange();
                return;
            }
            lastSeen = DateTime.UtcNow;
            string all = string.Join("\n", lines) + (DateTime.UtcNow - scrubAsked < TimeSpan.FromSeconds(4.5) ? "?" : "");
            foreach (Booster b in boosters) all += Landing(b.Tag) + Sure(b.AbortAsked) + Sure(b.FtsAsked) + b.Fired;
            if (all == stamp) return;
            stamp = all;
            Show(lines);
        }

        public void Show(string[] lines)
        {
            Dictionary<string, string> kv = new Dictionary<string, string>();
            List<string[]> stations = new List<string[]>(), crafts = new List<string[]>();
            foreach (string line in lines)
            {
                int i = line.IndexOf('=');
                if (i < 0) continue;
                string key = line.Substring(0, i), value = line.Substring(i + 1);
                if (key == "station") stations.Add((value + ";;").Split(';'));
                else if (key == "craft") crafts.Add(value.Split(';'));
                else kv[key] = value;
            }
            double t = Number(kv, "clock"), holdAt = Number(kv, "holdat");
            bool wasCounting = Counting;
            if (over || t < time - 60) { data.Crafts.Clear(); toSend.Clear(); }   // a new flight
            over = false;
            time = t;
            holding = Number(kv, "hold") > 0;
            bool set = Number(kv, "holdset") > 0, open = holding || holdAt > 0;
            int s = (int)Math.Round(Math.Abs(t));
            Put(clock, (holding ? "\u275A\u275A " : "") + (t < 0 ? "T-" : "T+") + (s / 60).ToString("00") + ":" + (s % 60).ToString("00"));
            clock.ForeColor = holding ? Style.Amber : Color.White;
            Record(crafts, t);

            if (Counting && (stations.Count != rows.Count || rows.Where((r, i) => r.Name != stations[i][0]).Any())) Build(stations);
            else if (Counting != wasCounting) Arrange();
            if (Counting) ShowCount(stations, holdAt, set, open, Number(kv, "final") > 0);
            else
            {
                Put(status, string.Join("   ", data.Crafts.Where(c => c.Now != null).Select(c => c.Label)));
                Put(scrub, "CLOSE");
                Tint(scrub, Style.Idle, true);
            }
            ShowBoosters(Counting ? new List<string[]>() : crafts.Where(c => c[0] != "upper").ToList());
            data.Clock = t;
            data.Invalidate();
        }

        void ShowCount(List<string[]> stations, double holdAt, bool set, bool open, bool final)
        {
            int waiting = 0, no = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                string answer = stations[i][1], check = stations[i][2];
                if (answer == "") waiting++; else if (answer != "GO") no++;
                Tint(rows[i].Go, answer == "GO" ? Style.Green : Style.Idle, open || final);
                Tint(rows[i].NoGo, answer == "NO GO" ? Style.Red : Style.Idle, open || final);
                Put(rows[i].Check, check == "GO" ? "check ok" : check.ToLowerInvariant());
                rows[i].Check.ForeColor = check == "GO" || check == "" || rows[i].Name == "LAUNCH DIRECTOR" ? Style.Dim : Style.Amber;
            }
            string left = no > 0 ? no + " NO GO" : waiting > 0 ? waiting + " still to answer" : rows.Count > 0 ? "all stations GO" : "";
            string stop = holdAt.ToString("F0", CultureInfo.InvariantCulture);
            Put(status, holding ? "Count stopped" + (left != "" ? ", " + left : "")
                : final ? (time < -15 ? "NO GO recycles to T-40" : "NO GO scrubs the launch")
                : !open ? "Final count"
                : left + (no + waiting > 0 || set ? (left != "" ? ", " : "") + "the count stops at T-" + stop : ""));
            Put(hold, holding ? (no + waiting > 0 ? "OVERRIDE, RESUME" : "RESUME COUNT") : set ? "CANCEL HOLD" : "HOLD AT T-" + (holdAt > 0 ? stop : "40"));
            Tint(hold, holding ? (no + waiting > 0 ? Style.Red : Style.Green) : set ? Style.Amber : Style.Idle, open);
            bool sure = (DateTime.UtcNow - scrubAsked).TotalSeconds < 4;
            Put(scrub, sure ? "CLICK AGAIN" : "SCRUB");
            Tint(scrub, sure ? Style.Red : Style.Idle, true);
        }

        void Record(List<string[]> crafts, double t)
        {
            foreach (Craft c in data.Crafts) c.Now = null;
            foreach (string[] f in crafts)
            {
                if (f.Length < 2 + (int)V.Count) continue;
                Craft c = data.Crafts.Find(x => x.Tag == f[0]);
                if (c == null) data.Crafts.Add(c = new Craft { Tag = f[0] });
                c.Label = f[1];
                c.Now = new double[(int)V.Count];
                for (int i = 0; i < c.Now.Length; i++)
                    if (!double.TryParse(f[i + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out c.Now[i])) c.Now[i] = double.NaN;
                if (t < 0 || c.Time.Count > 0 && t < c.Time[c.Time.Count - 1] + 0.2) continue;
                c.Time.Add(t);
                c.Past.Add(c.Now);
            }
        }

        void Build(List<string[]> stations)
        {
            list.Controls.Clear();
            rows.Clear();
            int wide = Wide - 2 * Edge;
            foreach (string[] st in stations)
            {
                Row r = new Row { Name = st[0], Check = new Label(), Go = new Button(), NoGo = new Button() };
                Panel p = new Panel { BackColor = Style.RowBack };
                p.SetBounds(0, P(rows.Count * RowStep), P(wide), P(RowStep - 3));
                Label name = new Label();
                Setup(name, 6, 1, 174, 17, 9.5f, Color.White, ContentAlignment.MiddleLeft, p);
                name.Text = r.Name;
                Setup(r.Check, 6, 17, 174, 14, 7.5f, Style.Dim, ContentAlignment.MiddleLeft, p);
                Setup(r.Go, Style.Idle, 9, p);
                Setup(r.NoGo, Style.Idle, 9, p);
                r.Go.Text = "GO";
                r.NoGo.Text = "NO GO";
                r.Go.SetBounds(P(wide - 116), P(3), P(46), P(26));
                r.NoGo.SetBounds(P(wide - 66), P(3), P(63), P(26));
                string station = r.Name;
                r.Go.Click += (o, e) => Send("go " + station);
                r.NoGo.Click += (o, e) => Send("nogo " + station);
                list.Controls.Add(p);
                rows.Add(r);
            }
            Arrange();
        }

        void Send(string word) { toSend.Enqueue(word); }

        // ---- flight controller
        static bool Sure(DateTime asked) { return (DateTime.UtcNow - asked).TotalSeconds < 4; }

        // What the booster says about its landing: ready (can be aborted), abort, late, none (no pad), or nothing yet
        string Landing(string tag)
        {
            try { return File.ReadAllText(Path.Combine(dir, "fc_" + tag + ".txt")).Trim(); }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
        }

        bool Order(string file)
        {
            string path = Path.Combine(dir, file);
            try
            {
                if (File.Exists(path)) return true;
                File.WriteAllText(path + ".tmp", "1");
                File.Move(path + ".tmp", path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        void ShowBoosters(List<string[]> crafts)
        {
            if (crafts.Count != boosters.Count || boosters.Where((b, i) => b.Tag != crafts[i][0]).Any())
            {
                List<Booster> before = new List<Booster>(boosters);
                flight.Controls.Clear();
                boosters.Clear();
                int wide = Wide - 2 * Edge;
                foreach (string[] c in crafts)
                {
                    Booster was = before.Find(x => x.Tag == c[0]);
                    Booster b = new Booster { Tag = c[0], State = new Label(), Abort = new Button(), Fts = new Button(), Fired = was != null && was.Fired };
                    Panel p = new Panel { BackColor = Style.RowBack };
                    p.SetBounds(0, P(boosters.Count * RowStep), P(wide), P(RowStep - 3));
                    Label name = new Label();
                    Setup(name, 6, 1, 110, 17, 9.5f, Color.White, ContentAlignment.MiddleLeft, p);
                    name.Text = c[1];
                    Setup(b.State, 6, 17, 110, 14, 7.5f, Style.Dim, ContentAlignment.MiddleLeft, p);
                    Setup(b.Abort, Style.Idle, 8.5f, p);
                    Setup(b.Fts, Style.Idle, 8.5f, p);
                    b.Abort.SetBounds(P(wide - 182), P(3), P(94), P(26));
                    b.Fts.SetBounds(P(wide - 85), P(3), P(82), P(26));
                    b.Abort.Click += (o, e) =>
                    {
                        if (!Sure(b.AbortAsked)) b.AbortAsked = DateTime.UtcNow;
                        else if (Order("abort_" + b.Tag + ".txt")) b.AbortAsked = DateTime.MinValue;
                    };
                    b.Fts.Click += (o, e) =>
                    {
                        if (!Sure(b.FtsAsked)) b.FtsAsked = DateTime.UtcNow;
                        else if (Order("fts_" + b.Tag + ".txt")) b.Fired = true;
                    };
                    flight.Controls.Add(p);
                    boosters.Add(b);
                }
                Arrange();
            }
            foreach (Booster b in boosters)
            {
                string state = Landing(b.Tag);
                bool sure = Sure(b.AbortAsked) && state == "ready";
                Put(b.State, b.Fired ? "destroyed" : state == "abort" ? "aborted, to the sea" : state == "ready" ? "going for its pad" : state == "late" ? "committed to its pad" : "");
                b.State.ForeColor = b.Fired || state == "abort" ? Style.Amber : Style.Dim;
                Put(b.Abort, sure ? "CLICK AGAIN" : state == "abort" ? "ABORTED" : "ABORT RTLS");
                Tint(b.Abort, sure ? Style.Red : state == "abort" ? Style.Amber : Style.Idle, state == "ready" && !b.Fired);
                sure = Sure(b.FtsAsked) && !b.Fired;
                Put(b.Fts, sure ? "CLICK AGAIN" : b.Fired ? "FIRED" : "FTS");
                Tint(b.Fts, sure ? Style.Red : Style.Idle, !b.Fired);
            }
        }

        static void Put(Control c, string text) { if (c.Text != text) c.Text = text; }

        static void Tint(Button b, Color color, bool on)
        {
            if (b.BackColor != color) b.BackColor = color;
            if (b.Enabled != on) b.Enabled = on;
        }

        static double Number(Dictionary<string, string> kv, string key)
        {
            string text; double v;
            return kv.TryGetValue(key, out text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length < 1 || !Directory.Exists(args[0])) return;
            Process game = null;
            int id;
            if (args.Length > 1 && int.TryParse(args[1], out id))
                try { game = Process.GetProcessById(id); } catch (ArgumentException) { return; }
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.Run(new ControlForm(args[0], game));
        }
    }
}
