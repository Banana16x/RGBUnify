using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace RGBUnify
{
    // Home tab, kept simple on purpose: Lighting on the left, your devices (each with an on/off switch) on the right.
    // Everything expert (fan options, LED counts, per-device brightness, RAM, engine) lives on the Advanced tab.
    public partial class MainForm
    {
        Control BuildHomePage()
        {
            TableLayoutPanel grid = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, BackColor = Bg, Margin = new Padding(0) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            BuildLightingCard(grid);
            BuildDevicesCard(grid);
            return grid;
        }

        // ---------- Lighting ----------

        PreviewStrip preview;
        readonly Dictionary<EffectKind, Button> effectButtons = new Dictionary<EffectKind, Button>();
        Button color1Btn, color2Btn;
        Label color1Lbl, color2Lbl;
        Panel engineBanner;
        Label bannerText;
        ProgressBar dlProgress;
        Button dlButton;
        TrackBar brightSlider, speedSlider;


        void BuildLightingCard(TableLayoutPanel grid)
        {
            FlowLayoutPanel body = MakeCard(grid, "Lighting", "Everything here applies to your whole PC at once.\nIt's saved into the profile that's lit up at the top.");

            engineBanner = new Panel { Height = 100, Width = 300, Tag = "stretch", BackColor = Card2, Visible = false, Margin = new Padding(0, 0, 0, 8) };
            bannerText = new Label { Location = new Point(14, 10), Size = new Size(280, 44), ForeColor = Text1, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
            engineBanner.Controls.Add(bannerText);
            dlButton = MakeButton("Install", 14, 56, 180, Accent);
            dlButton.Click += delegate { BannerAction(); };
            engineBanner.Controls.Add(dlButton);
            dlProgress = new ProgressBar { Location = new Point(14, 68), Size = new Size(260, 12), Visible = false, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
            engineBanner.Controls.Add(dlProgress);
            body.Controls.Add(engineBanner);

            // What the whole PC is showing right now, squeezed into one row.
            preview = new PreviewStrip { Height = 56, Width = 300, Tag = "stretch", Margin = new Padding(0, 4, 0, 4), BackColor = Bg };
            body.Controls.Add(preview);

            body.Controls.Add(Section("Effect", "Pick an effect and every device that's switched on shows it at once.\n\n" +
                "Your fans follow it too, unless you gave them their own look\n(Fans below, or Advanced > Fans).\n\n" +
                "GPU Temperature: blue when cool, red when hot (NVIDIA cards).\nScreen Ambient: your lights follow the colours on your screen."));
            FlowLayoutPanel effects = WrapRow();
            EffectKind[] kinds = {
                EffectKind.RainbowWave, EffectKind.Spectrum, EffectKind.Static, EffectKind.Breathing, EffectKind.ColorWave,
                EffectKind.Comet, EffectKind.Starlight, EffectKind.Music, EffectKind.Temperature, EffectKind.Screen, EffectKind.Off
            };
            foreach (EffectKind kind in kinds)
            {
                EffectKind k = kind;
                Button b = new Button
                {
                    Text = EffectRenderer.DisplayName(k), Size = new Size(150, 52), FlatStyle = FlatStyle.Flat, Margin = new Padding(0, 0, 8, 8),
                    BackColor = Card2, ForeColor = Text1, Cursor = Cursors.Hand, Font = new Font("Segoe UI Semibold", 10f)
                };
                b.FlatAppearance.BorderSize = 0;
                b.Click += delegate { SetEffect(k); };
                effectButtons[k] = b;
                effects.Controls.Add(b);
            }
            body.Controls.Add(effects);
            effectNote = Note("", Text2);
            effectNote.Tag = "stretch";
            effectNote.Visible = false;
            body.Controls.Add(effectNote);

            body.Controls.Add(Section("Colours", "Main and Second are the colours the effect uses.\nClick a big swatch to pick any colour.\n\n" +
                "Quick picks (the small swatches): left-click sets Main,\nright-click sets Second."));
            // Main and Second on the left, quick picks next to them (wrapping underneath when the window is narrow).
            FlowLayoutPanel colors = WrapRow();
            Panel mainPair = new Panel { Size = new Size(172, 72), BackColor = Color.Transparent, Margin = new Padding(0, 0, 16, 4) };
            color1Lbl = Small("Main", 0, 0, 84);
            color1Btn = SwatchButton(70, 44);
            color1Btn.Location = new Point(0, 24);
            color1Btn.Click += delegate { PickColor(true); };
            color2Lbl = Small("Second", 86, 0, 84);
            color2Btn = SwatchButton(70, 44);
            color2Btn.Location = new Point(86, 24);
            color2Btn.Click += delegate { PickColor(false); };
            mainPair.Controls.Add(color1Lbl); mainPair.Controls.Add(color1Btn); mainPair.Controls.Add(color2Lbl); mainPair.Controls.Add(color2Btn);
            colors.Controls.Add(mainPair);
            // Two rows of five small swatches, level with the big ones.
            FlowLayoutPanel quick = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Size = new Size(5 * 36, 72),
                BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 4)
            };
            Color[] presets = {
                Color.FromArgb(255, 0, 0), Color.FromArgb(255, 90, 0), Color.FromArgb(255, 200, 0), Color.FromArgb(0, 255, 60),
                Color.FromArgb(0, 230, 200), Color.FromArgb(0, 120, 255), Color.FromArgb(120, 0, 255), Color.FromArgb(255, 0, 170),
                Color.FromArgb(255, 255, 255), Color.FromArgb(255, 170, 80)
            };
            foreach (Color preset in presets)
            {
                Color c = preset;
                Button s = SwatchButton(30, 30);
                s.Margin = new Padding(0, 0, 6, 6);
                s.BackColor = c;
                s.MouseUp += delegate (object o, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Right) P.Color2 = Rgb.FromColor(c); else P.Color1 = Rgb.FromColor(c);
                    ApplyColors();
                };
                quick.Controls.Add(s);
            }
            colors.Controls.Add(quick);
            body.Controls.Add(colors);

            // Brightness and speed side by side.
            body.Controls.Add(Section("Brightness and speed", "Brightness: how bright everything is.\nSpeed: how fast the effect moves."));
            TableLayoutPanel sliders = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Height = 54, Width = 300, Tag = "stretch", BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 2) };
            sliders.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            sliders.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            sliders.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            brightSlider = SliderCell(sliders, "Brightness", 0, 100, P.Brightness);
            brightSlider.ValueChanged += delegate { P.Brightness = brightSlider.Value; engine.Renderer.Brightness = brightSlider.Value; SaveSoon(); };
            speedSlider = SliderCell(sliders, "Speed", 1, 10, P.Speed);
            speedSlider.ValueChanged += delegate { P.Speed = speedSlider.Value; engine.Renderer.Speed = speedSlider.Value; SaveSoon(); };
            body.Controls.Add(sliders);

            // The fan button, like the one on a fan hub. Everything else about fans is on the Advanced tab.
            body.Controls.Add(Section("Fans", "Next fan effect: works like the button on a fan hub. Every click\nswitches the fans to the next look.\n" +
                "Follow Lighting: fans show the same effect as everything else.\n\n" +
                "More fan options (each fan its own colour, line up fans, fan headers,\nfan hubs) are on the Advanced tab."));
            Panel fanRow = Row(46);
            homeFanBtn = MakeButton("Next fan effect  ►", 0, 2, 190, Accent);
            homeFanBtn.Height = 40;
            homeFanBtn.Click += delegate { CycleFanEffect(); };
            homeFollowBtn = MakeButton("Follow Lighting", homeFanBtn.Right + 8, 2, 150, Card2);
            homeFollowBtn.Height = 40;
            homeFollowBtn.Click += delegate { SetFanEffect(null); };
            homeFanLbl = new Label { Location = new Point(homeFollowBtn.Right + 14, 12), AutoSize = true, ForeColor = Text2, UseMnemonic = false };
            fanRow.Controls.Add(homeFanBtn); fanRow.Controls.Add(homeFollowBtn); fanRow.Controls.Add(homeFanLbl);
            body.Controls.Add(fanRow);

            ApplyColors();
        }

        Button homeFanBtn, homeFollowBtn;
        Label homeFanLbl;

        void UpdateHomeFans()
        {
            if (homeFanLbl == null || homeFanLbl.IsDisposed) return;
            homeFanLbl.Text = "Now: " + (P.FanEffect.HasValue ? EffectRenderer.DisplayName(P.FanEffect.Value) : "Following Lighting");
            homeFanBtn.BackColor = settings.HubInCharge ? Card2 : Accent;
            homeFanBtn.ForeColor = settings.HubInCharge ? Text1 : Color.White;
            homeFollowBtn.BackColor = P.FanEffect.HasValue ? Card2 : Accent;
            homeFollowBtn.ForeColor = P.FanEffect.HasValue ? Text1 : Color.White;
        }

        // A label and a slider filling one cell of the brightness/speed row.
        TrackBar SliderCell(TableLayoutPanel row, string label, int min, int max, int val)
        {
            Panel cell = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = new Padding(0, 0, 16, 0) };
            cell.Controls.Add(new Label { Text = label, Location = new Point(0, 0), AutoSize = true, ForeColor = Text2 });
            TrackBar t = new TrackBar
            {
                Location = new Point(0, 20), Width = 200, Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, val)),
                TickStyle = TickStyle.None, BackColor = Card
            };
            cell.Controls.Add(t);
            row.Controls.Add(cell);
            cell.Resize += delegate { if (cell.Width > 40) t.Width = cell.Width; };
            return t;
        }

        Label effectNote;

        // Live info for effects that read something: the GPU temperature, or what Screen Ambient needs.
        void UpdateEffectNote()
        {
            if (effectNote == null || effectNote.IsDisposed) return;
            string text = null;
            bool temp = P.Effect == EffectKind.Temperature || P.FanEffect == EffectKind.Temperature;
            bool screen = P.Effect == EffectKind.Screen || P.FanEffect == EffectKind.Screen;
            if (temp)
                text = double.IsNaN(engine.GpuTemp)
                    ? (GpuTemperature.Available ? "Reading the GPU temperature..." : "GPU Temperature needs an NVIDIA graphics card (it reads the NVIDIA driver). Lights stay dim until then.")
                    : "GPU: " + Math.Round(engine.GpuTemp) + " °C. Blue at " + EffectRenderer.TempCool + " °C or cooler, red at " + EffectRenderer.TempHot + " °C or hotter.";
            if (screen)
                text = (text == null ? "" : text + "\n") +
                       "Screen Ambient follows the colours on your main screen (left to right). It uses a little more CPU while on. " +
                       "Games in exclusive fullscreen may not be picked up: borderless / windowed works best.";
            effectNote.Visible = text != null;
            if (text != null && effectNote.Text != Lang.T(text)) effectNote.Text = text;
        }

        void SetEffect(EffectKind k)
        {
            LightsBackOn();
            P.Effect = k;
            engine.Renderer.Kind = k;
            // The effect is for the whole PC: fans with their own look come back in line unless told to keep it.
            if (P.FanEffect.HasValue && !settings.KeepFanLook)
            {
                SetFanEffect(null);
                ShowFanNote("Fans now follow the Lighting effect again.");
            }
            UpdateEffectButtons();
            settings.Save();
        }

        void UpdateEffectButtons()
        {
            if (color1Btn == null) return;
            foreach (KeyValuePair<EffectKind, Button> kv in effectButtons)
            {
                bool sel = kv.Key == P.Effect;
                kv.Value.BackColor = sel ? Accent : Card2;
                kv.Value.ForeColor = sel ? Color.White : Text1;
            }
            bool c1 = EffectRenderer.UsesColor1(P.Effect), c2 = EffectRenderer.UsesColor2(P.Effect);
            color1Btn.Enabled = c1; color1Lbl.ForeColor = c1 ? Text2 : Card2;
            color2Btn.Enabled = c2; color2Lbl.ForeColor = c2 ? Text2 : Card2;
        }

        void PickColor(bool first)
        {
            using (ColorDialog d = new ColorDialog { FullOpen = true, Color = (first ? P.Color1 : P.Color2).ToColor() })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                if (first) P.Color1 = Rgb.FromColor(d.Color); else P.Color2 = Rgb.FromColor(d.Color);
                ApplyColors();
            }
        }

        void ApplyColors()
        {
            engine.Renderer.Color1 = P.Color1;
            engine.Renderer.Color2 = P.Color2;
            if (color1Btn == null) return;
            color1Btn.BackColor = P.Color1.ToColor();
            color2Btn.BackColor = P.Color2.ToColor();
            SaveSoon();
        }

        void BannerAction()
        {
            if (Engine.FindEngineCached() == null) engine.BeginInstallEngine();
            else engine.BeginInstallPawnIO();
        }

        // One banner (top of the Lighting card) walks through setup: engine download, then the PawnIO driver.
        void RefreshBanner(string exe)
        {
            bool needPawn = exe != null && !Engine.PawnIOInstalled();
            string text = null, button = null;
            if (engine.SetupBusy)
            {
                text = engine.SetupTask + "... " + (engine.DownloadPercent >= 0 ? engine.DownloadPercent + "%" : "") +
                       "\nThis only happens once. Your lights will start as soon as it's done.";
            }
            else if (exe == null)
            {
                text = (engine.SetupError ?? "The RGB engine isn't installed yet.") + "\nRGB Unify needs it (OpenRGB, ~22 MB) to talk to your hardware.";
                button = "Try again";
            }
            else if (needPawn)
            {
                text = "Install the PawnIO driver so motherboard, graphics card and RAM lights can be found.\n" +
                       (engine.SetupError ?? "It's free, signed, and the official driver OpenRGB uses. Takes a few seconds.");
                button = "Install PawnIO";
            }
            engineBanner.Visible = text != null;
            if (text == null) return;
            if (bannerText.Text != Lang.T(text)) bannerText.Text = text;
            dlButton.Visible = button != null;
            if (button != null) dlButton.Text = button;
            dlProgress.Visible = engine.SetupBusy;
            if (engine.SetupBusy) dlProgress.Value = Math.Max(0, Math.Min(100, engine.DownloadPercent));
        }

        // ---------- My devices ----------

        FlowLayoutPanel deviceList;
        Label pawnHint;
        string deviceSignature;
        ToolTip nameTips;

        void BuildDevicesCard(TableLayoutPanel grid)
        {
            FlowLayoutPanel body = MakeCard(grid, "My devices",
                "Every RGB device RGB Unify found, with a simple name.\n" +
                "Hover the ? next to a name to see its full name.\n\n" +
                "• ON: RGB Unify controls its lights.\n" +
                "• OFF: RGB Unify leaves it alone, so its own app\n" +
                "  (e.g. Glorious Core for a Glorious mouse) can control it.\n" +
                "• Identify: flashes that device white so you can see which one it is.\n\n" +
                "LED counts, per-device brightness and fan headers are on the Advanced tab.");

            pawnHint = Note("", Warn);
            pawnHint.Tag = "stretch";
            pawnHint.Cursor = Cursors.Hand;
            pawnHint.Visible = false;
            pawnHint.Click += delegate { if (!Engine.PawnIOInstalled()) engine.BeginInstallPawnIO(); };
            body.Controls.Add(pawnHint);

            deviceList = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Tag = "stretch", BackColor = Color.Transparent, Margin = new Padding(0, 4, 0, 0)
            };
            // Rows size their text to the column width, so a new width means rebuilding them.
            int lastWidth = 0;
            deviceList.SizeChanged += delegate
            {
                if (deviceList.Width == lastWidth) return;
                lastWidth = deviceList.Width;
                deviceSignature = null;
                devicesDirty = true;
            };
            body.Controls.Add(deviceList);

            Panel bottom = Row(48);
            Button rescan = MakeButton("Rescan hardware", 0, 8, 170, Card2);
            rescan.Click += delegate { StartRescan(); };
            bottom.Controls.Add(rescan);
            body.Controls.Add(bottom);
            Label missing = Note("Something missing? Close other RGB apps (Clean Up tab), then click Rescan hardware.", Text2);
            missing.Tag = "stretch";
            body.Controls.Add(missing);
        }

        void StartRescan()
        {
            engine.Rescan();
            deviceSignature = null;
            setupSignature = null;
            if (deviceList == null || deviceList.IsDisposed) return;
            deviceList.Controls.Clear();
            deviceList.Controls.Add(Note("Rescanning... this can take up to 30 seconds.", Text2));
        }

        // Motherboard first, then RAM, graphics card, coolers, strips, keyboard, mouse... (OpenRGB's device type order).
        static List<RgbDevice> DisplayOrder(List<RgbDevice> list)
        {
            List<RgbDevice> sorted = new List<RgbDevice>(list);
            // List.Sort isn't stable: ties keep the engine's own order.
            sorted.Sort(delegate (RgbDevice a, RgbDevice b)
            {
                int c = a.Type.CompareTo(b.Type);
                return c != 0 ? c : a.Index.CompareTo(b.Index);
            });
            return sorted;
        }

        static string TypeText(RgbDevice d)
        {
            string type = Lang.T("type:" + d.TypeName);
            return type.StartsWith("type:") ? d.TypeName : type;
        }

        // ARGB headers still at 0 LEDs: whatever is plugged in there stays dark until the count is set.
        static List<string> UnsetZones(RgbDevice d)
        {
            List<string> unset = new List<string>();
            foreach (RgbZone z in d.Zones)
                if (z.LedsMin != z.LedsMax && z.LedsCount == 0) unset.Add(ZoneLabel(z.Name));
            return unset;
        }

        // A device's simple name, with a "?" after it whose tooltip gives the full name.
        void AddDeviceName(Panel parent, RgbDevice d, List<RgbDevice> all, int x, int y, float size, int maxW)
        {
            AddNameWithDetails(parent, DeviceNames.Friendly(d, all), DeviceNames.Details(d), x, y, size, maxW);
        }

        void AddNameWithDetails(Panel parent, string name, string details, int x, int y, float size, int maxW)
        {
            Font f = new Font("Segoe UI Semibold", size);
            int h = f.Height + 4;
            int w = Math.Min(Math.Max(40, maxW - 28), TextRenderer.MeasureText(Lang.T(name), f).Width + 4);
            Label l = new Label { Text = name, Location = new Point(x, y), Size = new Size(w, h), Font = f, ForeColor = Text1, AutoEllipsis = true, UseMnemonic = false };
            parent.Controls.Add(l);
            if (nameTips == null) nameTips = new ToolTip { InitialDelay = 80, AutoPopDelay = 30000, ReshowDelay = 50 };
            HelpDot dot = new HelpDot { Location = new Point(x + w + 2, y + (h - 20) / 2), Size = new Size(20, 20) };
            string text = Lang.T(details);
            nameTips.SetToolTip(dot, text);
            nameTips.SetToolTip(l, text);
            dot.Click += delegate { nameTips.Show(text, dot, 24, 0, 15000); };
            parent.Controls.Add(dot);
            dot.BringToFront();
        }

        void RebuildDevices()
        {
            List<RgbDevice> list = DisplayOrder(engine.Devices);
            string st = engine.Status ?? "";
            bool hasRam = false;
            foreach (RgbDevice d in list) if (d.TypeName == "RAM") hasRam = true;
            string ramState = hasRam || list.Count == 0 ? null : RamRowState();
            // Skip rebuilding (and the flicker) when nothing visible changed.
            string sig = (list.Count == 0 ? "empty:" + st : "") + "|ram:" + ramState + "|" + SystemInfo.Ready + "|";
            foreach (RgbDevice d in list) sig += d.Key + "|" + engine.IsEnabled(d) + "|" + UnsetZones(d).Count + ";";
            if (sig == deviceSignature) return;
            deviceSignature = sig;

            deviceList.SuspendLayout();
            deviceList.Controls.Clear();
            if (list.Count == 0)
            {
                string msg;
                if (Engine.FindEngineCached() == null || engine.SetupBusy)
                    msg = "Setting up... devices will appear here automatically.";
                else if (st == "No RGB devices found")
                    msg = "Scan finished: no controllable RGB hardware was found.\n\n" +
                        (Engine.PawnIOInstalled() ? "" : "•  Install the PawnIO driver (yellow link above).\n") +
                        "•  Close or remove other RGB apps (Clean Up tab).\n" +
                        "•  Plug fans/strips into a motherboard RGB header or controller.\n" +
                        "•  Laptops usually have no controllable RGB.";
                else
                    msg = "Scanning for RGB hardware... this usually takes a few seconds.";
                Label l = Note(msg, Text2);
                l.MaximumSize = new Size(Math.Max(200, deviceList.Width), 0);
                deviceList.Controls.Add(l);
            }
            bool ramShown = false;
            foreach (RgbDevice d in list)
            {
                // While no RAM sticks are listed, a RAM row stands where they would be (after the motherboard).
                if (ramState != null && !ramShown && d.Type > 1) { deviceList.Controls.Add(RamRow(ramState)); ramShown = true; }
                deviceList.Controls.Add(DeviceRow(d, list));
            }
            if (ramState != null && !ramShown) deviceList.Controls.Add(RamRow(ramState));
            deviceList.ResumeLayout(true);
        }

        Panel NewDeviceRow(out int w)
        {
            w = Math.Max(300, deviceList.Width);
            return new Panel { Width = w, Height = 74, BackColor = Card2, Margin = new Padding(0, 0, 0, 8) };
        }

        Control DeviceRow(RgbDevice d, List<RgbDevice> all)
        {
            int w;
            Panel row = NewDeviceRow(out w);
            bool on = engine.IsEnabled(d);
            ToggleSwitch sw = new ToggleSwitch { Location = new Point(16, 20), On = on };
            sw.Toggled += delegate { SetDeviceOn(d, sw.On); };
            row.Controls.Add(sw);
            AddDeviceName(row, d, all, 110, 12, 12f, w - 110 - 124);
            string sub = on ? TypeText(d) + "  •  synced" : "Off  •  " + (d.TypeName == "RAM" ? "left alone" : "its own app is in charge");
            row.Controls.Add(new Label
            {
                Text = sub, Location = new Point(110, 44), Size = new Size(w - 110 - 124, 20), ForeColor = Text2, AutoEllipsis = true, UseMnemonic = false,
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
            });
            if (on)
            {
                Button id = MakeButton("Identify", w - 112, 19, 96, Card);
                id.Left = w - 16 - id.Width;
                id.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                id.Click += delegate { engine.Identify(d); };
                row.Controls.Add(id);
            }
            List<string> unset = UnsetZones(d);
            if (on && unset.Count > 0)
            {
                Label warn = new Label
                {
                    Text = string.Join(", ", unset.ToArray()) + (unset.Count == 1 ? " has" : " have") + " 0 LEDs set, so anything plugged in there stays dark. Click Set LED count.",
                    Location = new Point(110, 72), AutoSize = true, MaximumSize = new Size(w - 126, 0), ForeColor = Warn, UseMnemonic = false
                };
                warn.AutoSize = false;
                warn.Size = new Size(w - 126, WrappedHeight(warn.Text, Font, w - 126));
                row.Controls.Add(warn);
                Button sz = MakeButton("Set LED count", 110, warn.Bottom + 8, 140, Accent);
                sz.Click += delegate { ShowZoneDialog(d); };
                row.Controls.Add(sz);
                row.Height = sz.Bottom + 14;
            }
            return row;
        }

        // Height of text wrapped to a width, in the language shown. Pass the window's font: a row isn't in the window yet
        // while it's built, so its labels still have the default font.
        static int WrappedHeight(string text, Font f, int width)
        {
            return TextRenderer.MeasureText(Lang.T(text), f, new Size(Math.Max(50, width), 0), TextFormatFlags.WordBreak).Height + 2;
        }

        void SetDeviceOn(RgbDevice d, bool on)
        {
            engine.SetEnabled(d, on);
            settings.DisabledDevices = new List<string>(engine.DisabledKeys);
            settings.Save();
            devicesDirty = true;
        }

        // What the RAM row says while no RAM sticks are listed, or null for no RAM row (laptops, or not known yet).
        string RamRowState()
        {
            if (!SystemInfo.Ready || SystemInfo.IsLaptop) return null;
            if (!settings.RamEnabled) return "off";
            if (!Engine.PawnIOInstalled()) return "pawnio";
            if (engine.RamDetectionThisRun) return engine.DetectionDone ? "notfound" : "scanning";
            if (engine.RamWaitingForReboot) return "waiting";
            return "next";
        }

        Control RamRow(string state)
        {
            int w;
            Panel row = NewDeviceRow(out w);
            ToggleSwitch sw = new ToggleSwitch { Location = new Point(16, 20), On = settings.RamEnabled };
            sw.Toggled += delegate
            {
                // Turning RAM on goes through the risk warning; if that's cancelled, the switch goes back.
                bool now = SetRamControl(sw.On);
                if (now != sw.On) sw.SetQuietly(now);
            };
            row.Controls.Add(sw);
            AddNameWithDetails(row, "RAM sticks", DeviceNames.RamDetails(null), 110, 12, 12f, w - 124);
            string sub;
            Color c = Text2;
            switch (state)
            {
                case "off": sub = "Off  •  RGB Unify doesn't touch the RAM (safest). Switch on to scan for it."; break;
                case "pawnio": sub = "Needs the PawnIO driver first (see the yellow note above)."; c = Warn; break;
                case "scanning": sub = "Scanning for RAM..."; break;
                case "notfound": sub = "No RGB RAM was found."; c = Warn; break;
                case "waiting": sub = "RAM is scanned once each time the PC is switched on, and that's been used up. It shows up again the next time you switch the PC on or restart it."; break;
                default: sub = "Not scanned yet. Click Rescan hardware to scan for it now."; break;
            }
            Label s = new Label { Text = sub, Location = new Point(110, 44), ForeColor = c, UseMnemonic = false };
            s.Size = new Size(w - 126, WrappedHeight(sub, Font, w - 126));
            row.Controls.Add(s);
            row.Height = Math.Max(row.Height, s.Bottom + 12);
            return row;
        }

        void UpdateDeviceHint(string exe)
        {
            string text = null;
            if (exe != null && !Engine.PawnIOInstalled() && !engine.SetupBusy)
                text = "RAM, motherboard or graphics card lights missing? Click here to install the PawnIO driver they need.";
            pawnHint.Visible = text != null;
            if (text != null && pawnHint.Text != Lang.T(text)) pawnHint.Text = text;
        }

    }
}
