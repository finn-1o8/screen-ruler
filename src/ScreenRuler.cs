// On-screen ruler. Draws in physical pixels; px/mm comes from the monitor's EDID or a saved calibration.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Screen Ruler")]
[assembly: System.Reflection.AssemblyProduct("Screen Ruler")]
[assembly: System.Reflection.AssemblyDescription("True-size on-screen ruler")]
[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.1.0.0")]

class Btn { public Rectangle R; public string Tip; public Action Do; }

class Ruler : Form
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string dev, uint num, ref DISPLAY_DEVICE dd, uint flags);

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly string CfgPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"ScreenRuler\settings.txt");
    Dictionary<string, string> cfg = new Dictionary<string, string>();

    float ui = 1;                 // layout scale; sizes below are written for 150% Windows scaling
    int U(double px) { return Math.Max(1, (int)Math.Round(px * ui)); }
    [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr h);

    double ppm = 3.78;            // physical pixels per millimetre
    string monKey = "", source = "";
    const double DefaultMm = 305;  // 30 cm plus room for the last number
    double lenMm = DefaultMm;      // wanted length; the screen may allow less (see Fit)
    bool vertical;

    bool cal; double calPx; int calRef;
    static readonly double[] RefMm = { 85.6, 210, 200 };
    static readonly string[] RefName = { "Bank card (85.6 mm)", "A4 short edge (210 mm)", "Real ruler (20 cm)" };
    int CalX { get { return U(60); } }

    List<Btn> btns = new List<Btn>();
    enum Drag { None, Move, Size, Cal }
    Drag drag; Point grab, grabLoc; double grabVal;
    Point lastCur;

    Font fNum, fBig, fMid, fIcon;
    // Segoe MDL2 Assets glyphs
    const string IcClose = "\uE8BB", IcMin = "\uE921", IcMenu = "\uE700", IcRotate = "\uE7AD", IcCard = "\uE8C7";
    ToolTip tip = new ToolTip();
    string tipText = "";
    Rectangle hover, pressed;     // button under the mouse, and the one being clicked
    Color paper = Color.FromArgb(255, 222, 102), ink = Color.FromArgb(28, 26, 20), red = Color.FromArgb(205, 30, 30);

    Ruler()
    {
        Text = "Screen Ruler";
        using (Stream ico = GetType().Assembly.GetManifestResourceStream("app.ico")) Icon = new Icon(ico, 48, 48);
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        TopMost = true; DoubleBuffered = true; KeyPreview = true;
        Load_();
        Rectangle b = Screen.PrimaryScreen.Bounds;
        Location = new Point(b.X + b.Width / 8, b.Y + b.Height / 3);
        UpdateScale(); Fit();
        Location = new Point(b.X + (b.Width - Width) / 2, vertical ? b.Y + (b.Height - Height) / 2 : Top);
        ContextMenuStrip = Menu_();
        Shown += delegate { if (!cfg.ContainsKey("checked")) StartCal(); };   // first run: check the scale
        Timer t = new Timer(); t.Interval = 25;
        t.Tick += delegate { if (Cursor.Position != lastCur) { lastCur = Cursor.Position; if (!cal) Invalidate(); } };
        t.Start();
    }

    protected override CreateParams CreateParams
    {
        get { CreateParams c = base.CreateParams; c.Style |= 0x20000 | 0x80000; return c; }   // minimise and close from the taskbar
    }

    // ---------- settings ----------
    void Load_()
    {
        try
        {
            foreach (string l in File.ReadAllLines(CfgPath))
            { int i = l.IndexOf('='); if (i > 0) cfg[l.Substring(0, i)] = l.Substring(i + 1); }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        double v;
        if (cfg.ContainsKey("length_mm") && double.TryParse(cfg["length_mm"], NumberStyles.Float, Inv, out v)) lenMm = v;
        vertical = cfg.ContainsKey("vertical") && cfg["vertical"] == "1";
    }
    void Save()
    {
        cfg["length_mm"] = lenMm.ToString("0.###", Inv);
        cfg["vertical"] = vertical ? "1" : "0";
        List<string> o = new List<string>();
        foreach (KeyValuePair<string, string> k in cfg) o.Add(k.Key + "=" + k.Value);
        try { Directory.CreateDirectory(Path.GetDirectoryName(CfgPath)); File.WriteAllLines(CfgPath, o.ToArray()); }
        catch (Exception ex) { MessageBox.Show(this, "Could not save settings: " + ex.Message, Text); }
    }
    protected override void OnFormClosing(FormClosingEventArgs e) { Save(); base.OnFormClosing(e); }

    // ---------- scale ----------
    // Long-edge physical size in mm, from the monitor's EDID detailed timing. 0 if unavailable.
    static double EdidLongMm(string screenDev, out string key)
    {
        key = screenDev;
        DISPLAY_DEVICE d = new DISPLAY_DEVICE(); d.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
        if (!EnumDisplayDevices(screenDev, 0, ref d, 1)) return 0;
        string[] p = d.DeviceID.Split('#');           // \\?\DISPLAY#MODEL#INSTANCE#{guid}
        if (p.Length < 3) return 0;
        key = p[1] + "#" + p[2];
        using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\DISPLAY\" + p[1] + "\\" + p[2] + @"\Device Parameters"))
        {
            byte[] e = k == null ? null : k.GetValue("EDID") as byte[];
            if (e == null || e.Length < 128 || (e[54] == 0 && e[55] == 0)) return 0;
            int w = e[66] + ((e[68] >> 4) << 8), h = e[67] + ((e[68] & 15) << 8);
            return Math.Max(w, h);
        }
    }
    void UpdateScale()
    {
        Screen s = Screen.FromRectangle(new Rectangle(Location, new Size(Math.Max(Width, 1), Math.Max(Height, 1))));
        double edid = EdidLongMm(s.DeviceName, out monKey), v;
        int longPx = Math.Max(s.Bounds.Width, s.Bounds.Height);
        if (edid > 0 && (longPx / edid < 1.4 || longPx / edid > 24)) edid = 0;   // some TVs and projectors report nonsense
        float u = GetDpiForWindow(Handle) / 144f;
        if (fNum == null || u != ui)
        {
            ui = u;
            fNum = new Font("Segoe UI", 19 * ui, GraphicsUnit.Pixel);
            fBig = new Font("Segoe UI Semibold", 27 * ui, GraphicsUnit.Pixel);
            fMid = new Font("Segoe UI", 21 * ui, GraphicsUnit.Pixel);
            fIcon = new Font("Segoe MDL2 Assets", 17 * ui, GraphicsUnit.Pixel);
        }
        string c = "cal:" + monKey;
        if (cfg.ContainsKey(c) && double.TryParse(cfg[c], NumberStyles.Float, Inv, out v) && v > 50) { ppm = longPx / v; source = "calibrated"; }
        else if (edid > 0) { ppm = longPx / edid; source = "auto"; }
        else { ppm = ui * 144 / 25.4; source = "NOT CALIBRATED"; }
    }
    int Px(double mm) { return (int)Math.Round(mm * ppm); }
    void Fit()
    {
        Rectangle b = Screen.FromControl(this).Bounds;
        lenMm = Math.Max(Math.Max(60, U(450) / ppm), lenMm);
        int L = (int)Math.Min(Math.Round(lenMm * ppm), vertical ? b.Height : b.Width);
        Size = vertical ? new Size(U(193), L) : new Size(L, U(193));
        Invalidate();
    }
    void KeepOnScreen()
    {
        Rectangle b = Screen.FromControl(this).Bounds;
        Location = new Point(Math.Max(b.Left, Math.Min(Left, b.Right - Width)), Math.Max(b.Top, Math.Min(Top, b.Bottom - Height)));
    }

    // ---------- actions ----------
    ContextMenuStrip Menu_()
    {
        ContextMenuStrip m = new ContextMenuStrip();
        m.Items.Add("Rotate  (R)", null, delegate { Rotate(); });
        m.Items.Add("Full screen / 30 cm  (F)", null, delegate { Full(); });
        m.Items.Add("Calibrate...  (C)", null, delegate { StartCal(); });
        ToolStripMenuItem o = new ToolStripMenuItem("See-through");
        foreach (int pc in new int[] { 100, 85, 70, 50 }) { double v = pc / 100.0; o.DropDownItems.Add(pc + "% solid", null, delegate { Opacity = v; }); }
        m.Items.Add(o);
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Minimise  (M)", null, delegate { Minimise(); });
        m.Items.Add("Close  (Esc)", null, delegate { Close(); });
        m.Opening += delegate(object s, System.ComponentModel.CancelEventArgs e) { e.Cancel = cal; };
        return m;
    }
    void Minimise() { WindowState = FormWindowState.Minimized; }
    void Rotate() { vertical = !vertical; Fit(); KeepOnScreen(); }
    void Full() { lenMm = lenMm > 9999 ? DefaultMm : 9999.5; Fit(); KeepOnScreen(); }
    void StartCal()
    {
        cal = true; calRef = 0; calPx = RefMm[0] * ppm;
        Rectangle b = Screen.FromControl(this).Bounds;
        Size = new Size(Math.Min(b.Width, Math.Max(U(1240), Px(225) + 2 * CalX)), Math.Min(b.Height, Px(60) + U(260)));
        Location = new Point(b.X + (b.Width - Width) / 2, b.Y + (b.Height - Height) / 2);
        Invalidate();
    }
    void PickRef(int i) { double now = calPx / RefMm[calRef]; calRef = i; calPx = Math.Round(RefMm[i] * now); Invalidate(); }
    void EndCal(int how)          // 0 cancel, 1 save, 2 back to automatic
    {
        Rectangle b = Screen.FromControl(this).Bounds;
        if (how == 1) cfg["cal:" + monKey] = (Math.Max(b.Width, b.Height) / (calPx / RefMm[calRef])).ToString("0.####", Inv);
        if (how == 2) cfg.Remove("cal:" + monKey);
        cfg["checked"] = "1"; cal = false; UpdateScale(); Fit(); KeepOnScreen(); Save();
    }
    void NudgeCal(double d) { calPx = Math.Max(40, Math.Min(Width - CalX - 2, calPx + d)); Invalidate(); }

    protected override bool ProcessCmdKey(ref Message msg, Keys k)
    {
        int n = (k & Keys.Shift) != 0 ? 10 : 1;
        Keys c = k & Keys.KeyCode;
        if ((k & (Keys.Alt | Keys.Control)) != 0) return base.ProcessCmdKey(ref msg, k);
        if (c == Keys.M) { Minimise(); return true; }
        if (cal)
        {
            if (c == Keys.Left) NudgeCal(-n); else if (c == Keys.Right) NudgeCal(n);
            else if (c == Keys.Enter) EndCal(1); else if (c == Keys.Escape) EndCal(0);
            else return base.ProcessCmdKey(ref msg, k);
            return true;
        }
        if (c == Keys.Left) Left -= n; else if (c == Keys.Right) Left += n;
        else if (c == Keys.Up) Top -= n; else if (c == Keys.Down) Top += n;
        else if (c == Keys.R) Rotate(); else if (c == Keys.F) Full();
        else if (c == Keys.C) StartCal(); else if (c == Keys.Escape) Close();
        else return base.ProcessCmdKey(ref msg, k);
        return true;
    }

    // ---------- mouse ----------
    bool AtEnd(Point p) { return (vertical ? Height - p.Y : Width - p.X) <= U(22); }
    bool AtCalLine(Point p) { return Math.Abs(p.X - CalX - calPx) < U(25) && p.Y > U(110) && p.Y < Height - U(80); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        foreach (Btn b in btns) if (b.R.Contains(e.Location)) { pressed = b.R; return; }
        grab = Cursor.Position; grabLoc = Location;
        if (cal) { drag = AtCalLine(e.Location) ? Drag.Cal : Drag.Move; grabVal = calPx; }
        else { drag = AtEnd(e.Location) ? Drag.Size : Drag.Move; grabVal = (vertical ? Height : Width) / ppm; }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int dx = Cursor.Position.X - grab.X, dy = Cursor.Position.Y - grab.Y;
        if (drag == Drag.Move) Location = new Point(grabLoc.X + dx, grabLoc.Y + dy);
        else if (drag == Drag.Size) { lenMm = grabVal + (vertical ? dy : dx) / ppm; Fit(); }
        else if (drag == Drag.Cal) { calPx = grabVal; NudgeCal(dx); }
        else
        {
            bool over = false; Rectangle hr = Rectangle.Empty;
            string t = !cal && AtEnd(e.Location) ? "Drag to change the length" : "";
            foreach (Btn b in btns) if (b.R.Contains(e.Location)) { over = true; hr = b.R; t = b.Tip; }
            if (hr != hover) { hover = hr; Invalidate(); }
            if (t != tipText) { tipText = t; tip.SetToolTip(this, t); }
            Cursor = over ? Cursors.Hand : cal ? (AtCalLine(e.Location) ? Cursors.SizeWE : Cursors.Default)
                   : AtEnd(e.Location) ? (vertical ? Cursors.SizeNS : Cursors.SizeWE) : Cursors.SizeAll;
        }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        if (!pressed.IsEmpty)
        {
            Rectangle was = pressed; pressed = Rectangle.Empty;
            foreach (Btn b in btns)
                if (b.R == was && was.Contains(e.Location)) { hover = Rectangle.Empty; b.Do(); return; }
            return;
        }
        if (drag == Drag.Move && !cal) { UpdateScale(); Fit(); }   // may be on another monitor now
        drag = Drag.None;
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover = Rectangle.Empty; Invalidate();
    }
    bool stale;                   // the display changed while minimised
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (stale && WindowState == FormWindowState.Normal) { stale = false; BeginInvoke((Action)DisplayChanged); }
    }
    void DisplayChanged()
    {
        if (WindowState == FormWindowState.Minimized) stale = true;
        else if (cal) EndCal(0);
        else { UpdateScale(); Fit(); KeepOnScreen(); }
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x02E0) return;                               // WM_DPICHANGED: size is set in mm, not by Windows scaling
        base.WndProc(ref m);
        if (m.Msg == 0x007E) DisplayChanged();   // WM_DISPLAYCHANGE
    }

    // ---------- drawing ----------
    void Tick(Graphics g, Brush b, int at, int len, int w, bool far)
    {
        int th = vertical ? Width : Height, a = far ? th - len : 0;
        if (vertical) g.FillRectangle(b, a, at, len, w); else g.FillRectangle(b, at, a, w, len);
    }
    void Label(Graphics g, Brush b, string s, int at, int len, bool far)
    {
        SizeF z = g.MeasureString(s, fNum, 999, StringFormat.GenericTypographic);
        float x, y;
        if (vertical) { x = far ? Width - len - U(5) - z.Width : len + U(5); y = at - z.Height / 2; if (y + z.Height > Height) return; }
        else { x = at - z.Width / 2; y = far ? Height - len - 1 - z.Height : len; if (x + z.Width > Width) return; }
        g.DrawString(s, fNum, b, x, y, StringFormat.GenericTypographic);
    }
    void Button_(Graphics g, Rectangle r, string s, bool on, string tipS, Action a)
    {
        Btn b = new Btn(); b.R = r; b.Tip = tipS; b.Do = a; btns.Add(b);
        bool hot = r == hover, quit = s == IcClose;
        Color back = on ? ink : hot ? (quit ? Color.FromArgb(232, 17, 35) : Color.FromArgb(95, ink)) : Color.FromArgb(40, ink);
        using (SolidBrush f = new SolidBrush(back)) g.FillRectangle(f, r);
        TextRenderer.DrawText(g, s, s[0] >= '\uE000' ? fIcon : fMid, r, on ? paper : hot && quit ? Color.White : ink,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
    void WindowButtons(Graphics g, int right, int y, string closeTip, Action close)
    {
        int s = U(34);
        Button_(g, new Rectangle(right - s, y, s, s), IcClose, false, closeTip, close);
        Button_(g, new Rectangle(right - 2 * s - U(6), y, s, s), IcMin, false, "Minimise (M)", Minimise);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        btns.Clear(); g.Clear(paper);
        using (SolidBrush b = new SolidBrush(ink)) using (SolidBrush rb = new SolidBrush(red))
        { if (cal) PaintCal(g, b, rb); else PaintRuler(g, b, rb); }
    }
    void PaintRuler(Graphics g, Brush b, Brush rb)
    {
        int L = vertical ? Height : Width;
        for (int mm = 0; Px(mm) < L; mm++)
        {
            int len = U(mm % 10 == 0 ? 32 : mm % 5 == 0 ? 24 : 15);
            Tick(g, b, Px(mm), len, mm % 10 == 0 ? U(2) : 1, false);
            if (mm % 10 == 0 && mm > 0) Label(g, b, (mm / 10).ToString(), Px(mm), len, false);
        }
        for (int i = 0; Px(i * 25.4 / 16) < L; i++)
        {
            int len = U(i % 16 == 0 ? 32 : i % 8 == 0 ? 26 : i % 4 == 0 ? 20 : i % 2 == 0 ? 14 : 9), at = Px(i * 25.4 / 16);
            Tick(g, b, at, len, i % 16 == 0 ? U(2) : 1, true);
            if (i % 16 == 0 && i > 0) Label(g, b, (i / 16).ToString(), at, len, true);
        }
        Point c = PointToClient(lastCur);
        int pos = vertical ? c.Y : c.X;
        bool live = pos >= 0 && pos <= L && drag != Drag.Size;
        if (live) { Tick(g, rb, pos, U(50), 1, false); Tick(g, rb, pos, U(50), 1, true); }
        double val = live ? pos / ppm : L / ppm;
        string mmS = val.ToString("0.0", Inv), inS = (val / 25.4).ToString("0.00", Inv);
        Brush vb = live ? rb : b;
        int s = U(34), gap = U(6), step = s + gap;
        using (SolidBrush grip = new SolidBrush(Color.FromArgb(110, ink)))       // drag handle at the far end
            for (int i = 0; i < 3; i++)
                if (vertical) g.FillRectangle(grip, Width / 2 - U(14), L - U(8) - i * U(5), U(28), U(2));
                else g.FillRectangle(grip, L - U(8) - i * U(5), Height / 2 - U(14), U(2), U(28));
        if (vertical)
        {
            StringFormat f = new StringFormat(); f.Alignment = StringAlignment.Center;
            WindowButtons(g, (Width + s + step) / 2, U(14), "Close (Esc)", Close);
            g.DrawString(mmS, fBig, vb, Width / 2f, U(64), f); g.DrawString("mm", fMid, vb, Width / 2f, U(94), f);
            g.DrawString(inS, fMid, vb, Width / 2f, U(128), f); g.DrawString("in", fMid, vb, Width / 2f, U(152), f);
            int x = (Width - s) / 2, y = L - U(30) - 3 * step;
            Button_(g, new Rectangle(x, y, s, s), IcRotate, false, "Rotate (R)", Rotate);
            Button_(g, new Rectangle(x, y + step, s, s), IcCard, false, "Calibrate with a bank card (C)", StartCal);
            Button_(g, new Rectangle(x, y + 2 * step, s, s), IcMenu, false, "More options", delegate { ContextMenuStrip.Show(this, x + s, y + 2 * step); });
        }
        else
        {
            g.DrawString(mmS + " mm", fBig, vb, U(24), Height / 2f - U(19));
            g.DrawString(inS + " in", fMid, vb, U(180), Height / 2f - U(14));
            int y = (Height - s) / 2, right = L - U(30), x = right - 2 * step - s - gap;
            WindowButtons(g, right, y, "Close (Esc)", Close);
            Button_(g, new Rectangle(x, y, s, s), IcMenu, false, "More options", delegate { ContextMenuStrip.Show(this, x, y + s); });
            if (L > U(660))
            {
                Button_(g, new Rectangle(x - U(116), y, U(110), s), "Calibrate", false, "Check the scale with a bank card (C)", StartCal);
                Button_(g, new Rectangle(x - U(202), y, U(80), s), "Rotate", false, "Turn the ruler (R)", Rotate);
                if (L > U(940)) g.DrawString("Scale: " + source, fMid, source == "NOT CALIBRATED" ? rb : b, U(300), Height / 2f - U(14));
            }
        }
    }
    void PaintCal(Graphics g, Brush b, Brush rb)
    {
        g.DrawString("Hold " + (calRef == 0 ? "a bank card" : calRef == 1 ? "an A4 sheet's short edge" : "a real ruler (0 on the left line)")
            + (calRef == 2 ? " on the screen. If 20 cm" : " flat on the screen against the left line. If the right edge") + " is not on the red line, move the line.", fMid, b, CalX - U(4), U(14));
        WindowButtons(g, Width - U(14), U(14), "Back to the ruler (Esc)", delegate { EndCal(0); });
        int x = CalX;
        for (int i = 0; i < 3; i++)
        {
            if (i > 0 && RefMm[i] * calPx / RefMm[calRef] > Width - 2 * CalX) continue;    // would not fit on this screen
            int n = i;
            Button_(g, new Rectangle(x, U(54), U(270), U(40)), RefName[i], calRef == i, "", delegate { PickRef(n); }); x += U(280);
        }
        int top = U(116), bot = Height - U(84), r = CalX + (int)Math.Round(calPx);
        if (calRef == 0) bot = Math.Min(bot, top + (int)Math.Round(53.98 * calPx / 85.6));   // bank card is 85.60 x 53.98 mm
        using (SolidBrush w = new SolidBrush(Color.White)) g.FillRectangle(w, CalX, top, r - CalX, bot - top);
        g.FillRectangle(b, CalX - 2, top, 2, bot - top);          // item spans exactly the white area
        g.FillRectangle(rb, r, top, 2, bot - top);
        if (calRef == 0) { g.FillRectangle(b, CalX - 2, top - 2, r - CalX + 4, 2); g.FillRectangle(b, CalX - 2, bot, r - CalX + 4, 2); }
        g.DrawString("Drag the red line, or use Left / Right arrow keys (Shift = 10 px)", fMid, b, CalX - U(4), Height - U(60));
        int y = Height - U(64), bh = U(42);
        Button_(g, new Rectangle(Width - CalX - U(130), y, U(130), bh), "Save", true, "Use this scale (Enter)", delegate { EndCal(1); });
        Button_(g, new Rectangle(Width - CalX - U(270), y, U(130), bh), "Cancel", false, "Back to the ruler without changes (Esc)", delegate { EndCal(0); });
        Button_(g, new Rectangle(Width - CalX - U(490), y, U(210), bh), "Use automatic", false, "Go back to the size your monitor reports", delegate { EndCal(2); });
    }

    [STAThread]
    static void Main()
    {
        bool first;
        using (System.Threading.Mutex mx = new System.Threading.Mutex(true, "ScreenRuler.SingleInstance", out first))
        {
            if (first) { Application.EnableVisualStyles(); Application.Run(new Ruler()); return; }
            foreach (System.Diagnostics.Process p in System.Diagnostics.Process.GetProcessesByName("ScreenRuler"))
                if (p.MainWindowHandle != IntPtr.Zero)      // already open: bring that one forward
                { if (IsIconic(p.MainWindowHandle)) ShowWindow(p.MainWindowHandle, 9); SetForegroundWindow(p.MainWindowHandle); }
        }
    }
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
}
