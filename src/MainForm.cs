using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace RGBUnify
{
    // The main window. Split over several files:
    //   MainForm.cs          window, header (tabs + profiles), status bar, themes, shared helpers, tray, timer
    //   MainForm.Home.cs     Home tab: Lighting and My devices (simple on purpose)
    //   MainForm.Clean.cs    Clean Up tab
    //   MainForm.Settings.cs Settings tab: everyday options, language, themes, support
    //   MainForm.Advanced.cs Advanced tab: fans, device setup, RAM, engine
    public partial class MainForm : Form
    {
        static Color Bg { get { return Theme.Current.Bg; } }
        static Color Card { get { return Theme.Current.Card; } }
        static Color Card2 { get { return Theme.Current.Card2; } }
        static Color Text1 { get { return Theme.Current.Text1; } }
        static Color Text2 { get { return Theme.Current.Text2; } }
        static Color Accent { get { return Theme.Current.Accent; } }
        static Color Warn { get { return Theme.Current.Warn; } }
        static Color Good { get { return Theme.Current.Good; } }
        static Color Danger { get { return Theme.Current.Danger; } }

        readonly Settings settings;
        Profile P { get { return settings.Current; } }
        readonly Engine engine;
        NotifyIcon tray;
        bool allowShow;
        bool reallyExit;
        bool shownOnce;
        volatile bool devicesDirty = true;

        Panel content;
        readonly Dictionary<string, Control> pages = new Dictionary<string, Control>();
        readonly Dictionary<string, Button> tabButtons = new Dictionary<string, Button>();
        string currentPage = "Home";
        Label statusLabel;
        System.Windows.Forms.Timer uiTimer;
        int slowTick;

        public MainForm(bool startHidden)
        {
            settings = Settings.Load();
            Lang.Set(settings.Language);
            Theme.Current = Theme.Find(settings.Theme);
            engine = new Engine();
            ApplyProfileToEngine();
            engine.Fps = settings.Fps;
            engine.FanZoneKeys = settings.FanZones == null ? null : new HashSet<string>(settings.FanZones);
            engine.HubInCharge = settings.HubInCharge;
            engine.FanCounts = new Dictionary<string, int>(settings.ZoneFans);
            engine.DeviceBrightness = new Dictionary<string, int>(settings.DeviceBrightness);
            engine.FanTwists = new Dictionary<string, int[]>(settings.FanTwists);
            engine.RamDark = settings.RamDark;
            foreach (string k in settings.DisabledDevices) engine.DisabledKeys.Add(k);
            engine.FlowKeys = new HashSet<string>(settings.FlowDevices);
            engine.RamEnabled = settings.RamEnabled;
            engine.RamDetectBoot = settings.RamDetectBoot;
            // Saved straight away: this is what stops a second RAM scan if the app restarts in the same session.
            engine.RamDetectBootChanged += delegate { settings.RamDetectBoot = engine.RamDetectBoot; settings.Save(); };

            // Safety net: the last RAM scan never finished (the PC froze or rebooted, or the app was killed during it).
            if (settings.RamScanPending)
            {
                settings.RamEnabled = false;
                settings.RamScanPending = false;
                settings.Save();
                engine.RamEnabled = false;
                safetyMessage = "RAM lighting was switched off for safety: the last RAM scan never finished " +
                                "(the PC may have frozen or restarted during it). Your other lights carry on as normal.";
                RGBUnify.Log.Write("SAFETY: last RAM scan never finished; RAM control switched off at startup");
            }
            engine.RamScanStateChanged += delegate { settings.RamScanPending = engine.RamScanPending; settings.Save(); };
            engine.SafetyTripped += delegate (string msg)
            {
                settings.RamEnabled = engine.RamEnabled;
                settings.Save();
                if (IsHandleCreated) BeginInvoke(new Action(delegate { ShowSafetyMessage(msg); }));
            };
            engine.DevicesChanged += delegate { devicesDirty = true; };
            allowShow = !startHidden;

            Text = "RGB Unify";
            Icon = AppIcon.Create(32);
            Font = new Font("Segoe UI", 9.5f);
            ClientSize = new Size(1360, 820);
            MinimumSize = new Size(1280, 760);
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            Lang.Hook(this);

            // Started into the tray: the window isn't built until it's first opened.
            if (!startHidden) BuildUi();
            BuildTray();
            StartExtras();
            if (safetyMessage != null) tray.ShowBalloonTip(8000, Lang.T("RGB Unify safety net"), Lang.T(safetyMessage), ToolTipIcon.Warning);

            uiTimer = new System.Windows.Forms.Timer();
            uiTimer.Interval = startHidden ? 1000 : 33;
            uiTimer.Tick += OnUiTick;
            uiTimer.Start();

            engine.Start();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!allowShow)
            {
                value = false;
                if (!IsHandleCreated) CreateHandle();
            }
            base.SetVisibleCore(value);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            FirstShow();
        }

        // Opens full screen the first time (unless the user last left it smaller).
        void FirstShow()
        {
            if (shownOnce) return;
            shownOnce = true;
            if (settings.Maximized) WindowState = FormWindowState.Maximized;
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            RememberWindowState();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            RememberWindowState();
        }

        void RememberWindowState()
        {
            if (!shownOnce || WindowState == FormWindowState.Minimized || settings == null) return;
            bool max = WindowState == FormWindowState.Maximized;
            if (max != settings.Maximized) { settings.Maximized = max; SaveSoon(); }
        }

        public void ShowMain()
        {
            allowShow = true;
            if (!uiBuilt) { BuildUi(); devicesDirty = true; }
            uiTimer.Interval = 33;
            Show();
            FirstShow();
            if (WindowState == FormWindowState.Minimized) WindowState = settings.Maximized ? FormWindowState.Maximized : FormWindowState.Normal;
            Activate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!reallyExit && settings.CloseToTray && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                GoToTray();
                tray.ShowBalloonTip(2500, Lang.T("RGB Unify is still running"), Lang.T("Your lighting stays synced. Right-click the tray icon to exit."), ToolTipIcon.Info);
                return;
            }
            uiTimer.Stop();
            settings.Save();
            engine.Stop();
            // Closing the app during a RAM scan isn't a crash: don't trip the safety net at the next start.
            if (engine.RamScanPending) { engine.RamScanPending = false; settings.RamScanPending = false; }
            StopExtras();
            engine.KillEngine();
            tray.Visible = false;
            base.OnFormClosing(e);
        }

        // After a crash: save what we can and end the engine, without touching the (possibly broken) window.
        public void EmergencyStop()
        {
            try { uiTimer.Stop(); } catch { }
            try { settings.Save(); } catch { }
            try { engine.Stop(); } catch { }
            try { engine.KillEngine(); } catch { }
            try { tray.Visible = false; } catch { }
        }

        public void ExitApp()
        {
            reallyExit = true;
            Close();
        }

        // ---------- layout ----------

        // Builds every control from scratch; also used to switch themes.
        void BuildUi()
        {
            SuspendLayout();
            BackColor = Bg;
            ForeColor = Text1;

            Panel header = new Panel { Dock = DockStyle.Top, Height = 72, BackColor = Bg };
            header.Paint += PaintHeader;
            string[] tabs = { "Home", "Clean Up", "Settings", "Advanced" };
            for (int i = 0; i < tabs.Length; i++)
            {
                string n = tabs[i];
                Button b = new Button
                {
                    Text = n, Size = new Size(112, 40), Location = new Point(244 + i * 118, 16), FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI Semibold", 10.5f), Cursor = Cursors.Hand, UseMnemonic = false
                };
                b.FlatAppearance.BorderSize = 0;
                b.Click += delegate { SelectPage(n); };
                header.Controls.Add(b);
                tabButtons[n] = b;
            }
            Panel profileBar = new Panel { Dock = DockStyle.Right, Width = 530, BackColor = Bg };
            BuildProfileBar(profileBar);
            header.Controls.Add(profileBar);

            Panel status = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = Card };
            statusLabel = new Label { Dock = DockStyle.Fill, ForeColor = Text2, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(20, 0, 0, 0), AutoEllipsis = true };
            LinkLabel coffee = new LinkLabel
            {
                Text = "☕ Buy me a coffee", Dock = DockStyle.Right, Width = 170, TextAlign = ContentAlignment.MiddleCenter,
                LinkColor = Warn, ActiveLinkColor = Accent, LinkBehavior = LinkBehavior.HoverUnderline
            };
            coffee.LinkClicked += delegate { OpenInBrowser(CoffeeUrl); };
            Label version = new Label
            {
                Text = "v" + Application.ProductVersion.Replace(".0.0", ".0"), Dock = DockStyle.Right, Width = 70,
                TextAlign = ContentAlignment.MiddleRight, ForeColor = Text2
            };
            status.Controls.Add(statusLabel);
            status.Controls.Add(version);
            status.Controls.Add(coffee);
            updateLink = new LinkLabel
            {
                Dock = DockStyle.Right, Width = 170, TextAlign = ContentAlignment.MiddleCenter, Visible = UpdateTag != null,
                Text = UpdateTag != null ? "⬆ " + UpdateTag + " available" : "", LinkColor = Good, ActiveLinkColor = Accent, LinkBehavior = LinkBehavior.HoverUnderline
            };
            updateLink.LinkClicked += delegate { if (UpdateUrl != null) OpenInBrowser(UpdateUrl); };
            status.Controls.Add(updateLink);

            content = new Panel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(16, 4, 16, 16) };
            pages["Home"] = BuildHomePage();
            pages["Clean Up"] = BuildCleanPage();
            pages["Settings"] = BuildSettingsPage();
            pages["Advanced"] = BuildAdvancedPage();
            foreach (Control p in pages.Values) { p.Dock = DockStyle.Fill; p.Visible = false; content.Controls.Add(p); }

            Controls.Add(content);
            Controls.Add(status);
            Controls.Add(header);
            SelectPage(currentPage);
            UpdateEffectButtons();
            UpdateFanButton();
            UpdateProfileButtons();
            if (Lang.Current != "en") SpreadRows(this);
            ResumeLayout(true);
            uiBuilt = true;
        }

        // Translated buttons can be wider than the English ones: push the ones to their right along so they don't overlap.
        static void SpreadRows(Control parent)
        {
            foreach (Control c in parent.Controls) SpreadRows(c);
            if (parent is FlowLayoutPanel) return;
            List<Control> row = new List<Control>();
            foreach (Control c in parent.Controls) if (c is Button || c is HelpDot || c is CheckBox) row.Add(c);
            row.Sort(delegate(Control a, Control b) { return a.Left.CompareTo(b.Left); });
            for (int i = 0; i < row.Count; i++)
                for (int j = i + 1; j < row.Count; j++)
                {
                    Control a = row[i], b = row[j];
                    bool sameLine = b.Top < a.Bottom && a.Top < b.Bottom;
                    if (sameLine && b.Left < a.Right + 6 && b.Left >= a.Left) b.Left = a.Right + 6;
                }
        }

        void ApplyTheme(Theme t)
        {
            Theme.Current = t;
            settings.Theme = t.Name;
            settings.Save();
            // Throw away every control and rebuild in the new colours.
            TearDownUi();
            BuildUi();
            devicesDirty = true;
            if (statusLabel != null) statusLabel.Text = "";
        }

        bool uiBuilt;

        void TearDownUi()
        {
            uiBuilt = false;
            List<Control> old = new List<Control>();
            foreach (Control c in Controls) old.Add(c);
            Controls.Clear();
            foreach (Control c in old) c.Dispose();
            pages.Clear();
            cardBodies.Clear();
            tabButtons.Clear();
            effectButtons.Clear();
            if (helpTips != null) { helpTips.Dispose(); helpTips = null; }
            if (nameTips != null) { nameTips.Dispose(); nameTips = null; }
            // Methods the tray can still call check these for null.
            color1Btn = null; fanNowLbl = null; fanNoteLbl = null; brightSlider = speedSlider = null;
            for (int i = 0; i < profileButtons.Length; i++) profileButtons[i] = null;
            for (int i = 0; i < fanSwatches.Length; i++) fanSwatches[i] = null;
            fanZoneSignature = null;
            deviceSignature = null;
            setupSignature = null;
            homeFanLbl = null;
            gpuSignature = null;
            laptopSignature = null;
        }

        [System.Runtime.InteropServices.DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr process);

        // Closed to the tray: drop the whole window (it's rebuilt in a blink when reopened) and stop
        // the 30 fps preview timer, so a game gets back nearly all the memory and CPU the window used.
        void GoToTray()
        {
            uiTimer.Interval = 1000;
            BeginInvoke(new Action(delegate
            {
                if (Visible) return;
                TearDownUi();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                try { EmptyWorkingSet(System.Diagnostics.Process.GetCurrentProcess().Handle); } catch { }
            }));
        }

        void PaintHeader(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (Icon ic = AppIcon.Create(32)) g.DrawIcon(ic, new Rectangle(24, 20, 32, 32));
            using (Font f = new Font("Segoe UI Semibold", 18f))
            {
                RectangleF r = new RectangleF(64, 16, 170, 40);
                using (LinearGradientBrush br = new LinearGradientBrush(r, Color.FromArgb(255, 90, 140), Color.FromArgb(80, 170, 255), 0f))
                {
                    ColorBlend cb = new ColorBlend();
                    cb.Colors = new[] { Color.FromArgb(255, 95, 130), Color.FromArgb(170, 110, 255), Color.FromArgb(70, 180, 255) };
                    cb.Positions = new[] { 0f, 0.5f, 1f };
                    br.InterpolationColors = cb;
                    g.DrawString("RGB Unify", f, br, 64, 17);
                }
            }
        }

        void SelectPage(string name)
        {
            currentPage = name;
            foreach (KeyValuePair<string, Control> kv in pages) kv.Value.Visible = kv.Key == name;
            foreach (KeyValuePair<string, Button> kv in tabButtons)
            {
                bool sel = kv.Key == name;
                kv.Value.BackColor = sel ? Accent : Bg;
                kv.Value.ForeColor = sel ? Color.White : Text2;
                kv.Value.FlatAppearance.MouseOverBackColor = sel ? Accent : Card;
            }
            if (name == "Clean Up" && conflicts.Count == 0 && conflictList.Items.Count == 0) RunScan();
        }

        // ---------- building blocks ----------

        // A rounded-feel card with a title, filling its cell; the body stacks rows top to bottom and scrolls.
        FlowLayoutPanel MakeCard(Control parent, string title, string help)
        {
            Panel card = new Panel { Dock = DockStyle.Fill, BackColor = Card, Padding = new Padding(20, 14, 8, 12), Margin = new Padding(8) };
            FlowLayoutPanel body = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Card
            };
            body.Resize += delegate { FitRows(body); };
            DarkScroll(body);
            cardBodies.Add(body);
            card.Controls.Add(body);
            Panel head = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Card };
            Label t = new Label { Text = title, AutoSize = true, Location = new Point(0, 2), Font = new Font("Segoe UI Semibold", 15f), ForeColor = Text1 };
            head.Controls.Add(t);
            if (help != null)
            {
                int x = TextRenderer.MeasureText(Lang.T(title), t.Font).Width + 4;
                AddHelp(head, x, 9, help);
            }
            card.Controls.Add(head);
            parent.Controls.Add(card);
            return body;
        }

        // Stretches rows marked "stretch" to the card width (and caps wrapping rows at it).
        static void FitRows(FlowLayoutPanel body)
        {
            int w = body.ClientSize.Width - 14;
            if (w < 50) return;
            body.SuspendLayout();
            foreach (Control c in body.Controls)
            {
                // Tick boxes and radio buttons too long for the card (often translations) wrap instead of sticking out.
                if (c is CheckBox) { WrapBox((ButtonBase)c, w); continue; }
                FlowLayoutPanel group = c as FlowLayoutPanel;
                if (group != null && !"stretch".Equals(c.Tag))
                    foreach (Control k in group.Controls)
                        if (k is CheckBox || k is RadioButton) WrapBox((ButtonBase)k, w - group.Margin.Left - k.Margin.Horizontal);
                if (!"stretch".Equals(c.Tag)) continue;
                Label lab = c as Label;
                if (lab != null && lab.AutoSize) { lab.MaximumSize = new Size(w, 0); continue; }
                FlowLayoutPanel wrap = c as FlowLayoutPanel;
                if (wrap != null && wrap.AutoSize)
                {
                    wrap.MaximumSize = new Size(w, 0);
                    wrap.MinimumSize = new Size(w, 0);
                }
                else c.Width = w;
            }
            body.ResumeLayout(true);
            TidyScroll(body);
        }

        static void WrapBox(ButtonBase b, int w)
        {
            if (w < 50) return;
            b.AutoSize = true;
            if (b.PreferredSize.Width <= w) return;
            Size text = TextRenderer.MeasureText(b.Text, b.Font, new Size(w - 24, 0), TextFormatFlags.WordBreak);
            b.AutoSize = false;
            b.Size = new Size(w, text.Height + 6);
        }

        readonly List<FlowLayoutPanel> cardBodies = new List<FlowLayoutPanel>();

        // FlowLayoutPanel keeps a stale scrollbar after its rows get shorter; drop it when everything fits.
        static void TidyScroll(FlowLayoutPanel body)
        {
            if (body.IsDisposed || !body.VerticalScroll.Visible) return;
            int bottom = 0;
            foreach (Control c in body.Controls) if (c.Visible) bottom = Math.Max(bottom, c.Bottom + c.Margin.Bottom);
            if (bottom - body.AutoScrollPosition.Y <= body.ClientSize.Height)
            {
                body.AutoScroll = false;
                body.AutoScroll = true;
            }
        }

        // Section title inside a card, with an optional "?".
        Control Section(string text, string help)
        {
            Panel p = new Panel { Height = 40, Width = 300, Tag = "stretch", Margin = new Padding(0, 6, 0, 0), BackColor = Color.Transparent };
            Label l = new Label { Text = text, AutoSize = true, Location = new Point(0, 12), Font = new Font("Segoe UI Semibold", 11.5f), ForeColor = Text1, UseMnemonic = false };
            p.Controls.Add(l);
            if (help != null) AddHelp(p, TextRenderer.MeasureText(Lang.T(text), l.Font).Width + 4, 15, help);
            return p;
        }

        // A fixed-height row whose children are laid out by hand (and may anchor right to stretch).
        static Panel Row(int height)
        {
            return new Panel { Height = height, Width = 300, Tag = "stretch", Margin = new Padding(0, 2, 0, 2), BackColor = Color.Transparent };
        }

        // A row of controls that wraps onto more lines when the card is narrow.
        static FlowLayoutPanel WrapRow()
        {
            return new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Tag = "stretch", Margin = new Padding(0, 2, 0, 2), BackColor = Color.Transparent
            };
        }

        static Label Note(string text, Color color)
        {
            return new Label { Text = text, AutoSize = true, MaximumSize = new Size(600, 0), ForeColor = color, Margin = new Padding(0, 4, 0, 4), UseMnemonic = false };
        }

        static Label Small(string text, int x, int y, int w)
        {
            return new Label { Text = text, Location = new Point(x, y), Size = new Size(w, 22), ForeColor = Text2 };
        }

        static Button MakeButton(string text, int x, int y, int w, Color back)
        {
            // Translations can be longer than the English: widen rather than wrap onto two lines.
            w = Math.Max(w, TextRenderer.MeasureText(Lang.T(text), new Font("Segoe UI Semibold", 9.5f)).Width + 20);
            Button b = new Button
            {
                Text = text, Location = new Point(x, y), Size = new Size(w, 36), FlatStyle = FlatStyle.Flat, BackColor = back,
                ForeColor = back == Accent || back == Danger ? Color.White : Text1, Cursor = Cursors.Hand, Font = new Font("Segoe UI Semibold", 9.5f),
                UseMnemonic = false
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        static Button SwatchButton(int w, int h)
        {
            Button b = new Button { Size = new Size(w, h), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Margin = new Padding(0, 0, 8, 8) };
            b.FlatAppearance.BorderColor = Card2;
            b.FlatAppearance.BorderSize = 2;
            return b;
        }

        static CheckBox Check(string text, bool on)
        {
            return new CheckBox { Text = text, AutoSize = true, Checked = on, ForeColor = Text1, Cursor = Cursors.Hand, Margin = new Padding(0, 4, 0, 4) };
        }

        // Light or dark text, whichever reads better on c.
        static Color ReadableOn(Color c)
        {
            return c.R * 299 + c.G * 587 + c.B * 114 > 140000 ? Color.Black : Color.White;
        }

        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

        // Native scrollbars in the theme's darkness (Windows 10 1809+; older versions just keep the default look).
        static void DarkScroll(Control c)
        {
            string style = Theme.Current.Name == "Light" ? "Explorer" : "DarkMode_Explorer";
            c.HandleCreated += delegate { try { SetWindowTheme(c.Handle, style, null); } catch { } };
            if (c.IsHandleCreated) try { SetWindowTheme(c.Handle, style, null); } catch { }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

        // The column header of a list is its own window; theme it too, or the empty space right of the last column stays white.
        static void DarkHeader(ListView list)
        {
            const int LVM_GETHEADER = 0x101F;
            string style = Theme.Current.Name == "Light" ? "ItemsView" : "DarkMode_ItemsView";
            EventHandler apply = delegate
            {
                try { SetWindowTheme(SendMessage(list.Handle, LVM_GETHEADER, IntPtr.Zero, IntPtr.Zero), style, null); } catch { }
            };
            list.HandleCreated += apply;
            if (list.IsHandleCreated) apply(list, EventArgs.Empty);
        }

        // ---------- help "?" dots ----------

        ToolTip helpTips;

        // A small round "?" that explains the thing next to it when hovered (or clicked).
        void AddHelp(Control parent, int x, int y, string text)
        {
            if (helpTips == null)
                helpTips = new ToolTip { InitialDelay = 80, AutoPopDelay = 30000, ReshowDelay = 50, ToolTipTitle = Lang.T("How to use"), ToolTipIcon = ToolTipIcon.Info };
            HelpDot dot = new HelpDot { Location = new Point(x, y), Size = new Size(20, 20) };
            text = Lang.T(text);
            helpTips.SetToolTip(dot, text);
            dot.Click += delegate { helpTips.Show(text, dot, 24, 0, 15000); };
            parent.Controls.Add(dot);
            dot.BringToFront();
        }

        // ---------- profiles ----------

        readonly Button[] profileButtons = new Button[Settings.ProfileCount];

        void BuildProfileBar(Panel bar)
        {
            for (int i = 0; i < Settings.ProfileCount; i++)
            {
                int idx = i;
                Button b = new Button
                {
                    Size = new Size(110, 40), Location = new Point(8 + i * 116, 16), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                    Font = new Font("Segoe UI Semibold", 9.5f), UseMnemonic = false
                };
                b.FlatAppearance.BorderSize = 0;
                b.Click += delegate { SwitchProfile(idx); };
                ContextMenuStrip menu = new ContextMenuStrip(); menu.Opening += delegate { Lang.Translate(menu.Items); };
                menu.Items.Add("Rename...", null, delegate { RenameProfile(idx); });
                b.ContextMenuStrip = menu;
                bar.Controls.Add(b);
                profileButtons[i] = b;
            }
            Button rename = MakeButton("Rename", 8 + Settings.ProfileCount * 116, 16, 80, Card2);
            rename.Height = 40;
            rename.Click += delegate { RenameProfile(settings.ActiveProfile); };
            bar.Controls.Add(rename);
            AddHelp(bar, 8 + Settings.ProfileCount * 116 + 88, 26,
                "Profiles are 3 saved lighting setups. Click one to switch to it instantly.\n" +
                "Whatever you change (effect, colours, brightness, speed, fans)\n" +
                "is saved into the profile that's lit up.\n\n" +
                "Rename: click Rename, or right-click a profile.\n" +
                "You can also switch profiles from the tray icon.");
        }

        void UpdateProfileButtons()
        {
            for (int i = 0; i < Settings.ProfileCount; i++)
            {
                if (profileButtons[i] == null) return;
                bool sel = i == settings.ActiveProfile;
                profileButtons[i].Text = settings.Profiles[i].Name;
                profileButtons[i].BackColor = sel ? Accent : Card2;
                profileButtons[i].ForeColor = sel ? Color.White : Text1;
            }
            RebuildTrayProfiles();
        }

        void SwitchProfile(int idx)
        {
            if (lightsOff)
            {
                lightsOff = autoOff = false;
                if (trayLightsItem != null) trayLightsItem.Checked = false;
            }
            if (idx == settings.ActiveProfile) return;
            settings.ActiveProfile = idx;
            settings.Save();
            ApplyProfileToEngine();
            // Refresh every control that shows profile values.
            UpdateEffectButtons();
            ApplyColors();
            if (brightSlider != null)
            {
                brightSlider.Value = Math.Max(brightSlider.Minimum, Math.Min(brightSlider.Maximum, P.Brightness));
                speedSlider.Value = Math.Max(speedSlider.Minimum, Math.Min(speedSlider.Maximum, P.Speed));
            }
            UpdateFanButton();
            UpdateProfileButtons();
        }

        void ApplyProfileToEngine()
        {
            engine.Renderer.Kind = P.Effect;
            engine.Renderer.Color1 = P.Color1;
            engine.Renderer.Color2 = P.Color2;
            engine.Renderer.Brightness = P.Brightness;
            engine.Renderer.Speed = P.Speed;
            engine.FanEffect = P.FanEffect;
            engine.FanColors = P.FanColors;
        }

        void RenameProfile(int idx)
        {
            string name = AskText("Rename profile", "New name for " + settings.Profiles[idx].Name + " (up to " + Settings.MaxProfileName + " letters):",
                settings.Profiles[idx].Name, Settings.MaxProfileName);
            if (string.IsNullOrEmpty(name)) return;
            settings.Profiles[idx].Name = name;
            settings.Save();
            UpdateProfileButtons();
        }

        string AskText(string title, string prompt, string value, int maxLen)
        {
            using (Form f = new Form())
            {
                Lang.Hook(f);
                f.Text = title;
                f.BackColor = Bg; f.ForeColor = Text1; f.Font = Font;
                f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = false; f.MinimizeBox = false;
                f.StartPosition = FormStartPosition.CenterParent; f.ShowInTaskbar = false;
                f.ClientSize = new Size(380, 130);
                f.Controls.Add(new Label { Text = prompt, Location = new Point(14, 12), Size = new Size(352, 22), ForeColor = Text2 });
                TextBox box = new TextBox { Text = value, MaxLength = maxLen, Location = new Point(14, 40), Width = 352, BackColor = Card2, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle };
                f.Controls.Add(box);
                Button ok = MakeButton("Save", 166, 80, 96, Accent);
                ok.DialogResult = DialogResult.OK;
                Button cancel = MakeButton("Cancel", 270, 80, 96, Card2);
                cancel.DialogResult = DialogResult.Cancel;
                f.Controls.Add(ok); f.Controls.Add(cancel);
                f.AcceptButton = ok; f.CancelButton = cancel;
                box.SelectAll();
                return f.ShowDialog(this) == DialogResult.OK ? box.Text.Trim() : null;
            }
        }

        int saveCountdown;
        void SaveSoon() { saveCountdown = 30; }

        // ---------- tray & timers ----------

        void BuildTray()
        {
            ContextMenuStrip menu = new ContextMenuStrip(); menu.Opening += delegate { Lang.Translate(menu.Items); };
            menu.Items.Add("Open RGB Unify", null, delegate { ShowMain(); });
            menu.Items.Add(new ToolStripSeparator());
            for (int i = 0; i < Settings.ProfileCount; i++)
            {
                int idx = i;
                trayProfileItems[i] = new ToolStripMenuItem("", null, delegate { SwitchProfile(idx); });
                menu.Items.Add(trayProfileItems[i]);
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Next fan effect", null, delegate { CycleFanEffect(); });
            foreach (EffectKind k in new[] { EffectKind.RainbowWave, EffectKind.Spectrum, EffectKind.Static, EffectKind.Breathing, EffectKind.Music })
            {
                EffectKind kk = k;
                menu.Items.Add(EffectRenderer.DisplayName(k), null, delegate { SetEffect(kk); });
            }
            trayLightsItem = new ToolStripMenuItem("Lights off", null, delegate { SetLightsOff(!lightsOff, false); });
            trayLightsItem.Checked = lightsOff;
            menu.Items.Add(trayLightsItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { ExitApp(); });

            tray = new NotifyIcon { Icon = AppIcon.Create(16), Text = "RGB Unify", ContextMenuStrip = menu, Visible = true };
            tray.DoubleClick += delegate { ShowMain(); };
            RebuildTrayProfiles();
        }

        readonly ToolStripMenuItem[] trayProfileItems = new ToolStripMenuItem[Settings.ProfileCount];

        void RebuildTrayProfiles()
        {
            for (int i = 0; i < Settings.ProfileCount; i++)
            {
                if (trayProfileItems[i] == null) return;
                trayProfileItems[i].Text = settings.Profiles[i].Name;
                trayProfileItems[i].Checked = i == settings.ActiveProfile;
            }
        }

        string lastDeviceStatus;

        void OnUiTick(object sender, EventArgs e)
        {
            if (!uiBuilt)
            {
                // In the tray (timer at 1 s): only the tray tooltip and pending saves.
                if (saveCountdown > 0) { saveCountdown = 0; settings.Save(); }
                string st = engine.Status ?? "Starting...";
                string tt = Lang.T("RGB Unify – " + st);
                tray.Text = tt.Length > 63 ? "RGB Unify" : tt;
                return;
            }
            if (Visible) preview.SetColors(engine.GetPreview());

            if (saveCountdown > 0 && --saveCountdown == 0) settings.Save();

            if (++slowTick % 15 != 0) return; // twice a second
            foreach (FlowLayoutPanel b in cardBodies) TidyScroll(b);
            UpdateEffectNote();
            string status = engine.Status ?? "Starting...";
            if (statusLabel.Text != Lang.T("●  " + status)) statusLabel.Text = "●  " + status;
            statusLabel.ForeColor = status.Contains("synced") ? Good : Text2;
            string trayText = Lang.T("RGB Unify – " + status);
            tray.Text = trayText.Length > 63 ? "RGB Unify" : trayText;

            string exe = Engine.FindEngineCached();
            RefreshBanner(exe);
            settingsDlButton.Enabled = !engine.SetupBusy;
            if (slowTick % 60 == 0 || engineInfo.Text == "")
            {
                engineInfo.Text = exe == null ? "Not installed yet." : "Installed at: " + exe +
                    "\nPawnIO driver (RAM / motherboard / GPU lights): " + Lang.T(Engine.PawnIOInstalled() ? "installed" : "not installed");
                UpdateDeviceHint(exe);
                UpdateRamStatus();
            }

            if (devicesDirty || status != lastDeviceStatus)
            {
                devicesDirty = false;
                lastDeviceStatus = status;
                RebuildDevices();
                RebuildDeviceSetup();
                RefreshFanZones();
                RefreshGpus();
                RefreshLaptop();
            }
        }
    }

    // Round "?" badge for hover help.
    public class HelpDot : Control
    {
        bool hover;

        public HelpDot()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Help;
            Font = new Font("Segoe UI Semibold", 8.5f);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            Theme t = Theme.Current;
            using (SolidBrush b = new SolidBrush(hover ? t.Accent : t.Card2)) g.FillEllipse(b, r);
            TextRenderer.DrawText(g, "?", Font, r, hover ? Color.White : t.Text1, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    // A big ON/OFF switch. Click (or Space) flips it and raises Toggled.
    public class ToggleSwitch : Control
    {
        bool on, hover;
        public event EventHandler Toggled;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.Transparent;
            Size = new Size(78, 34);
            Cursor = Cursors.Hand;
            TabStop = true;
            Font = new Font("Segoe UI Semibold", 9f);
        }

        public bool On
        {
            get { return on; }
            set { if (on != value) { on = value; Invalidate(); } }
        }

        // Sets the state without raising Toggled (e.g. when a confirmation was cancelled).
        public void SetQuietly(bool value) { On = value; }

        void Flip()
        {
            On = !on;
            if (Toggled != null) Toggled(this, EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e) { base.OnClick(e); Flip(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { e.Handled = true; Flip(); }
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        static GraphicsPath Pill(RectangleF r)
        {
            GraphicsPath p = new GraphicsPath();
            float d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 90, 180);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 180);
            p.CloseFigure();
            return p;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Theme t = Theme.Current;
            RectangleF r = new RectangleF(1, 1, Width - 3, Height - 3);
            Color track = on ? t.Accent : (hover ? t.Card : t.Bg);
            using (GraphicsPath p = Pill(r))
            {
                using (SolidBrush b = new SolidBrush(track)) g.FillPath(b, p);
                using (Pen pen = new Pen(on ? t.Accent : t.Text2, Focused ? 2f : 1.5f)) g.DrawPath(pen, p);
            }
            float k = r.Height - 8;
            float kx = on ? r.Right - k - 4 : r.X + 4;
            using (SolidBrush b = new SolidBrush(on ? Color.White : t.Text2)) g.FillEllipse(b, kx, r.Y + 4, k, k);
            string text = Lang.T(on ? "ON" : "OFF");
            Rectangle tr = on ? new Rectangle((int)r.X + 6, 0, (int)(kx - r.X - 6), Height)
                              : new Rectangle((int)(kx + k), 0, (int)(r.Right - kx - k - 4), Height);
            TextRenderer.DrawText(g, text, Font, tr, on ? Color.White : t.Text2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    // Row of glowing LED dots showing exactly what the rig is displaying.
    public class PreviewStrip : Control
    {
        Rgb[] colors = new Rgb[0];

        public PreviewStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Current.Bg;
        }

        public void SetColors(Rgb[] c)
        {
            if (c.Length == colors.Length)
            {
                bool same = true;
                for (int i = 0; i < c.Length && same; i++)
                    same = c[i].R == colors[i].R && c[i].G == colors[i].G && c[i].B == colors[i].B;
                if (same) return;
            }
            colors = c;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int n = colors.Length;
            if (n == 0) return;
            float cell = (Width - 20f) / n;
            float d = Math.Min(cell * 0.72f, Height - 24);
            float cy = Height / 2f;
            for (int i = 0; i < n; i++)
            {
                Color c = colors[i].ToColor();
                float cx = 10 + cell * (i + 0.5f);
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(60, c)))
                    g.FillEllipse(glow, cx - d, cy - d, d * 2, d * 2);
                using (SolidBrush b = new SolidBrush(c))
                    g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
            }
        }
    }
}
