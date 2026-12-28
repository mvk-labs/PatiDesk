using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PatiDesk;

public sealed class SettingsForm : Form
{
    private readonly PatiSettings _settings;
    private readonly MultiMonitorWorldHost? _world;
    private readonly GlobalHotkeys? _hotkeys;
    private readonly Action _onChanged;
    private int _editingCatIdx;
    private float _previewTime;
    private readonly System.Windows.Forms.Timer _previewTimer;
    private readonly System.Windows.Forms.Timer _saveDebounceTimer;
    private readonly ToolTip _footTip = new();
    private bool _loadingUi;

    private DarkTabBar? _tabBar;
    private readonly List<Panel> _pages = new();

    private Panel? _previewCanvas;
    private ThemedScrollPanel? _behaviorScroll;
    private readonly List<PropPreviewCard> _propCards = new();
    private readonly List<AccessoryPreviewTile> _accTiles = new();
    private readonly List<SelectableChip> _modeChips = new();
    private readonly List<SelectableChip> _laserChips = new();
    private readonly List<SelectableChip> _seasonChips = new();
    private readonly List<SelectableChip> _snowIntChips = new();
    private readonly List<SelectableChip> _switchChips = new();
    private readonly List<SelectableChip> _edgeChips = new();
    private readonly List<SelectableChip> _restChips = new();
    private readonly List<SelectableChip> _durChips = new();
    private readonly List<BehaviorDemoCanvas> _demos = new();
    private AccentSlider? _trkEdge;
    private Label? _lblEdge;
    private EdgePreferenceBar? _edgeBar;
    private AccentSlider? _trkRest;
    private Label? _lblRest;
    private RestBalanceBar? _restBar;
    private DarkComboBox? _cmbSlot, _cmbBreed, _cmbSoundPack, _cmbAmbientFreq, _cmbTheme, _cmbFps;
    private static readonly SeasonTheme[] SeasonMenuOrder =
    {
        SeasonTheme.Off, SeasonTheme.Auto, SeasonTheme.Winter, SeasonTheme.Spring, SeasonTheme.Summer, SeasonTheme.Autumn
    };
    private static readonly (string Label, bool On, int Min, int Max)[] SwitchPresets =
    {
        ("Kapalı", false, 20, 45),
        ("10–20 sn", true, 10, 20),
        ("20–45 sn", true, 20, 45),
        ("45–90 sn", true, 45, 90),
        ("90–180 sn", true, 90, 180)
    };
    private DarkButton? _btnSeasonToggle;
    private SeasonTheme _lastActiveSeason = SeasonTheme.Auto;
    private DarkTextBox? _txtName;
    private AccentSlider? _trkCount, _trkSpeed, _trkOpacity, _trkVol;
    private Label? _lblCount, _lblSpeed, _lblOpacity, _lblVol;
    private readonly List<(string DeviceName, bool IsPrimary, AccentSlider Slider, Label ValueLabel)> _screenScaleRows = new();
    private DarkComboBox? _cmbScaleScreen;
    private string? _selectedScaleDevice;
    private DarkSwitch? _chkNames, _chkShadow, _chkWinJump, _chkIconJump, _chkCatsPlay, _chkMiniLadder, _chkLook, _chkHover, _chkFollowAlways, _chkAutoLaser;
    private DarkSwitch? _chkCactus, _chkCoffee, _chkYarn, _chkBowl, _chkPlant, _chkLamp, _chkLockProps, _chkPropGravity;
    private DarkSwitch? _chkSound, _chkAmbientSound, _chkFullscreen, _chkAllMonitors, _chkHotkeys, _chkAutostart, _chkHidden, _chkPaused;

    public SettingsForm(PatiSettings settings, MultiMonitorWorldHost? world, Action onChanged, GlobalHotkeys? hotkeys = null)
    {
        _settings = settings;
        _world = world;
        _hotkeys = hotkeys;
        _onChanged = onChanged;

        Text = "PatiDesk — Masaüstü Kedisi Stüdyosu";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(800, 704);
        MinimumSize = new Size(760, 660);
        BackColor = PatiTheme.BgWindow;
        ForeColor = PatiTheme.TextMain;
        Font = new Font("Segoe UI", 9.5f);
        try { Icon = IconBuilder.CreateTrayIcon(32); } catch { }

        _saveDebounceTimer = new System.Windows.Forms.Timer { Interval = 220 };
        _saveDebounceTimer.Tick += (_, _) =>
        {
            _saveDebounceTimer.Stop();
            _settings.Save();
        };

        BuildLayout();
        LoadFromSettings();

        _previewTimer = new System.Windows.Forms.Timer { Interval = 33 };
        _previewTimer.Tick += (_, _) =>
        {
            _previewTime += 0.033f;
            if (!_loadingUi)
            {
                foreach (var row in _screenScaleRows)
                {
                    string dev = _cmbScaleScreen is not null ? (_selectedScaleDevice ?? row.DeviceName) : row.DeviceName;
                    int target = (int)Math.Clamp(_settings.GetScaleForMonitor(dev), 55, 180);
                    if (Math.Abs(target - row.Slider.Value) >= 1)
                    {
                        _loadingUi = true;
                        row.Slider.Value = target;
                        row.ValueLabel.Text = $"%{target}";
                        _loadingUi = false;
                    }
                }
            }
            _previewCanvas?.Invalidate();
            if (_tabBar?.ActiveIndex == 1 && Visible)
            {
                foreach (var d in _demos) d.AdvanceTime(0.033f);
            }
            else if (_tabBar?.ActiveIndex == 2 && Visible)
            {
                foreach (var pc in _propCards) pc.AdvanceTime(0.033f);
            }
        };
        _previewTimer.Start();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        PatiTheme.ApplyDarkTitleBar(Handle);
    }

    public void SelectTabForAudit(int index)
    {
        if (_tabBar is not null)
        {
            _tabBar.ActiveIndex = index;
            ShowPage(index);
        }
    }

    public void ScrollBehaviorPageForAudit(int scrollY)
    {
        _behaviorScroll?.SetScrollY(scrollY);
    }

    public void TickDemosForAudit(float elapsedSec)
    {
        foreach (var d in _demos) d.AdvanceTime(elapsedSec);
    }

    private void BuildLayout()
    {
        // Dark header bar
        var header = new Panel { Tag = "header", Dock = DockStyle.Top, Height = 72, BackColor = PatiTheme.BgHeader, Padding = new Padding(18, 10, 18, 8) };
        var title = new Label
        {
            Tag = "accent",
            Text = "PatiDesk · Masaüstü Kedisi Stüdyosu",
            Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
            ForeColor = PatiTheme.Accent,
            AutoSize = true,
            Location = new Point(18, 11)
        };
        var sub = new Label
        {
            Tag = "muted",
            Text = "Tüm ayarlar anında uygulanır ve otomatik kaydedilir",
            Font = new Font("Segoe UI", 9.0f),
            ForeColor = PatiTheme.TextMuted,
            AutoSize = true,
            Location = new Point(20, 44)
        };
        header.Controls.Add(title);
        header.Controls.Add(sub);

        // Cohesive dark segmented tab bar (zero classic white TabControl borders!)
        _tabBar = new DarkTabBar("Kedilerim", "Davranış & Oyun", "Dekorlar", "Sistem") { Dock = DockStyle.Top };
        _tabBar.ActiveIndexChanged += (_, idx) => ShowPage(idx);

        // Content host panel
        var contentHost = new Panel { Dock = DockStyle.Fill, BackColor = PatiTheme.BgWindow };
        _pages.Add(BuildCatsPage());
        _pages.Add(BuildBehaviorPage());
        _pages.Add(BuildPropsPage());
        _pages.Add(BuildSystemPage());
        foreach (var p in _pages)
        {
            p.Dock = DockStyle.Fill;
            p.BackColor = PatiTheme.BgWindow;
            contentHost.Controls.Add(p);
        }
        ShowPage(0);

        // Dark bottom quick-action strip
        var footer = new Panel { Tag = "header", Dock = DockStyle.Bottom, Height = 58, BackColor = PatiTheme.BgHeader, Padding = new Padding(16, 12, 16, 10) };
        var fTopLine = new Panel { Tag = "border", Dock = DockStyle.Bottom, Height = 1, BackColor = PatiTheme.Border };
        var flow = new FlowLayoutPanel { Tag = "header", Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = PatiTheme.BgHeader };
        flow.Controls.Add(MakeBtn("Tümünü Çağır", (_, _) => _world?.SummonAllCats(), accent: true));
        flow.Controls.Add(MakeBtn("Sev (Kalp!)", (_, _) => _world?.PetAllCats()));
        flow.Controls.Add(MakeBtn("Zıplat", (_, _) => _world?.JumpAllCats()));
        flow.Controls.Add(MakeBtn("Uyut", (_, _) => _world?.ToggleSleepAllCats()));
        flow.Controls.Add(MakeBtn("Yumak At", (_, _) => _world?.ThrowYarnBall()));
        var btnFootShrink = MakeBtn("Küçült −", (_, _) => AdjustScaleUi(-10f));
        var btnFootGrow = MakeBtn("Büyüt +", (_, _) => AdjustScaleUi(10f));
        _footTip.SetToolTip(btnFootShrink, "Bu pencerenin bulunduğu ekranın kedilerini küçültür");
        _footTip.SetToolTip(btnFootGrow, "Bu pencerenin bulunduğu ekranın kedilerini büyütür");
        flow.Controls.Add(btnFootShrink);
        flow.Controls.Add(btnFootGrow);
        footer.Controls.Add(flow);

        Controls.Add(contentHost);
        Controls.Add(_tabBar);
        Controls.Add(fTopLine);
        Controls.Add(footer);
        Controls.Add(header);
    }

    private void ShowPage(int idx)
    {
        for (int i = 0; i < _pages.Count; i++)
            _pages[i].Visible = (i == idx);
    }

    private Panel BuildCatsPage()
    {
        var page = new Panel();
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(18, 16, 18, 14), BackColor = PatiTheme.BgWindow };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 252));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Left: animated live cat preview card
        var prevCard = new RoundedCardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 16, 0), Padding = new Padding(14) };
        var lblPrev = new Label { Tag = "accent2", Text = "Canlı Önizleme", ForeColor = PatiTheme.Accent2, Font = new Font("Segoe UI", 10.2f, FontStyle.Bold), Dock = DockStyle.Top, Height = 28, BackColor = PatiTheme.BgCard };
        _previewCanvas = new DoubleBufferedPanel { Dock = DockStyle.Fill, BackColor = PatiTheme.BgControl };
        _previewCanvas.Paint += PaintPreviewCat;
        var spacer = new Panel { Tag = "card", Dock = DockStyle.Bottom, Height = 12, BackColor = PatiTheme.BgCard };
        var btnRand = MakeBtn("Rastgele Kedi Oluştur", (_, _) => RandomizeCurrentCat(), accent: true);
        btnRand.Dock = DockStyle.Bottom;
        btnRand.Height = 36;
        prevCard.Controls.Add(_previewCanvas);
        prevCard.Controls.Add(spacer);
        prevCard.Controls.Add(btnRand);
        prevCard.Controls.Add(lblPrev);
        root.Controls.Add(prevCard, 0, 0);

        // Right: controls (sized cleanly so zero scrollbars ever appear!)
        var form = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(6, 4, 6, 4), BackColor = PatiTheme.BgWindow };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 162));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        int row = 0;

        _trkCount = new AccentSlider(1, 3, _settings.ActiveCatCount);
        _lblCount = MakeValLabel();
        _trkCount.ValueChanged += (_, _) => { if (_loadingUi) return; _settings.ActiveCatCount = _trkCount.Value; _lblCount.Text = $"{_trkCount.Value} Kedi"; NotifyChange(); };
        AddSliderRow(form, ref row, "Kedi Sayısı:", _trkCount, _lblCount);

        _cmbSlot = new DarkComboBox();
        _cmbSlot.Items.AddRange(new[] { "1. Kedi", "2. Kedi", "3. Kedi" });
        _cmbSlot.SelectedIndexChanged += (_, _) => { if (_loadingUi) return; _editingCatIdx = Math.Clamp(_cmbSlot.SelectedIndex, 0, 2); LoadSelectedCatFields(); };
        AddRow(form, ref row, "Düzenlenen Kedi:", _cmbSlot);

        _txtName = new DarkTextBox(20);
        _txtName.Inner.TextChanged += (_, _) => { if (_loadingUi) return; _settings.Cats[_editingCatIdx].Name = _txtName.Inner.Text; NotifyChange(); };
        AddRow(form, ref row, "İsim:", _txtName);

        _cmbBreed = new DarkComboBox();
        foreach (CatBreed b in Enum.GetValues<CatBreed>()) _cmbBreed.Items.Add(PatiSettings.BreedDisplayName(b));
        _cmbBreed.SelectedIndexChanged += (_, _) => { if (_loadingUi) return; _settings.Cats[_editingCatIdx].Breed = (CatBreed)_cmbBreed.SelectedIndex; foreach (var t in _accTiles) t.Invalidate(); NotifyChange(); };
        AddRow(form, ref row, "Kedi Cinsi / Renk:", _cmbBreed, 38);

        // Visual live accessory picker right on the home tab (7 mini cat thumbnails wearing each accessory!)
        var accLbl = new Label { Tag = "muted", Text = "Aksesuar:", ForeColor = PatiTheme.TextMuted, BackColor = PatiTheme.BgWindow, Dock = DockStyle.Fill, TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(0, 0, 0, 2) };
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        form.Controls.Add(accLbl, 0, row);
        form.SetColumnSpan(accLbl, 2);
        row++;

        _accTiles.Clear();
        var accGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 7, RowCount = 1, Margin = new Padding(0, 0, 0, 4), BackColor = PatiTheme.BgWindow };
        for (int i = 0; i < 7; i++) accGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 7f));
        accGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        string[] accShort = { "Yok", "Papyon", "Tasma", "Fular", "Şapka", "Gözlük", "Çiçek" };
        var accValues = Enum.GetValues<CatAccessory>();
        for (int i = 0; i < accValues.Length && i < 7; i++)
        {
            var accVal = accValues[i];
            var tile = new AccessoryPreviewTile(accVal, accShort[i], () => _settings.Cats[Math.Clamp(_editingCatIdx, 0, _settings.Cats.Count - 1)].Breed)
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(i == 0 ? 0 : 2, 0, i == 6 ? 0 : 2, 0)
            };
            tile.Click += (_, _) =>
            {
                _settings.Cats[_editingCatIdx].Accessory = accVal;
                SyncAccessoryTiles();
                NotifyChange();
            };
            _accTiles.Add(tile);
            accGrid.Controls.Add(tile, i, 0);
        }
        AddFullRow(form, ref row, accGrid, 76);

        _screenScaleRows.Clear();
        _cmbScaleScreen = null;
        var orderedScreens = PatiSettings.GetOrderedScreens();
        if (orderedScreens.Length <= 3)
        {
            int scaleRowH = orderedScreens.Length >= 2 ? 38 : 42;
            for (int i = 0; i < orderedScreens.Length; i++)
            {
                var scr = orderedScreens[i];
                string dev = scr.DeviceName;
                bool isPrim = scr.Primary;
                int initPct = (int)Math.Clamp(_settings.GetScaleForMonitor(dev), 55, 180);
                var sld = new AccentSlider(55, 180, initPct) { Dock = DockStyle.Fill };
                var valLbl = MakeValLabel();
                valLbl.Text = $"%{initPct}";
                sld.ValueChanged += (_, _) =>
                {
                    if (_loadingUi) return;
                    ApplyMonitorScale(dev, isPrim, sld.Value, saveNow: false);
                    valLbl.Text = $"%{sld.Value}";
                };
                var scaleHost = new Panel { Dock = DockStyle.Fill, Height = 30, Margin = new Padding(0, 2, 0, 2), BackColor = PatiTheme.BgWindow };
                var btnSm = new DarkButton("−") { Width = 30, Dock = DockStyle.Right, Margin = new Padding(2, 0, 0, 0) };
                btnSm.Click += (_, _) => AdjustMonitorScaleUi(dev, isPrim, -10f);
                var btnBg = new DarkButton("+") { Width = 30, Dock = DockStyle.Right, Margin = new Padding(2, 0, 0, 0) };
                btnBg.Click += (_, _) => AdjustMonitorScaleUi(dev, isPrim, 10f);
                scaleHost.Controls.Add(sld);
                scaleHost.Controls.Add(btnSm);
                scaleHost.Controls.Add(btnBg);
                scaleHost.Controls.Add(valLbl);
                string rowLabel = orderedScreens.Length == 1
                    ? "Boyut:"
                    : $"{PatiSettings.GetScreenDisplayLabel(scr, i)}:";
                AddRow(form, ref row, rowLabel, scaleHost, scaleRowH);
                _screenScaleRows.Add((dev, isPrim, sld, valLbl));
            }
        }
        else
        {
            // Compact fallback for 4+ monitor setups
            _selectedScaleDevice = orderedScreens[0].DeviceName;
            _cmbScaleScreen = new DarkComboBox();
            for (int i = 0; i < orderedScreens.Length; i++)
                _cmbScaleScreen.Items.Add(PatiSettings.GetScreenDisplayLabel(orderedScreens[i], i));
            _cmbScaleScreen.SelectedIndex = 0;
            AddRow(form, ref row, "Boyut Ekranı:", _cmbScaleScreen, 38);

            int initPct = (int)Math.Clamp(_settings.GetScaleForMonitor(_selectedScaleDevice), 55, 180);
            var sld = new AccentSlider(55, 180, initPct) { Dock = DockStyle.Fill };
            var valLbl = MakeValLabel();
            valLbl.Text = $"%{initPct}";
            sld.ValueChanged += (_, _) =>
            {
                if (_loadingUi || _selectedScaleDevice is null) return;
                bool isPrim = orderedScreens.Any(s => s.Primary && string.Equals(s.DeviceName, _selectedScaleDevice, StringComparison.OrdinalIgnoreCase));
                ApplyMonitorScale(_selectedScaleDevice, isPrim, sld.Value, saveNow: false);
                valLbl.Text = $"%{sld.Value}";
            };
            _cmbScaleScreen.SelectedIndexChanged += (_, _) =>
            {
                if (_loadingUi || _cmbScaleScreen.SelectedIndex < 0) return;
                _selectedScaleDevice = orderedScreens[_cmbScaleScreen.SelectedIndex].DeviceName;
                int v = (int)Math.Clamp(_settings.GetScaleForMonitor(_selectedScaleDevice), 55, 180);
                _loadingUi = true;
                sld.Value = v;
                valLbl.Text = $"%{v}";
                _loadingUi = false;
            };
            var scaleHost = new Panel { Dock = DockStyle.Fill, Height = 30, Margin = new Padding(0, 2, 0, 2), BackColor = PatiTheme.BgWindow };
            var btnSm = new DarkButton("−") { Width = 30, Dock = DockStyle.Right };
            btnSm.Click += (_, _) =>
            {
                if (_selectedScaleDevice is null) return;
                bool isPrim = orderedScreens.Any(s => s.Primary && string.Equals(s.DeviceName, _selectedScaleDevice, StringComparison.OrdinalIgnoreCase));
                AdjustMonitorScaleUi(_selectedScaleDevice, isPrim, -10f);
            };
            var btnBg = new DarkButton("+") { Width = 30, Dock = DockStyle.Right };
            btnBg.Click += (_, _) =>
            {
                if (_selectedScaleDevice is null) return;
                bool isPrim = orderedScreens.Any(s => s.Primary && string.Equals(s.DeviceName, _selectedScaleDevice, StringComparison.OrdinalIgnoreCase));
                AdjustMonitorScaleUi(_selectedScaleDevice, isPrim, 10f);
            };
            scaleHost.Controls.Add(sld);
            scaleHost.Controls.Add(btnSm);
            scaleHost.Controls.Add(btnBg);
            scaleHost.Controls.Add(valLbl);
            AddRow(form, ref row, "Ekran Boyutu:", scaleHost, 38);
            _screenScaleRows.Add((_selectedScaleDevice, true, sld, valLbl));
        }

        _trkSpeed = new AccentSlider(50, 200, (int)(_settings.SpeedMultiplier * 100));
        _lblSpeed = MakeValLabel();
        _trkSpeed.ValueChanged += (_, _) => { if (_loadingUi) return; _settings.SpeedMultiplier = _trkSpeed.Value / 100f; _lblSpeed.Text = $"{_settings.SpeedMultiplier:F2}×"; NotifyChange(saveNow: false); };
        AddSliderRow(form, ref row, "Hareket Hızı:", _trkSpeed, _lblSpeed);

        _trkOpacity = new AccentSlider(55, 100, (int)_settings.OpacityPercent);
        _lblOpacity = MakeValLabel();
        _trkOpacity.ValueChanged += (_, _) => { if (_loadingUi) return; _settings.OpacityPercent = _trkOpacity.Value; _lblOpacity.Text = $"%{_trkOpacity.Value}"; NotifyChange(saveNow: false); };
        AddSliderRow(form, ref row, "Görünürlük:", _trkOpacity, _lblOpacity);

        _chkNames = new DarkSwitch("İsim etiketini kedinin üstünde göster");
        _chkNames.CheckedChanged += (_, _) => { if (_loadingUi) return; _settings.ShowCatNames = _chkNames.Checked; NotifyChange(); };
        _chkShadow = new DarkSwitch("Yumuşak zemin gölgesi çiz");
        _chkShadow.CheckedChanged += (_, _) => { if (_loadingUi) return; _settings.ShowShadow = _chkShadow.Checked; NotifyChange(); };
        AddFullRow(form, ref row, _chkNames, 30);
        AddFullRow(form, ref row, _chkShadow, 30);
        form.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        root.Controls.Add(form, 1, 0);
        page.Controls.Add(root);
        return page;
    }

    private Panel BuildBehaviorPage()
    {
        var page = new Panel();
        var scrollPanel = new ThemedScrollPanel { Dock = DockStyle.Fill };
        var scroll = scrollPanel.Content;
        _behaviorScroll = scrollPanel;
        _demos.Clear();
        var cards = new List<RoundedCardPanel>();

        RoundedCardPanel AddCard(string heading, int height)
        {
            var card = new RoundedCardPanel { Height = height, Padding = new Padding(16, 12, 16, 12) };
            var hdr = new Label
            {
                Tag = "accent2",
                Text = heading,
                UseMnemonic = false,
                ForeColor = PatiTheme.Accent2,
                BackColor = PatiTheme.BgCard,
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(16, 10)
            };
            card.Controls.Add(hdr);
            cards.Add(card);
            scroll.Controls.Add(card);
            return card;
        }

        BehaviorDemoCanvas AddDemo(Control parent, BehaviorDemoKind kind, Func<bool>? enabled = null, string? caption = null)
        {
            var d = new BehaviorDemoCanvas(_settings, kind, enabled, caption);
            _demos.Add(d);
            parent.Controls.Add(d);
            return d;
        }

        // ── CARD 1: DAVRANIŞ MODU & LAZER (WITH LIVE DEMO VIDEO) ───────────────
        var cMode = AddCard("DAVRANIŞ MODU & LAZER", 214);
        var modeDefs = new (CatBehaviorMode Mode, string Title, string Sub)[]
        {
            (CatBehaviorMode.Autonomous, "Doğal Gezinti", "Kendi halinde"),
            (CatBehaviorMode.FollowCursor, "İmleç Takip", "Fareye yürür"),
            (CatBehaviorMode.LaserToy, "Lazer Oyunu", "Noktayı kovalar"),
            (CatBehaviorMode.CozySleep, "Sakin / Uyku", "Kıvrılıp dinlenir")
        };
        _modeChips.Clear();
        var modeRow = new TableLayoutPanel { Tag = "card", ColumnCount = 2, RowCount = 2, Location = new Point(16, 36), Height = 96, BackColor = PatiTheme.BgCard };
        modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        modeRow.RowStyles.Add(new RowStyle(SizeType.Absolute, 47));
        modeRow.RowStyles.Add(new RowStyle(SizeType.Absolute, 47));
        for (int i = 0; i < modeDefs.Length; i++)
        {
            var md = modeDefs[i];
            var chip = new SelectableChip(md.Title, null, md.Sub) { Dock = DockStyle.Fill, Margin = new Padding(i % 2 == 0 ? 0 : 4, 2, i % 2 == 1 ? 0 : 4, 2) };
            chip.Click += (_, _) =>
            {
                _settings.BehaviorMode = md.Mode;
                SyncBehaviorChips();
                NotifyChange();
            };
            _modeChips.Add(chip);
            modeRow.Controls.Add(chip, i % 2, i / 2);
        }
        cMode.Controls.Add(modeRow);

        var laserRow = new FlowLayoutPanel { Tag = "card", Location = new Point(16, 140), Height = 34, WrapContents = false, BackColor = PatiTheme.BgCard };
        laserRow.Controls.Add(new Label { Tag = "muted", Text = "Lazer:", ForeColor = PatiTheme.TextMuted, BackColor = PatiTheme.BgCard, AutoSize = false, Size = new Size(60, 30), TextAlign = ContentAlignment.MiddleLeft });
        var laserDefs = new (LaserColorKind Kind, string Name, Color Dot)[]
        {
            (LaserColorKind.Red, "Kırmızı", Color.FromArgb(255, 84, 88)),
            (LaserColorKind.Cyan, "Turkuaz", Color.FromArgb(56, 228, 248)),
            (LaserColorKind.Green, "Yeşil", Color.FromArgb(92, 232, 128)),
            (LaserColorKind.Pink, "Pembe", Color.FromArgb(255, 112, 198))
        };
        _laserChips.Clear();
        foreach (var ld in laserDefs)
        {
            var chip = new SelectableChip(ld.Name, ld.Dot) { Size = new Size(92, 30), Margin = new Padding(0, 1, 6, 0) };
            chip.Click += (_, _) =>
            {
                _settings.LaserColor = ld.Kind;
                SyncBehaviorChips();
                NotifyChange();
            };
            _laserChips.Add(chip);
            laserRow.Controls.Add(chip);
        }
        cMode.Controls.Add(laserRow);

        _chkAutoLaser = new DarkSwitch("Otomatik kaçan lazer") { BackColor = PatiTheme.BgCard, AutoSize = false, Location = new Point(16, 178), Size = new Size(340, 26) };
        _chkAutoLaser.CheckedChanged += (_, _) => { if (_loadingUi) return; _settings.AutoLaserMode = _chkAutoLaser.Checked; NotifyChange(); };
        cMode.Controls.Add(_chkAutoLaser);

        var modeDemo = AddDemo(cMode, BehaviorDemoKind.ModeAndLaser);

        // ── CARD 2: MEVSİM & PENCERE KENARI (WITH LIVE DEMO VIDEO) ─────────────
        var cSeason = AddCard("MEVSİM & PENCERE KENARI", 180);
        _btnSeasonToggle = MakeBtn("Mevsimi Kapat", (_, _) =>
        {
            _settings.EnableSnowMode = !_settings.EnableSnowMode;
            if (_settings.EnableSnowMode && _settings.Season == SeasonTheme.Off)
                _settings.Season = _lastActiveSeason == SeasonTheme.Off ? SeasonTheme.Auto : _lastActiveSeason;
            SyncSeasonControls();
            NotifyChange();
        }, accent: true);
        _btnSeasonToggle.AutoSize = false;
        _btnSeasonToggle.Size = new Size(146, 28);
        cSeason.Controls.Add(_btnSeasonToggle);

        var seasonDefs = new (SeasonTheme Theme, string Name, Color? Dot)[]
        {
            (SeasonTheme.Off, "Kapalı", Color.FromArgb(132, 134, 152)),
            (SeasonTheme.Auto, "Otomatik", null),
            (SeasonTheme.Winter, "Kış", Color.FromArgb(156, 214, 255)),
            (SeasonTheme.Spring, "İlkbahar", Color.FromArgb(255, 168, 206)),
            (SeasonTheme.Summer, "Yaz", Color.FromArgb(248, 218, 102)),
            (SeasonTheme.Autumn, "Sonbahar", Color.FromArgb(244, 148, 72))
        };
        _seasonChips.Clear();
        var seasonRow = new TableLayoutPanel { Tag = "card", ColumnCount = 3, RowCount = 2, Location = new Point(16, 40), Height = 78, BackColor = PatiTheme.BgCard };
        for (int i = 0; i < 3; i++) seasonRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3f));
        seasonRow.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        seasonRow.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        for (int i = 0; i < seasonDefs.Length; i++)
        {
            var sd = seasonDefs[i];
            var chip = new SelectableChip(sd.Name, sd.Dot) { Dock = DockStyle.Fill, Margin = new Padding(i % 3 == 0 ? 0 : 4, 3, i % 3 == 2 ? 0 : 4, 3) };
            chip.Click += (_, _) =>
            {
                if (sd.Theme == SeasonTheme.Off) _settings.EnableSnowMode = false;
                else { _settings.Season = sd.Theme; _lastActiveSeason = sd.Theme; _settings.EnableSnowMode = true; }
                SyncSeasonControls();
                NotifyChange();
            };
            _seasonChips.Add(chip);
            seasonRow.Controls.Add(chip, i % 3, i / 3);
        }
        cSeason.Controls.Add(seasonRow);

        var intRow = new FlowLayoutPanel { Tag = "card", Location = new Point(16, 130), Height = 34, WrapContents = false, BackColor = PatiTheme.BgCard };
        intRow.Controls.Add(new Label { Tag = "muted", Text = "Yoğunluk:", ForeColor = PatiTheme.TextMuted, BackColor = PatiTheme.BgCard, AutoSize = false, Size = new Size(88, 30), TextAlign = ContentAlignment.MiddleLeft });
        _snowIntChips.Clear();
        string[] intNames = { "Hafif", "Normal", "Yoğun" };
        for (int i = 0; i < 3; i++)
        {
            int level = i;
            var chip = new SelectableChip(intNames[i], null) { Size = new Size(82, 30), Margin = new Padding(0, 1, 6, 0) };
            chip.Click += (_, _) =>
            {
                _settings.SnowIntensity = level;
                SyncBehaviorChips();
                NotifyChange();
            };
            _snowIntChips.Add(chip);
            intRow.Controls.Add(chip);
        }
        var btnClearTop = MakeBtn("Temizle", (_, _) => _world?.ClearSnow());
        btnClearTop.Margin = new Padding(10, 0, 0, 0);
        intRow.Controls.Add(btnClearTop);
        cSeason.Controls.Add(intRow);

        var seasonDemo = AddDemo(cSeason, BehaviorDemoKind.SeasonEdge);

        // ── CARD 3: GEZİNTİ, KAT & OYUN (4 LIVE CLICKABLE MINI-VIDEOS!) ────
        var cMove = AddCard("GEZİNTİ, KAT & OYUN", 472);
        var demoStrip = new TableLayoutPanel { Tag = "card", ColumnCount = 4, RowCount = 1, Location = new Point(16, 38), Height = 104, BackColor = PatiTheme.BgCard };
        for (int i = 0; i < 4; i++) demoStrip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

        var dWin = AddDemo(demoStrip, BehaviorDemoKind.WindowJump, () => _settings.JumpOnWindows, "Pencere Üstü");
        var dIcon = AddDemo(demoStrip, BehaviorDemoKind.IconParkour, () => _settings.JumpOnDesktopIcons, "İkon Parkuru");
        var dLad = AddDemo(demoStrip, BehaviorDemoKind.CozySpots, () => _settings.EnableMiniLadderAndSpots, "Köşe Süsleri");
        var dPlay = AddDemo(demoStrip, BehaviorDemoKind.CatsPlay, () => _settings.CatsPlayTogether, "Birlikte Oyun");
        dWin.Dock = DockStyle.Fill; dWin.Margin = new Padding(0, 0, 5, 0);
        dIcon.Dock = DockStyle.Fill; dIcon.Margin = new Padding(5, 0, 5, 0);
        dLad.Dock = DockStyle.Fill; dLad.Margin = new Padding(5, 0, 5, 0);
        dPlay.Dock = DockStyle.Fill; dPlay.Margin = new Padding(5, 0, 0, 0);
        demoStrip.Controls.Add(dWin, 0, 0);
        demoStrip.Controls.Add(dIcon, 1, 0);
        demoStrip.Controls.Add(dLad, 2, 0);
        demoStrip.Controls.Add(dPlay, 3, 0);
        cMove.Controls.Add(demoStrip);

        var moveGrid = new TableLayoutPanel { Tag = "card", ColumnCount = 2, RowCount = 2, Location = new Point(16, 152), Height = 138, BackColor = PatiTheme.BgCard };
        moveGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        moveGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        moveGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        moveGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));

        var (winCard, winSw) = MakeToggleCard("Pencere Üstü", "Açık pencerelere zıplar ve taşınır", v => _settings.JumpOnWindows = v);
        var (iconCard, iconSw) = MakeToggleCard("İkon Parkuru", "Masaüstü ikonlarının üstüne atlar", v => _settings.JumpOnDesktopIcons = v);
        var (ladCard, ladSw) = MakeToggleCard("Köşe Süsleri & İzler", "Yastık, fincan ve pati izleri", v => _settings.EnableMiniLadderAndSpots = v);
        var (playCard, playSw) = MakeToggleCard("Birlikte Oyun", "Kovalamaca, pati ve sokulma", v => _settings.CatsPlayTogether = v);
        _chkWinJump = winSw; _chkIconJump = iconSw; _chkMiniLadder = ladSw; _chkCatsPlay = playSw;

        dWin.Click += (_, _) => _chkWinJump.Checked = !_chkWinJump.Checked;
        dIcon.Click += (_, _) => _chkIconJump.Checked = !_chkIconJump.Checked;
        dLad.Click += (_, _) => _chkMiniLadder.Checked = !_chkMiniLadder.Checked;
        dPlay.Click += (_, _) => _chkCatsPlay.Checked = !_chkCatsPlay.Checked;

        moveGrid.Controls.Add(winCard, 0, 0);
        moveGrid.Controls.Add(iconCard, 1, 0);
        moveGrid.Controls.Add(ladCard, 0, 1);
        moveGrid.Controls.Add(playCard, 1, 1);
        cMove.Controls.Add(moveGrid);

        var swLbl = new Label { Tag = "muted", Text = "Kat Değişim Süresi:", ForeColor = PatiTheme.TextMuted, BackColor = PatiTheme.BgCard, Location = new Point(16, 304), AutoSize = true };
        cMove.Controls.Add(swLbl);
        _switchChips.Clear();
        var swRow = new TableLayoutPanel { Tag = "card", ColumnCount = 5, RowCount = 1, Location = new Point(16, 328), Height = 32, BackColor = PatiTheme.BgCard };
        for (int i = 0; i < 5; i++) swRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
        for (int i = 0; i < SwitchPresets.Length; i++)
        {
            var pr = SwitchPresets[i];
            var chip = new SelectableChip(pr.Label, null) { Dock = DockStyle.Fill, Margin = new Padding(i == 0 ? 0 : 4, 0, i == 4 ? 0 : 4, 0) };
            chip.Click += (_, _) =>
            {
                _settings.AutoSwitchTopBottom = pr.On;
                _settings.SwitchIntervalMinSec = pr.Min;
                _settings.SwitchIntervalMaxSec = pr.Max;
                SyncBehaviorChips();
                NotifyChange();
            };
            _switchChips.Add(chip);
            swRow.Controls.Add(chip, i, 0);
        }
        cMove.Controls.Add(swRow);

        var edgeHdr = new Label { Tag = "muted", Text = "Ekran Kenarı Tercihi:", ForeColor = PatiTheme.TextMuted, BackColor = PatiTheme.BgCard, Location = new Point(16, 374), AutoSize = true };
        cMove.Controls.Add(edgeHdr);

        _trkEdge = new AccentSlider(0, 100, _settings.EdgePreferencePercent) { Location = new Point(16, 398), Height = 26, BackColor = PatiTheme.BgCard };
        _lblEdge = new Label { Tag = "accent2", Text = $"%{_settings.EdgePreferencePercent}", ForeColor = PatiTheme.Accent2, BackColor = PatiTheme.BgCard, Size = new Size(50, 26), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 9.0f, FontStyle.Bold) };
        _edgeBar = new EdgePreferenceBar(_settings) { Size = new Size(96, 18) };
        _trkEdge.ValueChanged += (_, _) =>
        {
            if (_loadingUi) return;
            _settings.EdgePreferencePercent = _trkEdge.Value;
            _lblEdge.Text = $"%{_trkEdge.Value}";
            _edgeBar.Invalidate();
            SyncEdgeChips();
            NotifyChange(saveNow: false);
        };
        cMove.Controls.Add(_trkEdge);
        cMove.Controls.Add(_lblEdge);
        cMove.Controls.Add(_edgeBar);

        _edgeChips.Clear();
        var edgeDefs = new (string Label, int Pct)[] { ("%0 Serbest", 0), ("%50 Dengeli", 50), ("%75 Kenarlar", 75), ("%100 Sadece Kenar", 100) };
        var edgeRow = new TableLayoutPanel { Tag = "card", ColumnCount = 4, RowCount = 1, Location = new Point(16, 430), Height = 30, BackColor = PatiTheme.BgCard };
        for (int i = 0; i < 4; i++) edgeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        for (int i = 0; i < edgeDefs.Length; i++)
        {
            var ed = edgeDefs[i];
            var chip = new SelectableChip(ed.Label, null) { Dock = DockStyle.Fill, Margin = new Padding(i == 0 ? 0 : 4, 0, i == 3 ? 0 : 4, 0) };
            chip.Click += (_, _) =>
            {
                _settings.EdgePreferencePercent = ed.Pct;
                _loadingUi = true;
                _trkEdge.Value = ed.Pct;
                _lblEdge.Text = $"%{ed.Pct}";
                _loadingUi = false;
                _edgeBar.Invalidate();
                SyncEdgeChips();
                NotifyChange();
            };
            _edgeChips.Add(chip);
            edgeRow.Controls.Add(chip, i, 0);
        }
        cMove.Controls.Add(edgeRow);
        cMove.Height = 478;

        // ── CARD 4: HAREKET & DİNLENME RİTMİ (REST % + POSE DURATION!) ────────
        var cRhythm = AddCard("HAREKET & DİNLENME RİTMİ", 190);
        var restHdr = new Label
        {
            Tag = "muted",
            Text = "Dinlenme / Uyku Oranı:",
            ForeColor = PatiTheme.TextMuted,
            BackColor = PatiTheme.BgCard,
            Location = new Point(16, 36),
            AutoSize = true
        };
        cRhythm.Controls.Add(restHdr);

        _trkRest = new AccentSlider(0, 100, _settings.RestRatioPercent) { Location = new Point(16, 60), Height = 26, BackColor = PatiTheme.BgCard };
        _lblRest = new Label { Tag = "accent2", Text = $"%{_settings.RestRatioPercent}", ForeColor = PatiTheme.Accent2, BackColor = PatiTheme.BgCard, Size = new Size(50, 26), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 9.0f, FontStyle.Bold) };
        _restBar = new RestBalanceBar(_settings) { Size = new Size(96, 18) };
        _trkRest.ValueChanged += (_, _) =>
        {
            if (_loadingUi) return;
            _settings.RestRatioPercent = _trkRest.Value;
            _lblRest.Text = $"%{_trkRest.Value}";
            _restBar.Invalidate();
            SyncRestChips();
            NotifyChange(saveNow: false);
        };
        cRhythm.Controls.Add(_trkRest);
        cRhythm.Controls.Add(_lblRest);
        cRhythm.Controls.Add(_restBar);

        _restChips.Clear();
        var restDefs = new (string Label, int Pct)[] { ("%0 Aktif", 0), ("%30 Hareketli", 30), ("%60 Doğal", 60), ("%80 Sakin", 80), ("%100 Uykucu", 100) };
        var restRow = new TableLayoutPanel { Tag = "card", ColumnCount = 5, RowCount = 1, Location = new Point(16, 94), Height = 30, BackColor = PatiTheme.BgCard };
        for (int i = 0; i < 5; i++) restRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
        for (int i = 0; i < restDefs.Length; i++)
        {
            var rd = restDefs[i];
            var chip = new SelectableChip(rd.Label, null) { Dock = DockStyle.Fill, Margin = new Padding(i == 0 ? 0 : 4, 0, i == 4 ? 0 : 4, 0) };
            chip.Click += (_, _) =>
            {
                _settings.RestRatioPercent = rd.Pct;
                _loadingUi = true;
                _trkRest.Value = rd.Pct;
                _lblRest.Text = $"%{rd.Pct}";
                _loadingUi = false;
                _restBar.Invalidate();
                SyncRestChips();
                NotifyChange();
            };
            _restChips.Add(chip);
            restRow.Controls.Add(chip, i, 0);
        }
        cRhythm.Controls.Add(restRow);

        var durLbl = new Label { Tag = "muted", Text = "Durum Süresi:", UseMnemonic = false, ForeColor = PatiTheme.TextMuted, BackColor = PatiTheme.BgCard, Location = new Point(16, 148), AutoSize = true };
        cRhythm.Controls.Add(durLbl);
        _durChips.Clear();
        var durRow = new TableLayoutPanel { Tag = "card", ColumnCount = 4, RowCount = 1, Location = new Point(140, 142), Height = 30, BackColor = PatiTheme.BgCard };
        for (int i = 0; i < 4; i++) durRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        for (int i = 0; i < 4; i++)
        {
            int preset = i;
            var chip = new SelectableChip(PatiSettings.StateDurationDisplayName(preset), null) { Dock = DockStyle.Fill, Margin = new Padding(i == 0 ? 0 : 4, 0, i == 3 ? 0 : 4, 0) };
            chip.Click += (_, _) =>
            {
                _settings.StateDurationPreset = preset;
                SyncRestChips();
                NotifyChange();
            };
            _durChips.Add(chip);
            durRow.Controls.Add(chip, i, 0);
        }
        cRhythm.Controls.Add(durRow);

        // ── CARD 5: FARE & TEPKİLER (WITH LIVE CURSOR DEMO!) ──────────────────
        var cMouse = AddCard("FARE & TEPKİLER", 224);
        var mouseGrid = new TableLayoutPanel { Tag = "card", ColumnCount = 1, RowCount = 3, Location = new Point(16, 38), Height = 172, BackColor = PatiTheme.BgCard };
        mouseGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        mouseGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 57));
        mouseGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 57));
        mouseGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 57));

        var (lookCard, lookSw) = MakeToggleCard("Göz Takibi", "Gözleriyle imleci izler", v => _settings.LookAtCursor = v);
        var (hovCard, hovSw) = MakeToggleCard("Yaklaşma Tepkisi", "Fare yaklaşınca heyecanlanır", v => _settings.ReactToHover = v);
        var (folCard, folSw) = MakeToggleCard("Sürekli Takip", "Doğal modda bile imlece yürür", v => _settings.FollowCursorAlways = v);
        _chkLook = lookSw; _chkHover = hovSw; _chkFollowAlways = folSw;

        mouseGrid.Controls.Add(lookCard, 0, 0);
        mouseGrid.Controls.Add(hovCard, 0, 1);
        mouseGrid.Controls.Add(folCard, 0, 2);
        cMouse.Controls.Add(mouseGrid);

        var mouseDemo = AddDemo(cMouse, BehaviorDemoKind.MouseReact);

        // ── CARD 5: HEMEN DENE ─────────────────────────────────────────────────
        var cTry = AddCard("HEMEN DENE", 114);
        var tryRow = new FlowLayoutPanel { Tag = "card", Location = new Point(16, 38), Height = 36, WrapContents = false, BackColor = PatiTheme.BgCard };
        tryRow.Controls.Add(MakeBtn("Üst ↔ Alt!", (_, _) => _world?.SwitchLevelNow(), accent: true));
        tryRow.Controls.Add(MakeBtn("Kedileri Oynat!", (_, _) => _world?.TriggerCatsPlay()));
        tryRow.Controls.Add(MakeBtn("İkona Zıplat!", (_, _) => _world?.JumpToNearestIcon()));
        tryRow.Controls.Add(MakeBtn("Temizle", (_, _) => _world?.ClearSnow()));
        cTry.Controls.Add(tryRow);
        var tip = new Label
        {
            Tag = "muted",
            Text = "Videolara tıklayarak açıp kapatabilirsin · Ctrl+Alt+P = hızlı menü",
            UseMnemonic = false,
            ForeColor = PatiTheme.TextMuted,
            BackColor = PatiTheme.BgCard,
            Location = new Point(16, 82),
            AutoSize = true,
            Font = new Font("Segoe UI", 8.6f)
        };
        cTry.Controls.Add(tip);

        void LayoutCards()
        {
            int vw = scrollPanel.ViewportWidth;
            int cw = Math.Max(640, vw - 32);
            int y = 14;
            foreach (var card in cards)
            {
                card.Bounds = new Rectangle(16, y, cw, card.Height);
                y += card.Height + 16;
            }
            int innerW = cw - 32;
            const int demoW = 198;
            int leftW = Math.Max(340, innerW - demoW - 16);

            modeRow.Width = leftW;
            laserRow.Width = leftW;
            _chkAutoLaser.Width = leftW;
            modeDemo.Bounds = new Rectangle(cw - demoW - 16, 36, demoW, 158);

            _btnSeasonToggle.Location = new Point(cw - _btnSeasonToggle.Width - 16, 8);
            seasonRow.Width = leftW;
            intRow.Width = leftW;
            seasonDemo.Bounds = new Rectangle(cw - demoW - 16, 42, demoW, 122);

            demoStrip.Width = innerW;
            moveGrid.Width = innerW;
            swRow.Width = innerW;
            _edgeBar.Location = new Point(cw - _edgeBar.Width - 16, 402);
            _lblEdge.Location = new Point(cw - _edgeBar.Width - _lblEdge.Width - 22, 398);
            _trkEdge.Width = Math.Max(140, innerW - _edgeBar.Width - _lblEdge.Width - 18);
            edgeRow.Width = innerW;

            _restBar.Location = new Point(cw - _restBar.Width - 16, 64);
            _lblRest.Location = new Point(cw - _restBar.Width - _lblRest.Width - 22, 60);
            _trkRest.Width = Math.Max(140, innerW - _restBar.Width - _lblRest.Width - 18);
            restRow.Width = innerW;
            int durTextW = durLbl.PreferredWidth;
            durLbl.Location = new Point(16, 142 + Math.Max(0, (30 - durLbl.PreferredHeight) / 2));
            durRow.Location = new Point(16 + durTextW + 10, 142);
            durRow.Width = Math.Max(220, innerW - durTextW - 10);

            mouseGrid.Width = leftW;
            mouseDemo.Bounds = new Rectangle(cw - demoW - 16, 38, demoW, 168);

            tryRow.Width = innerW;
            scrollPanel.SetContentHeight(y + 8);
        }

        scrollPanel.ContentLayoutNeeded += (_, _) => LayoutCards();
        scrollPanel.HandleCreated += (_, _) => LayoutCards();

        page.Controls.Add(scrollPanel);
        return page;
    }

    private (OptionToggleCard Card, DarkSwitch Switch) MakeToggleCard(string title, string subtitle, Action<bool> setter)
    {
        var sw = new DarkSwitch("") { Size = new Size(44, 24) };
        sw.CheckedChanged += (_, _) => { if (_loadingUi) return; setter(sw.Checked); NotifyChange(); };
        var card = new OptionToggleCard(title, subtitle, sw)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 3, 3, 3)
        };
        return (card, sw);
    }

    private void SyncBehaviorChips()
    {
        for (int i = 0; i < _modeChips.Count; i++)
            _modeChips[i].Selected = (int)_settings.BehaviorMode == i;
        for (int i = 0; i < _laserChips.Count; i++)
            _laserChips[i].Selected = (int)_settings.LaserColor == i;
        for (int i = 0; i < _snowIntChips.Count; i++)
            _snowIntChips[i].Selected = Math.Clamp(_settings.SnowIntensity, 0, 2) == i;
        for (int i = 0; i < _switchChips.Count; i++)
        {
            var pr = SwitchPresets[i];
            bool match = (!pr.On && !_settings.AutoSwitchTopBottom)
                || (pr.On && _settings.AutoSwitchTopBottom && _settings.SwitchIntervalMinSec == pr.Min && _settings.SwitchIntervalMaxSec == pr.Max);
            _switchChips[i].Selected = match;
        }
        SyncEdgeChips();
        SyncRestChips();
    }

    private void SyncRestChips()
    {
        int[] vals = { 0, 30, 60, 80, 100 };
        for (int i = 0; i < _restChips.Count && i < vals.Length; i++)
            _restChips[i].Selected = _settings.RestRatioPercent == vals[i];
        for (int i = 0; i < _durChips.Count; i++)
            _durChips[i].Selected = _settings.StateDurationPreset == i;
        if (_trkRest is not null && _trkRest.Value != _settings.RestRatioPercent)
        {
            bool prev = _loadingUi;
            _loadingUi = true;
            _trkRest.Value = Math.Clamp(_settings.RestRatioPercent, 0, 100);
            if (_lblRest is not null) _lblRest.Text = $"%{_trkRest.Value}";
            _loadingUi = prev;
        }
        _restBar?.Invalidate();
    }

    private void SyncEdgeChips()
    {
        int[] vals = { 0, 50, 75, 100 };
        for (int i = 0; i < _edgeChips.Count && i < vals.Length; i++)
            _edgeChips[i].Selected = _settings.EdgePreferencePercent == vals[i];
        if (_trkEdge is not null && _trkEdge.Value != _settings.EdgePreferencePercent)
        {
            bool prev = _loadingUi;
            _loadingUi = true;
            _trkEdge.Value = Math.Clamp(_settings.EdgePreferencePercent, 0, 100);
            if (_lblEdge is not null) _lblEdge.Text = $"%{_trkEdge.Value}";
            _loadingUi = prev;
        }
        _edgeBar?.Invalidate();
    }

    private Panel BuildPropsPage()
    {
        var page = new Panel();
        _propCards.Clear();

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(18, 14, 18, 14),
            BackColor = PatiTheme.BgWindow
        };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 2,
            BackColor = PatiTheme.BgWindow
        };
        for (int c = 0; c < 3; c++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3f));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        PropPreviewCard MakePropCard(PropKind kind, string title, string sub, Action<bool> setter, out DarkSwitch swOut)
        {
            var sw = new DarkSwitch("") { Size = new Size(44, 24) };
            sw.CheckedChanged += (_, _) => { if (_loadingUi) return; setter(sw.Checked); NotifyChange(); };
            swOut = sw;
            var card = new PropPreviewCard(kind, title, sub, sw)
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(6)
            };
            _propCards.Add(card);
            return card;
        }

        grid.Controls.Add(MakePropCard(PropKind.Cactus, "Kaktüs", "Saksıda, hafif sallanır", v => _settings.EnableCactus = v, out _chkCactus), 0, 0);
        grid.Controls.Add(MakePropCard(PropKind.CoffeeCup, "Kahve Fincanı", "Sıcak buharı tüter", v => _settings.EnableCoffee = v, out _chkCoffee), 1, 0);
        grid.Controls.Add(MakePropCard(PropKind.YarnBall, "Yün Yumağı", "Atılır, kedi oynar", v => _settings.EnableYarn = v, out _chkYarn), 2, 0);
        grid.Controls.Add(MakePropCard(PropKind.FoodBowl, "Mama Kabı", "Kedi durup atıştırır", v => _settings.EnableFoodBowl = v, out _chkBowl), 0, 1);
        grid.Controls.Add(MakePropCard(PropKind.MonsteraPlant, "Monstera", "Yaprakları sallanır", v => _settings.EnablePlant = v, out _chkPlant), 1, 1);
        grid.Controls.Add(MakePropCard(PropKind.DeskLamp, "Gece Lambası", "Sıcak ışık yayar", v => _settings.EnableDeskLamp = v, out _chkLamp), 2, 1);

        var bottomCard = new RoundedCardPanel { Dock = DockStyle.Fill, Margin = new Padding(6, 10, 6, 0), Padding = new Padding(12, 12, 12, 12) };
        var botGrid = new TableLayoutPanel { Tag = "card", Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, BackColor = PatiTheme.BgCard };
        botGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        botGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        botGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24));
        botGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16));
        botGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var (gravCard, gravSw) = MakeToggleCard("Yerçekimi", "Bırakınca düşer", v => _settings.PropGravity = v);
        var (lockCard, lockSw) = MakeToggleCard("Kilitle", "Sürüklemeyi kapat", v => _settings.LockProps = v);
        _chkPropGravity = gravSw;
        _chkLockProps = lockSw;
        botGrid.Controls.Add(gravCard, 0, 0);
        botGrid.Controls.Add(lockCard, 1, 0);

        var btnArrange = MakeBtn("Otomatik Diz", (_, _) => _world?.ResetPropsToNiceSpots(), accent: true);
        btnArrange.AutoSize = false; btnArrange.Height = 36; btnArrange.Dock = DockStyle.None; btnArrange.Anchor = AnchorStyles.Left | AnchorStyles.Right; btnArrange.Margin = new Padding(10, 0, 4, 0);
        var btnThrow = MakeBtn("Yumak At", (_, _) => _world?.ThrowYarnBall());
        btnThrow.AutoSize = false; btnThrow.Height = 36; btnThrow.Dock = DockStyle.None; btnThrow.Anchor = AnchorStyles.Left | AnchorStyles.Right; btnThrow.Margin = new Padding(4, 0, 2, 0);
        botGrid.Controls.Add(btnArrange, 2, 0);
        botGrid.Controls.Add(btnThrow, 3, 0);
        bottomCard.Controls.Add(botGrid);

        root.Controls.Add(grid, 0, 0);
        root.Controls.Add(bottomCard, 0, 1);
        page.Controls.Add(root);
        return page;
    }

    private Panel BuildSystemPage()
    {
        var page = new Panel();
        var scrollPanel = new ThemedScrollPanel { Dock = DockStyle.Fill };
        var scroll = scrollPanel.Content;
        var cards = new List<RoundedCardPanel>();

        RoundedCardPanel AddSysCard(string heading, int height)
        {
            var card = new RoundedCardPanel { Height = height, Padding = new Padding(16, 12, 16, 12) };
            card.Controls.Add(new Label
            {
                Tag = "accent2",
                Text = heading,
                UseMnemonic = false,
                ForeColor = PatiTheme.Accent2,
                BackColor = PatiTheme.BgCard,
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(16, 10)
            });
            cards.Add(card);
            scroll.Controls.Add(card);
            return card;
        }

        // ── CARD 1: GÖRÜNÜM & HIZ ──────────────────────────────────────────────
        var cPerf = AddSysCard("GÖRÜNÜM & HIZ", 78);
        var perfGrid = new TableLayoutPanel { Tag = "card", ColumnCount = 4, RowCount = 1, Location = new Point(16, 34), Height = 34, BackColor = PatiTheme.BgCard };
        perfGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52));
        perfGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        perfGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62));
        perfGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        _cmbFps = new DarkComboBox { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 14, 2) };
        _cmbFps.Items.AddRange(new[] { $"Otomatik ({PatiSettings.GetMaxMonitorHz()} Hz VSync)", "144 FPS", "72 FPS", "60 FPS", "30 FPS" });
        _cmbFps.SelectedIndexChanged += (_, _) =>
        {
            if (_loadingUi) return;
            _settings.TargetFps = _cmbFps.SelectedIndex switch { 1 => 144, 2 => 72, 3 => 60, 4 => 30, _ => 0 };
            NotifyChange();
        };

        _cmbTheme = new DarkComboBox { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2) };
        foreach (AppColorTheme th in Enum.GetValues<AppColorTheme>()) _cmbTheme.Items.Add(PatiSettings.AppThemeDisplayName(th));
        _cmbTheme.SelectedIndexChanged += (_, _) =>
        {
            if (_loadingUi) return;
            _settings.AppTheme = (AppColorTheme)_cmbTheme.SelectedIndex;
            PatiTheme.ApplyTheme(_settings.AppTheme);
            RefreshThemeTree();
            NotifyChange();
        };

        perfGrid.Controls.Add(new Label { Tag = "muted", Text = "FPS:", ForeColor = PatiTheme.TextMuted, BackColor = PatiTheme.BgCard, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        perfGrid.Controls.Add(_cmbFps, 1, 0);
        perfGrid.Controls.Add(new Label { Tag = "muted", Text = "Tema:", ForeColor = PatiTheme.TextMuted, BackColor = PatiTheme.BgCard, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 2, 0);
        perfGrid.Controls.Add(_cmbTheme, 3, 0);
        cPerf.Controls.Add(perfGrid);

        // ── CARD 2: SESLER ─────────────────────────────────────────────────────
        var cSound = AddSysCard("SESLER", 198);
        var sndToggles = new TableLayoutPanel { Tag = "card", ColumnCount = 2, RowCount = 1, Location = new Point(16, 34), Height = 68, BackColor = PatiTheme.BgCard };
        sndToggles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        sndToggles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        sndToggles.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var (sndCard, sndSw) = MakeToggleCard("Ses Efektleri", "Miyav, mırlama ve yumak", v => _settings.SoundEnabled = v);
        var (ambCard, ambSw) = MakeToggleCard("Kendi Kendine Ses", "Arada sessiz mırıl", v => _settings.AmbientCatSounds = v);
        _chkSound = sndSw; _chkAmbientSound = ambSw;
        sndToggles.Controls.Add(sndCard, 0, 0);
        sndToggles.Controls.Add(ambCard, 1, 0);
        cSound.Controls.Add(sndToggles);

        var sndCombos = new TableLayoutPanel { Tag = "card", ColumnCount = 4, RowCount = 1, Location = new Point(16, 110), Height = 34, BackColor = PatiTheme.BgCard };
        sndCombos.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
        sndCombos.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
        sndCombos.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        sndCombos.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        sndCombos.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _cmbSoundPack = new DarkComboBox { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 14, 2) };
        foreach (CatSoundPack sp in Enum.GetValues<CatSoundPack>()) _cmbSoundPack.Items.Add(PatiSettings.SoundPackDisplayName(sp));
        _cmbSoundPack.SelectedIndexChanged += (_, _) => { if (_loadingUi) return; _settings.SoundPack = (CatSoundPack)_cmbSoundPack.SelectedIndex; NotifyChange(); };

        _cmbAmbientFreq = new DarkComboBox { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2) };
        _cmbAmbientFreq.Items.AddRange(new[] { "Sık (15–35 sn)", "Normal (35–90 sn)", "Seyrek (90–180 sn)" });
        _cmbAmbientFreq.SelectedIndexChanged += (_, _) =>
        {
            if (_loadingUi) return;
            (_settings.AmbientSoundMinSec, _settings.AmbientSoundMaxSec) = _cmbAmbientFreq.SelectedIndex switch
            {
                0 => (15, 35),
                2 => (90, 180),
                _ => (35, 90)
            };
            NotifyChange();
        };

        sndCombos.Controls.Add(new Label { Tag = "muted", Text = "Ses Tipi:", ForeColor = PatiTheme.TextMuted, BackColor = PatiTheme.BgCard, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        sndCombos.Controls.Add(_cmbSoundPack, 1, 0);
        sndCombos.Controls.Add(new Label { Tag = "muted", Text = "Sıklık:", ForeColor = PatiTheme.TextMuted, BackColor = PatiTheme.BgCard, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 2, 0);
        sndCombos.Controls.Add(_cmbAmbientFreq, 3, 0);
        cSound.Controls.Add(sndCombos);

        var volRow = new Panel { Tag = "card", Location = new Point(16, 152), Height = 34, BackColor = PatiTheme.BgCard };
        var volLbl = new Label { Tag = "muted", Text = "Seviye:", ForeColor = PatiTheme.TextMuted, BackColor = PatiTheme.BgCard, Dock = DockStyle.Left, Width = 84, TextAlign = ContentAlignment.MiddleLeft };
        _trkVol = new AccentSlider(5, 100, _settings.SoundVolumePercent) { Dock = DockStyle.Fill, BackColor = PatiTheme.BgCard };
        _lblVol = new Label { Tag = "accent2", ForeColor = PatiTheme.Accent2, BackColor = PatiTheme.BgCard, Width = 54, TextAlign = ContentAlignment.MiddleRight, Dock = DockStyle.Right, Font = new Font("Segoe UI", 9.3f, FontStyle.Bold) };
        _trkVol.ValueChanged += (_, _) => { if (_loadingUi) return; _settings.SoundVolumePercent = _trkVol.Value; _lblVol.Text = $"%{_trkVol.Value}"; NotifyChange(saveNow: false); };
        var btnTestMeow = MakeBtn("Miyav Test", (_, _) => _world?.TestMeow(), accent: true);
        btnTestMeow.Dock = DockStyle.Right;
        btnTestMeow.Margin = new Padding(8, 0, 0, 0);
        var volSpacer = new Panel { Tag = "card", Dock = DockStyle.Right, Width = 10, BackColor = PatiTheme.BgCard };
        volRow.Controls.Add(_trkVol);
        volRow.Controls.Add(_lblVol);
        volRow.Controls.Add(volSpacer);
        volRow.Controls.Add(btnTestMeow);
        volRow.Controls.Add(volLbl);
        cSound.Controls.Add(volRow);

        // ── CARD 3: SİSTEM & KONTROL (2×3 compact cards) ───────────────────────
        var cSys = AddSysCard("SİSTEM & KONTROL", 180);
        var sysGrid = new TableLayoutPanel { Tag = "card", ColumnCount = 3, RowCount = 2, Location = new Point(16, 34), Height = 132, BackColor = PatiTheme.BgCard };
        for (int c = 0; c < 3; c++) sysGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3f));
        sysGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 65));
        sysGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 65));

        var (fsCard, fsSw) = MakeToggleCard("Tam Ekranda Gizle", "Oyunda %0 CPU", v => _settings.PauseWhenFullscreen = v);
        var (monCard, monSw) = MakeToggleCard("Tüm Ekranlar", $"{Screen.AllScreens.Length} ekranda ayrı kediler", v => _settings.EnableAllMonitors = v);
        var (hkCard, hkSw) = MakeToggleCard("Klavye Kısayolları", "Ctrl+Alt ve hızlı menü", v => _settings.EnableGlobalHotkeys = v);
        var (pauCard, pauSw) = MakeToggleCard("Duraklat", "Hareketi geçici durdur", v => _settings.Paused = v);
        var autoSw = new DarkSwitch("") { Size = new Size(44, 24) };
        autoSw.CheckedChanged += (_, _) => { if (_loadingUi) return; SetAutostart(autoSw.Checked); };
        var autoCard = new OptionToggleCard("Başlangıçta Aç", "Windows ile başlat", autoSw) { Dock = DockStyle.Fill, Margin = new Padding(3) };
        var (hidCard, hidSw) = MakeToggleCard("Kedileri Gizle", "Şimdilik ekrandan kaldır", v => _settings.Hidden = v);
        _chkFullscreen = fsSw; _chkAllMonitors = monSw; _chkHotkeys = hkSw; _chkPaused = pauSw; _chkAutostart = autoSw; _chkHidden = hidSw;

        sysGrid.Controls.Add(fsCard, 0, 0);
        sysGrid.Controls.Add(monCard, 1, 0);
        sysGrid.Controls.Add(hkCard, 2, 0);
        sysGrid.Controls.Add(pauCard, 0, 1);
        sysGrid.Controls.Add(autoCard, 1, 1);
        sysGrid.Controls.Add(hidCard, 2, 1);
        cSys.Controls.Add(sysGrid);

        // ── Bottom quick action row ────────────────────────────────────────────
        var actRow = new FlowLayoutPanel { Location = new Point(16, 0), Height = 40, WrapContents = false, BackColor = PatiTheme.BgWindow };
        actRow.Controls.Add(MakeBtn("Kısayollar...", (_, _) => OpenHotkeysDialog()));
        actRow.Controls.Add(MakeBtn("Ayarlar Klasörü", (_, _) => OpenSettingsDir()));
        actRow.Controls.Add(MakeBtn("Varsayılana Sıfırla", (_, _) => ResetAllSettings()));
        scroll.Controls.Add(actRow);

        void LayoutSysCards()
        {
            int vw = scrollPanel.ViewportWidth;
            int cw = Math.Max(640, vw - 32);
            int y = 10;
            foreach (var card in cards)
            {
                card.Bounds = new Rectangle(16, y, cw, card.Height);
                y += card.Height + 9;
            }
            int innerW = cw - 32;
            perfGrid.Width = innerW;
            sndToggles.Width = innerW;
            sndCombos.Width = innerW;
            volRow.Width = innerW;
            sysGrid.Width = innerW;
            actRow.Bounds = new Rectangle(16, y + 2, cw, 38);
            scrollPanel.SetContentHeight(y + 46);
        }

        scrollPanel.ContentLayoutNeeded += (_, _) => LayoutSysCards();
        scrollPanel.HandleCreated += (_, _) => LayoutSysCards();

        page.Controls.Add(scrollPanel);
        return page;
    }

    private DarkSwitch MakeSwitch(string text, Action<bool> setter)
    {
        var sw = new DarkSwitch(text);
        sw.CheckedChanged += (_, _) => { if (_loadingUi) return; setter(sw.Checked); NotifyChange(); };
        return sw;
    }

    private void LoadFromSettings()
    {
        _loadingUi = true;
        _trkCount!.Value = Math.Clamp(_settings.ActiveCatCount, 1, 3);
        _lblCount!.Text = $"{_settings.ActiveCatCount} Kedi";
        _cmbSlot!.SelectedIndex = Math.Clamp(_editingCatIdx, 0, 2);
        LoadSelectedCatFields();

        foreach (var sr in _screenScaleRows)
        {
            string dev = _cmbScaleScreen is not null ? (_selectedScaleDevice ?? sr.DeviceName) : sr.DeviceName;
            int v = (int)Math.Clamp(_settings.GetScaleForMonitor(dev), 55, 180);
            sr.Slider.Value = v;
            sr.ValueLabel.Text = $"%{v}";
        }
        _trkSpeed!.Value = (int)Math.Clamp(_settings.SpeedMultiplier * 100, 50, 200);
        _lblSpeed!.Text = $"{_settings.SpeedMultiplier:F2}×";
        _trkOpacity!.Value = (int)Math.Clamp(_settings.OpacityPercent, 55, 100);
        _lblOpacity!.Text = $"%{_trkOpacity.Value}";
        _chkNames!.Checked = _settings.ShowCatNames;
        _chkShadow!.Checked = _settings.ShowShadow;

        if (_settings.Season != SeasonTheme.Off) _lastActiveSeason = _settings.Season;
        SyncBehaviorChips();
        SyncSeasonControls();
        _chkAutoLaser!.Checked = _settings.AutoLaserMode;
        _chkWinJump!.Checked = _settings.JumpOnWindows;
        _chkIconJump!.Checked = _settings.JumpOnDesktopIcons;
        _chkCatsPlay!.Checked = _settings.CatsPlayTogether;
        _chkMiniLadder!.Checked = _settings.EnableMiniLadderAndSpots;
        _chkLook!.Checked = _settings.LookAtCursor;
        _chkHover!.Checked = _settings.ReactToHover;
        _chkFollowAlways!.Checked = _settings.FollowCursorAlways;

        _chkCactus!.Checked = _settings.EnableCactus;
        _chkCoffee!.Checked = _settings.EnableCoffee;
        _chkYarn!.Checked = _settings.EnableYarn;
        _chkBowl!.Checked = _settings.EnableFoodBowl;
        _chkPlant!.Checked = _settings.EnablePlant;
        _chkLamp!.Checked = _settings.EnableDeskLamp;
        _chkPropGravity!.Checked = _settings.PropGravity;
        _chkLockProps!.Checked = _settings.LockProps;

        _cmbFps!.SelectedIndex = _settings.TargetFps switch { 144 => 1, 72 => 2, 60 => 3, 30 => 4, _ => 0 };
        if (_cmbTheme is not null) _cmbTheme.SelectedIndex = (int)_settings.AppTheme;
        _chkSound!.Checked = _settings.SoundEnabled;
        _chkAmbientSound!.Checked = _settings.AmbientCatSounds;
        if (_cmbAmbientFreq is not null)
        {
            _cmbAmbientFreq.SelectedIndex = _settings.AmbientSoundMaxSec <= 45 ? 0
                : _settings.AmbientSoundMaxSec >= 120 ? 2 : 1;
        }
        if (_cmbSoundPack is not null) _cmbSoundPack.SelectedIndex = (int)_settings.SoundPack;
        _trkVol!.Value = Math.Clamp(_settings.SoundVolumePercent, 5, 100);
        _lblVol!.Text = $"%{_trkVol.Value}";
        _chkFullscreen!.Checked = _settings.PauseWhenFullscreen;
        _chkAllMonitors!.Checked = _settings.EnableAllMonitors;
        _chkHotkeys!.Checked = _settings.EnableGlobalHotkeys;
        _chkPaused!.Checked = _settings.Paused;
        _chkAutostart!.Checked = IsAutostartEnabled();
        _chkHidden!.Checked = _settings.Hidden;
        _loadingUi = false;
    }

    private void SyncAccessoryTiles()
    {
        var cur = _settings.Cats[Math.Clamp(_editingCatIdx, 0, _settings.Cats.Count - 1)].Accessory;
        foreach (var t in _accTiles)
        {
            t.Selected = t.Accessory == cur;
            t.Invalidate();
        }
    }

    private void LoadSelectedCatFields()
    {
        bool prev = _loadingUi;
        _loadingUi = true;
        var c = _settings.Cats[Math.Clamp(_editingCatIdx, 0, _settings.Cats.Count - 1)];
        _txtName!.Inner.Text = c.Name;
        _cmbBreed!.SelectedIndex = (int)c.Breed;
        SyncAccessoryTiles();
        _loadingUi = prev;
        _previewCanvas?.Invalidate();
    }

    private void RandomizeCurrentCat()
    {
        var rng = new Random();
        string[] names = { "Tarçın", "Pati", "Mırmır", "Bulut", "Zeytin", "Badem", "Karamel", "Lokum", "Duman", "Lila" };
        var c = _settings.Cats[_editingCatIdx];
        c.Name = names[rng.Next(names.Length)];
        c.Breed = (CatBreed)rng.Next(Enum.GetValues<CatBreed>().Length);
        c.Accessory = (CatAccessory)rng.Next(Enum.GetValues<CatAccessory>().Length);
        LoadSelectedCatFields();
        NotifyChange();
    }

    private void ResetAllSettings()
    {
        var def = new PatiSettings();
        def.Normalize();
        _settings.Cats = def.Cats;
        _settings.ActiveCatCount = def.ActiveCatCount;
        _settings.ShowCatNames = def.ShowCatNames;
        _settings.ScalePercent = def.ScalePercent;
        _settings.MonitorScales.Clear();
        _settings.MonitorShelves.Clear();
        _settings.SpeedMultiplier = def.SpeedMultiplier;
        _settings.OpacityPercent = def.OpacityPercent;
        _settings.ShowShadow = def.ShowShadow;
        _settings.BehaviorMode = def.BehaviorMode;
        _settings.JumpOnWindows = def.JumpOnWindows;
        _settings.JumpOnDesktopIcons = def.JumpOnDesktopIcons;
        _settings.CatsPlayTogether = def.CatsPlayTogether;
        _settings.EnableMiniLadderAndSpots = def.EnableMiniLadderAndSpots;
        _settings.AutoSwitchTopBottom = def.AutoSwitchTopBottom;
        _settings.SwitchIntervalMinSec = def.SwitchIntervalMinSec;
        _settings.SwitchIntervalMaxSec = def.SwitchIntervalMaxSec;
        _settings.EdgePreferencePercent = def.EdgePreferencePercent;
        _settings.RestRatioPercent = def.RestRatioPercent;
        _settings.StateDurationPreset = def.StateDurationPreset;
        _settings.LookAtCursor = def.LookAtCursor;
        _settings.ReactToHover = def.ReactToHover;
        _settings.FollowCursorAlways = def.FollowCursorAlways;
        _settings.AutoLaserMode = def.AutoLaserMode;
        _settings.LaserColor = def.LaserColor;
        _settings.EnableCactus = def.EnableCactus;
        _settings.EnableCoffee = def.EnableCoffee;
        _settings.EnableYarn = def.EnableYarn;
        _settings.EnableFoodBowl = def.EnableFoodBowl;
        _settings.EnablePlant = def.EnablePlant;
        _settings.EnableDeskLamp = def.EnableDeskLamp;
        _settings.PropGravity = def.PropGravity;
        _settings.LockProps = def.LockProps;
        _settings.SoundEnabled = def.SoundEnabled;
        _settings.AmbientCatSounds = def.AmbientCatSounds;
        _settings.AmbientSoundMinSec = def.AmbientSoundMinSec;
        _settings.AmbientSoundMaxSec = def.AmbientSoundMaxSec;
        _settings.SoundPack = def.SoundPack;
        _settings.AppTheme = def.AppTheme;
        _settings.SoundVolumePercent = def.SoundVolumePercent;
        _settings.PauseWhenFullscreen = def.PauseWhenFullscreen;
        _settings.EnableAllMonitors = def.EnableAllMonitors;
        _settings.EnableGlobalHotkeys = def.EnableGlobalHotkeys;
        _settings.HotkeyIcons = def.HotkeyIcons;
        _settings.HotkeySwitch = def.HotkeySwitch;
        _settings.HotkeyPlay = def.HotkeyPlay;
        _settings.HotkeyHide = def.HotkeyHide;
        _settings.HotkeyMenu = def.HotkeyMenu;
        _settings.Paused = def.Paused;
        _settings.EnableSnowMode = def.EnableSnowMode;
        _settings.Season = def.Season;
        _settings.SnowIntensity = def.SnowIntensity;
        _settings.Hidden = def.Hidden;
        _settings.TargetFps = def.TargetFps;
        LoadFromSettings();
        NotifyChange();
    }

    private void ScheduleSave()
    {
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private void FlushPendingSave()
    {
        if (_saveDebounceTimer.Enabled)
        {
            _saveDebounceTimer.Stop();
            _settings.Save();
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        FlushPendingSave();
        base.OnFormClosing(e);
    }

    private void NotifyChange(bool saveNow = true)
    {
        if (saveNow)
        {
            _saveDebounceTimer.Stop();
            _settings.Save();
        }
        else
        {
            ScheduleSave();
        }
        _onChanged();
        _previewCanvas?.Invalidate();
        foreach (var d in _demos) d.Invalidate();
        foreach (var t in _accTiles) t.Invalidate();
    }

    private void PaintPreviewCat(object? sender, PaintEventArgs e)
    {
        if (_previewCanvas is null) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int w = _previewCanvas.Width, h = _previewCanvas.Height;

        using (var floor = new SolidBrush(PatiTheme.FloorBg))
            g.FillRectangle(floor, 0, h - 44, w, 44);
        using (var edge = new Pen(PatiTheme.Border, 2f))
            g.DrawLine(edge, 0, h - 44, w, h - 44);

        var prof = _settings.Cats[Math.Clamp(_editingCatIdx, 0, _settings.Cats.Count - 1)];
        CatRenderer.DrawProp(g, PropKind.Cactus, 42, h - 44, 0.95f, _previewTime);
        CatRenderer.DrawProp(g, PropKind.CoffeeCup, w - 40, h - 44, 0.95f, _previewTime);

        CatAnimState state = _settings.BehaviorMode == CatBehaviorMode.CozySleep
            ? CatAnimState.Loaf
            : (MathF.Sin(_previewTime * 0.6f) > 0.3f ? CatAnimState.Walk : CatAnimState.Sit);

        CatRenderer.DrawCat(g, w * 0.5f, h - 44, new CatRenderInput
        {
            Breed = prof.Breed,
            Accessory = prof.Accessory,
            Name = prof.Name,
            ShowName = _settings.ShowCatNames,
            ShowShadow = _settings.ShowShadow,
            State = state,
            Facing = 1,
            Time = _previewTime,
            AnimPhase = _previewTime * 8f,
            Blink = (_previewTime % 4.0f) > 3.86f ? 1f : 0f,
            Scale = 1.65f,
            IsGrounded = true
        });
    }

    private void OpenHotkeysDialog()
    {
        using var dlg = new Form
        {
            Text = "PatiDesk — Klavye Kısayolları",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(560, 326),
            BackColor = PatiTheme.BgWindow,
            ForeColor = PatiTheme.TextMain,
            Font = new Font("Segoe UI", 9.3f)
        };
        PatiTheme.ApplyDarkTitleBar(dlg.Handle);

        var tbl = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            Padding = new Padding(18, 16, 18, 12),
            BackColor = PatiTheme.BgWindow
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));

        var items = new (string Label, HotkeyAction Action, HotkeyBinding Binding)[]
        {
            ("İkona Zıplat!", HotkeyAction.JumpIcons, _settings.HotkeyIcons),
            ("Üst ↔ Alt Geç!", HotkeyAction.SwitchLevel, _settings.HotkeySwitch),
            ("Kedileri Oynat!", HotkeyAction.CatsPlay, _settings.HotkeyPlay),
            ("Kedileri Gizle / Göster", HotkeyAction.ToggleHide, _settings.HotkeyHide),
            ("Hızlı Komut Menüsü (Pati)", HotkeyAction.QuickMenu, _settings.HotkeyMenu)
        };

        var statusLabels = new List<(HotkeyAction Action, HotkeyBinding Binding, Label Lbl)>();
        void RefreshStatuses()
        {
            foreach (var (act, bnd, lbl) in statusLabels)
            {
                if (!_settings.EnableGlobalHotkeys || !bnd.Enabled)
                {
                    lbl.Text = "Kapalı";
                    lbl.ForeColor = PatiTheme.TextMuted;
                }
                else if (_hotkeys is null)
                {
                    lbl.Text = "Hazır";
                    lbl.ForeColor = PatiTheme.Accent;
                }
                else if (_hotkeys.IsRegistered(act))
                {
                    lbl.Text = "Aktif";
                    lbl.ForeColor = Color.FromArgb(118, 224, 152);
                }
                else
                {
                    lbl.Text = "Çakışma!";
                    lbl.ForeColor = Color.FromArgb(255, 118, 122);
                }
            }
        }

        int r = 0;
        foreach (var (label, action, binding) in items)
        {
            tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            var sw = new DarkSwitch(label) { Checked = binding.Enabled, Dock = DockStyle.Fill };
            sw.CheckedChanged += (_, _) => { binding.Enabled = sw.Checked; NotifyChange(); RefreshStatuses(); };

            var mods = new DarkComboBox { Dock = DockStyle.Fill, Margin = new Padding(4, 6, 4, 6) };
            mods.Items.AddRange(new[] { "Ctrl+Alt", "Ctrl+Shift", "Alt+Shift", "Ctrl+Alt+Shift" });
            mods.SelectedIndex = (binding.Ctrl, binding.Alt, binding.Shift) switch
            {
                (true, false, true) => 1,
                (false, true, true) => 2,
                (true, true, true) => 3,
                _ => 0
            };
            mods.SelectedIndexChanged += (_, _) =>
            {
                (binding.Ctrl, binding.Alt, binding.Shift) = mods.SelectedIndex switch
                {
                    1 => (true, false, true),
                    2 => (false, true, true),
                    3 => (true, true, true),
                    _ => (true, true, false)
                };
                NotifyChange();
                RefreshStatuses();
            };

            var keyCmb = new DarkComboBox { Dock = DockStyle.Fill, Margin = new Padding(4, 6, 4, 6) };
            keyCmb.Items.AddRange(HotkeyBinding.AllowedKeys);
            int kIdx = Array.IndexOf(HotkeyBinding.AllowedKeys, binding.Key.ToUpperInvariant());
            keyCmb.SelectedIndex = kIdx >= 0 ? kIdx : 0;
            keyCmb.SelectedIndexChanged += (_, _) =>
            {
                if (keyCmb.SelectedIndex >= 0)
                {
                    binding.Key = HotkeyBinding.AllowedKeys[keyCmb.SelectedIndex];
                    NotifyChange();
                    RefreshStatuses();
                }
            };

            var stLbl = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 9.0f, FontStyle.Bold), BackColor = PatiTheme.BgWindow };
            statusLabels.Add((action, binding, stLbl));

            tbl.Controls.Add(sw, 0, r);
            tbl.Controls.Add(mods, 1, r);
            tbl.Controls.Add(keyCmb, 2, r);
            tbl.Controls.Add(stLbl, 3, r);
            r++;
        }

        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        var btnClose = MakeBtn("Tamam", (_, _) => dlg.Close(), accent: true);
        btnClose.Dock = DockStyle.Right;
        btnClose.Margin = new Padding(0, 12, 0, 0);
        var footerPanel = new Panel { Dock = DockStyle.Fill, BackColor = PatiTheme.BgWindow };
        var hintLbl = new Label
        {
            Text = "Çakışma varsa başka bir tuş kombinasyonu seç; anında uygulanır.",
            ForeColor = PatiTheme.TextMuted,
            BackColor = PatiTheme.BgWindow,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        footerPanel.Controls.Add(hintLbl);
        footerPanel.Controls.Add(btnClose);
        tbl.Controls.Add(footerPanel, 0, r);
        tbl.SetColumnSpan(footerPanel, 4);

        dlg.Controls.Add(tbl);
        RefreshStatuses();
        dlg.ShowDialog(this);
    }

    private static void OpenSettingsDir()
    {
        try
        {
            Directory.CreateDirectory(PatiSettings.SettingsDir);
            Process.Start(new ProcessStartInfo("explorer.exe", PatiSettings.SettingsDir) { UseShellExecute = true });
        }
        catch { }
    }

    public static bool IsAutostartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false);
            return key?.GetValue("PatiDesk") is string s && !string.IsNullOrEmpty(s);
        }
        catch { return false; }
    }

    public static void SetAutostart(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (key is null) return;
            if (enabled) key.SetValue("PatiDesk", $"\"{Application.ExecutablePath}\"");
            else key.DeleteValue("PatiDesk", false);
        }
        catch { }
    }

    public void ApplyLiveTheme()
    {
        bool prev = _loadingUi;
        _loadingUi = true;
        if (_cmbTheme is not null) _cmbTheme.SelectedIndex = (int)_settings.AppTheme;
        _loadingUi = prev;
        RefreshThemeTree();
    }

    private void RefreshThemeTree()
    {
        BackColor = PatiTheme.BgWindow;
        ForeColor = PatiTheme.TextMain;
        PatiTheme.ApplyDarkTitleBar(Handle);
        void Rec(Control c)
        {
            if (c is RoundedCardPanel || c.Tag as string == "card") c.BackColor = PatiTheme.BgCard;
            else if (c.Tag as string == "header") c.BackColor = PatiTheme.BgHeader;
            else if (c.Tag as string == "border") c.BackColor = PatiTheme.Border;
            else if (c is OptionToggleCard otc) { otc.BackColor = PatiTheme.BgCard; otc.RefreshTheme(); }
            else if (c is PropPreviewCard ppc) { ppc.RefreshTheme(); }
            else if (c is AccessoryPreviewTile apt) { apt.BackColor = PatiTheme.BgWindow; apt.Invalidate(); }
            else if (c is ThemedScrollPanel tsp) { tsp.RefreshTheme(); }
            else if (c is BehaviorDemoCanvas bdc) { bdc.BackColor = PatiTheme.BgCard; bdc.Invalidate(); }
            else if (c is EdgePreferenceBar epb) { epb.BackColor = PatiTheme.BgCard; epb.Invalidate(); }
            else if (c is RestBalanceBar rbb) { rbb.BackColor = PatiTheme.BgCard; rbb.Invalidate(); }
            else if (c is SelectableChip sc) { sc.BackColor = PatiTheme.BgCard; sc.Invalidate(); }
            else if (c is DarkSwitch ds && ds.Parent?.Tag as string == "card") ds.BackColor = PatiTheme.BgCard;
            else if (c is DoubleBufferedPanel) c.BackColor = PatiTheme.BgControl;
            else if (c is DarkTextBox dtb) { dtb.BackColor = PatiTheme.BgControl; dtb.Inner.BackColor = PatiTheme.BgControl; dtb.Inner.ForeColor = PatiTheme.TextMain; }
            else if (c is Label lbl)
            {
                if (lbl.Tag as string == "accent") lbl.ForeColor = PatiTheme.Accent;
                else if (lbl.Tag as string == "accent2") lbl.ForeColor = PatiTheme.Accent2;
                else if (lbl.Tag as string == "muted") lbl.ForeColor = PatiTheme.TextMuted;
                if (lbl.Parent is RoundedCardPanel || lbl.Parent?.Tag as string == "card") lbl.BackColor = PatiTheme.BgCard;
                else if (lbl.Parent?.Tag as string == "header") lbl.BackColor = PatiTheme.BgHeader;
                else lbl.BackColor = PatiTheme.BgWindow;
            }
            else if (c is Panel or TableLayoutPanel or FlowLayoutPanel)
            {
                if (c.Parent is RoundedCardPanel || c.Parent?.Tag as string == "card") c.BackColor = PatiTheme.BgCard;
                else if (c.Parent?.Tag as string == "header") c.BackColor = PatiTheme.BgHeader;
                else c.BackColor = PatiTheme.BgWindow;
            }
            c.Invalidate();
            foreach (Control ch in c.Controls) Rec(ch);
        }
        foreach (Control ch in Controls) Rec(ch);
        Invalidate(true);
    }

    private static Label MakeValLabel() => new() { Tag = "accent2", ForeColor = PatiTheme.Accent2, AutoSize = false, Width = 62, TextAlign = ContentAlignment.MiddleRight, Dock = DockStyle.Right, Font = new Font("Segoe UI", 9.3f, FontStyle.Bold), BackColor = PatiTheme.BgWindow };

    private static DarkButton MakeBtn(string text, EventHandler onClick, bool accent = false)
    {
        var b = new DarkButton(text, accent) { Margin = new Padding(0, 0, 8, 0) };
        b.Click += onClick;
        return b;
    }

    private void SyncSeasonControls()
    {
        bool prev = _loadingUi;
        _loadingUi = true;
        bool active = _settings.EnableSnowMode && _settings.Season != SeasonTheme.Off;
        var shown = active ? _settings.Season : SeasonTheme.Off;
        for (int i = 0; i < _seasonChips.Count && i < SeasonMenuOrder.Length; i++)
            _seasonChips[i].Selected = SeasonMenuOrder[i] == shown;
        if (_btnSeasonToggle is not null)
        {
            _btnSeasonToggle.Text = active ? "Mevsimi Kapat" : "Mevsimi Aç";
            _btnSeasonToggle.Invalidate();
        }
        _loadingUi = prev;
    }

    private void ApplyMonitorScale(string deviceName, bool isPrimary, float percent, bool saveNow = true)
    {
        if (_world is not null)
        {
            _world.SetScaleForMonitor(deviceName, percent, saveNow);
        }
        else
        {
            _settings.SetScaleForMonitor(deviceName, percent, isPrimary);
            if (saveNow) _settings.Save();
        }
        if (saveNow) _saveDebounceTimer.Stop();
        else ScheduleSave();
        _previewCanvas?.Invalidate();
    }

    private void AdjustMonitorScaleUi(string deviceName, bool isPrimary, float delta)
    {
        float next = Math.Clamp(MathF.Round(_settings.GetScaleForMonitor(deviceName) + delta), 55f, 180f);
        ApplyMonitorScale(deviceName, isPrimary, next);
        _loadingUi = true;
        foreach (var sr in _screenScaleRows)
        {
            bool match = _cmbScaleScreen is not null || string.Equals(sr.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase);
            if (match)
            {
                sr.Slider.Value = (int)next;
                sr.ValueLabel.Text = $"%{(int)next}";
            }
        }
        _loadingUi = false;
    }

    private void AdjustScaleUi(float delta)
    {
        var curScr = Screen.FromControl(this);
        AdjustMonitorScaleUi(curScr.DeviceName, curScr.Primary, delta);
    }

    private static void AddRow(TableLayoutPanel t, ref int row, string label, Control ctrl, int rowHeight = 42)
    {
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, rowHeight));
        t.Controls.Add(new Label { Tag = "muted", Text = label, ForeColor = PatiTheme.TextMuted, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, BackColor = PatiTheme.BgWindow }, 0, row);
        ctrl.Dock = DockStyle.Fill;
        ctrl.Margin = new Padding(0, 4, 0, 4);
        t.Controls.Add(ctrl, 1, row);
        row++;
    }

    private static void AddSliderRow(TableLayoutPanel t, ref int row, string label, AccentSlider slider, Label valLbl)
    {
        var host = new Panel { Dock = DockStyle.Fill, Height = 32, Margin = new Padding(0, 3, 0, 3), BackColor = PatiTheme.BgWindow };
        slider.Dock = DockStyle.Fill;
        host.Controls.Add(slider);
        host.Controls.Add(valLbl);
        AddRow(t, ref row, label, host);
    }

    private static void AddFullRow(TableLayoutPanel t, ref int row, Control ctrl, int height = 36)
    {
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        ctrl.Dock = DockStyle.Fill;
        t.Controls.Add(ctrl, 0, row);
        t.SetColumnSpan(ctrl, 2);
        row++;
    }

    private sealed class EdgePreferenceBar : Control
    {
        private readonly PatiSettings _settings;
        public EdgePreferenceBar(PatiSettings settings)
        {
            _settings = settings;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PatiTheme.BgCard;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(PatiTheme.BgCard);
            using var frame = PatiTheme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 4f);
            using var bg = new SolidBrush(PatiTheme.BgControl);
            g.FillPath(bg, frame);

            float p = Math.Clamp(_settings.EdgePreferencePercent / 100f, 0f, 1f);
            int edgeA = (int)(55 + p * 185);
            int midA = (int)(160 * (1f - p * 0.85f));
            float ew = (Width - 6f) * 0.28f;
            using (var eb = new SolidBrush(Color.FromArgb(edgeA, PatiTheme.Accent)))
            {
                g.FillRectangle(eb, 3f, 3f, ew, Height - 6f);
                g.FillRectangle(eb, Width - 3f - ew, 3f, ew, Height - 6f);
            }
            if (midA > 8)
            {
                using var mb = new SolidBrush(Color.FromArgb(midA, PatiTheme.TextMuted));
                g.FillRectangle(mb, 3f + ew + 2f, 5f, Math.Max(2f, Width - 6f - ew * 2f - 4f), Height - 10f);
            }
            using var pen = new Pen(PatiTheme.Border, 1f);
            g.DrawPath(pen, frame);
        }
    }

    private sealed class RestBalanceBar : Control
    {
        private readonly PatiSettings _settings;
        public RestBalanceBar(PatiSettings settings)
        {
            _settings = settings;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PatiTheme.BgCard;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(PatiTheme.BgCard);
            using var frame = PatiTheme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 4f);
            using var bg = new SolidBrush(PatiTheme.BgControl);
            g.FillPath(bg, frame);

            float r = Math.Clamp(_settings.RestRatioPercent / 100f, 0f, 1f);
            float inner = Width - 6f;
            float restW = inner * r;
            float actW = inner - restW;
            if (restW >= 1f)
            {
                using var rb = new SolidBrush(PatiTheme.Accent);
                g.FillRectangle(rb, 3f, 3f, restW, Height - 6f);
            }
            if (actW >= 1f)
            {
                using var ab = new SolidBrush(Color.FromArgb(140, PatiTheme.TextMuted));
                g.FillRectangle(ab, 3f + restW + (restW >= 1f ? 1f : 0f), 5f, Math.Max(1f, actW - (restW >= 1f ? 1f : 0f)), Height - 10f);
            }
            using var pen = new Pen(PatiTheme.Border, 1f);
            g.DrawPath(pen, frame);
        }
    }

    private sealed class SelectableChip : Control
    {
        private static readonly Font TitleBoldFont = new("Segoe UI", 9.0f, FontStyle.Bold);
        private static readonly Font TitleRegFont = new("Segoe UI", 9.0f, FontStyle.Regular);
        private static readonly Font SubFont = new("Segoe UI", 7.6f);
        private static readonly Font ChipBoldFont = new("Segoe UI", 8.8f, FontStyle.Bold);
        private static readonly Font ChipRegFont = new("Segoe UI", 8.8f, FontStyle.Regular);

        private readonly string _title;
        private readonly string? _sub;
        private readonly Color? _dot;
        private bool _selected;
        private bool _hover;

        public bool Selected
        {
            get => _selected;
            set { if (_selected != value) { _selected = value; Invalidate(); } }
        }

        public SelectableChip(string title, Color? dot, string? sub = null)
        {
            _title = title;
            _dot = dot;
            _sub = sub;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PatiTheme.BgCard;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? PatiTheme.BgCard);

            using var path = PatiTheme.RoundRect(new RectangleF(0.6f, 0.6f, Width - 1.5f, Height - 1.5f), 9f);
            Color fill = _selected
                ? Color.FromArgb(46, PatiTheme.Accent)
                : (_hover ? PatiTheme.BgControlHover : PatiTheme.BgControl);
            // Blend tinted accent over card bg so alpha feels solid & crisp
            using (var baseBg = new SolidBrush(PatiTheme.BgControl)) g.FillPath(baseBg, path);
            using (var bg = new SolidBrush(fill)) g.FillPath(bg, path);
            using (var pen = new Pen(_selected ? PatiTheme.Accent : (_hover ? PatiTheme.Border : Color.FromArgb(140, PatiTheme.Border)), _selected ? 1.5f : 1f))
                g.DrawPath(pen, path);

            if (!string.IsNullOrEmpty(_sub))
            {
                var tf = _selected ? TitleBoldFont : TitleRegFont;
                using var tb = new SolidBrush(_selected ? PatiTheme.Accent : PatiTheme.TextMain);
                using var sb = new SolidBrush(PatiTheme.TextMuted);
                var ts = g.MeasureString(_title, tf);
                var ss = g.MeasureString(_sub, SubFont);
                float gap = 1.5f;
                float totalH = ts.Height + gap + ss.Height;
                float topY = (Height - totalH) * 0.5f;
                g.DrawString(_title, tf, tb, (Width - ts.Width) * 0.5f, topY);
                g.DrawString(_sub, SubFont, sb, (Width - ss.Width) * 0.5f, topY + ts.Height + gap);
            }
            else
            {
                var tf = _selected ? ChipBoldFont : ChipRegFont;
                using var tb = new SolidBrush(_selected ? PatiTheme.Accent : PatiTheme.TextMain);
                var ts = g.MeasureString(_title, tf);
                float dotW = _dot.HasValue ? 13f : 0f;
                float sx = (Width - (ts.Width + dotW)) * 0.5f;
                if (_dot is Color dc)
                {
                    using var db = new SolidBrush(dc);
                    g.FillEllipse(db, sx, (Height - 8f) * 0.5f, 8f, 8f);
                    sx += 13f;
                }
                g.DrawString(_title, tf, tb, sx, (Height - ts.Height) * 0.5f);
            }
        }
    }

    private sealed class AccessoryPreviewTile : Control
    {
        private static readonly Font LabelFont = new("Segoe UI", 7.6f, FontStyle.Regular);
        private static readonly Font LabelBoldFont = new("Segoe UI", 7.6f, FontStyle.Bold);
        private readonly Func<CatBreed> _getBreed;
        private readonly string _shortLabel;
        private bool _hover;

        public CatAccessory Accessory { get; }
        public bool Selected { get; set; }

        public AccessoryPreviewTile(CatAccessory accessory, string shortLabel, Func<CatBreed> getBreed)
        {
            Accessory = accessory;
            _shortLabel = shortLabel;
            _getBreed = getBreed;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PatiTheme.BgWindow;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? PatiTheme.BgWindow);

            var r = new RectangleF(0.6f, 0.6f, Width - 1.5f, Height - 1.5f);
            using var path = PatiTheme.RoundRect(r, 8f);
            using (var bg = new SolidBrush(Selected ? Color.FromArgb(46, PatiTheme.Accent) : (_hover ? PatiTheme.BgControlHover : PatiTheme.BgCard)))
            {
                using (var baseBg = new SolidBrush(PatiTheme.BgCard)) g.FillPath(baseBg, path);
                g.FillPath(bg, path);
            }

            var prevClip = g.Clip;
            g.SetClip(path, CombineMode.Intersect);
            CatRenderer.DrawCat(g, Width * 0.5f, Height - 19f, new CatRenderInput
            {
                Breed = _getBreed(),
                Accessory = Accessory,
                State = CatAnimState.Sit,
                Facing = 1,
                Scale = 0.62f,
                ShowShadow = false,
                IsGrounded = true
            });

            // Subtle bottom label strip so cat paws never overlap text!
            using (var strip = new SolidBrush(Color.FromArgb(205, PatiTheme.BgCard)))
                g.FillRectangle(strip, 0, Height - 18f, Width, 18f);
            g.Clip = prevClip;

            using var pen = new Pen(Selected ? PatiTheme.Accent : (_hover ? PatiTheme.Border : Color.FromArgb(145, PatiTheme.Border)), Selected ? 1.5f : 1f);
            g.DrawPath(pen, path);

            var f = Selected ? LabelBoldFont : LabelFont;
            using var b = new SolidBrush(Selected ? PatiTheme.Accent : PatiTheme.TextMain);
            var sz = g.MeasureString(_shortLabel, f);
            g.DrawString(_shortLabel, f, b, (Width - sz.Width) * 0.5f, Height - 18f + (18f - sz.Height) * 0.5f);
        }
    }

    private sealed class PropPreviewCard : Panel
    {
        private static readonly Font OffFont = new("Segoe UI", 7.2f, FontStyle.Bold);
        private readonly PropKind _kind;
        private readonly DarkSwitch _sw;
        private readonly Label _title;
        private readonly Label _sub;
        private readonly Panel _canvas;
        private float _t;
        private bool _hover;

        public PropPreviewCard(PropKind kind, string title, string subtitle, DarkSwitch sw)
        {
            _kind = kind;
            _sw = sw;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PatiTheme.BgCard;

            _canvas = new DoubleBufferedPanel { BackColor = PatiTheme.BgHeader, Cursor = Cursors.Hand };
            _canvas.Paint += PaintProp;

            _title = new Label
            {
                Text = title,
                UseMnemonic = false,
                ForeColor = PatiTheme.TextMain,
                BackColor = PatiTheme.BgCard,
                Font = new Font("Segoe UI", 9.6f, FontStyle.Bold),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            _sub = new Label
            {
                Text = subtitle,
                UseMnemonic = false,
                ForeColor = PatiTheme.TextMuted,
                BackColor = PatiTheme.BgCard,
                Font = new Font("Segoe UI", 8.0f),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            _sw.BackColor = PatiTheme.BgCard;
            _sw.Anchor = AnchorStyles.None;

            Controls.Add(_canvas);
            Controls.Add(_title);
            Controls.Add(_sub);
            Controls.Add(_sw);

            void Wire(Control c)
            {
                c.MouseEnter += (_, _) => { _hover = true; RefreshBg(); };
                c.MouseLeave += (_, _) => { _hover = false; RefreshBg(); };
            }
            Wire(this); Wire(_canvas); Wire(_title); Wire(_sub);
            Click += (_, _) => _sw.Checked = !_sw.Checked;
            _canvas.Click += (_, _) => _sw.Checked = !_sw.Checked;
            _title.Click += (_, _) => _sw.Checked = !_sw.Checked;
            _sub.Click += (_, _) => _sw.Checked = !_sw.Checked;
            _sw.CheckedChanged += (_, _) => { _canvas.Invalidate(); Invalidate(); };
        }

        public void AdvanceTime(float dt)
        {
            _t += dt;
            if (Visible) _canvas.Invalidate();
        }

        private void PaintProp(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(_hover ? PatiTheme.BgControlHover : PatiTheme.BgCard);

            int w = _canvas.Width, h = _canvas.Height;
            var r = new RectangleF(0.6f, 0.6f, w - 1.5f, h - 1.5f);
            using var frame = PatiTheme.RoundRect(r, 9f);
            using (var bg = new SolidBrush(PatiTheme.BgControl)) g.FillPath(bg, frame);

            var prevClip = g.Clip;
            g.SetClip(frame, CombineMode.Intersect);

            float floorY = h - 18f;
            using (var fb = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
                g.FillRectangle(fb, 0, floorY, w, h - floorY);
            using (var fl = new Pen(Color.FromArgb(80, PatiTheme.Border), 1f))
                g.DrawLine(fl, 0, floorY, w, floorY);

            float wobble = _kind is PropKind.Cactus or PropKind.MonsteraPlant ? MathF.Sin(_t * 1.9f) * 3.0f : 0f;
            float spin = _kind == PropKind.YarnBall ? _t * 1.4f : 0f;
            CatRenderer.DrawProp(g, _kind, w * 0.5f, floorY, 1.48f, _t, wobble, spin);

            if (!_sw.Checked)
            {
                using var dim = new SolidBrush(Color.FromArgb(148, PatiTheme.BgCard));
                g.FillRectangle(dim, 0, 0, w, h);
                using var ob = new SolidBrush(Color.FromArgb(220, PatiTheme.TextMuted));
                var osz = g.MeasureString("KAPALI", OffFont);
                g.DrawString("KAPALI", OffFont, ob, (w - osz.Width) * 0.5f, 7f);
            }

            g.Clip = prevClip;
        }

        private void LayoutInner()
        {
            const int pad = 12;
            const int footerH = 52;
            int ch = Math.Max(68, Height - pad * 2 - footerH);
            _canvas.Bounds = new Rectangle(pad, pad, Math.Max(40, Width - pad * 2), ch);

            int fy = pad + ch + 10;
            _sw.Location = new Point(Math.Max(pad, Width - _sw.Width - pad), fy + Math.Max(0, (footerH - 10 - _sw.Height) / 2));
            int maxTextW = Math.Max(50, Width - _sw.Width - pad * 3);
            _title.MaximumSize = new Size(maxTextW, 0);
            _sub.MaximumSize = new Size(maxTextW, 0);
            int th = _title.PreferredHeight;
            int sh = _sub.PreferredHeight;
            int ty = fy + Math.Max(0, (footerH - 10 - (th + 2 + sh)) / 2);
            _title.Location = new Point(pad, ty);
            _sub.Location = new Point(pad, ty + th + 2);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutInner(); }
        protected override void OnLayout(LayoutEventArgs levent) { base.OnLayout(levent); LayoutInner(); }

        private void RefreshBg()
        {
            Color bg = _hover ? PatiTheme.BgControlHover : PatiTheme.BgCard;
            _title.BackColor = bg;
            _sub.BackColor = bg;
            _sw.BackColor = bg;
            _canvas.BackColor = bg;
            _canvas.Invalidate();
            Invalidate();
        }

        public void RefreshTheme()
        {
            _title.ForeColor = PatiTheme.TextMain;
            _sub.ForeColor = PatiTheme.TextMuted;
            RefreshBg();
            _canvas.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(PatiTheme.BgWindow);
            using var path = PatiTheme.RoundRect(new RectangleF(0.6f, 0.6f, Width - 1.5f, Height - 1.5f), 11f);
            using var bg = new SolidBrush(_hover ? PatiTheme.BgControlHover : PatiTheme.BgCard);
            g.FillPath(bg, path);
            using var pen = new Pen(_sw.Checked ? Color.FromArgb(165, PatiTheme.Accent) : PatiTheme.Border, _sw.Checked ? 1.4f : 1f);
            g.DrawPath(pen, path);
        }
    }

    private sealed class OptionToggleCard : Panel
    {
        private readonly DarkSwitch _sw;
        private readonly Label _title;
        private readonly Label _sub;
        private bool _hover;

        public OptionToggleCard(string title, string subtitle, DarkSwitch sw)
        {
            _sw = sw;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PatiTheme.BgCard;

            _title = new Label
            {
                Text = title,
                UseMnemonic = false,
                ForeColor = PatiTheme.TextMain,
                BackColor = PatiTheme.BgControl,
                Font = new Font("Segoe UI", 9.2f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(12, 10),
                Cursor = Cursors.Hand
            };
            _sub = new Label
            {
                Text = subtitle,
                UseMnemonic = false,
                ForeColor = PatiTheme.TextMuted,
                BackColor = PatiTheme.BgControl,
                Font = new Font("Segoe UI", 7.9f),
                AutoSize = true,
                Location = new Point(12, 31),
                Cursor = Cursors.Hand
            };
            sw.BackColor = PatiTheme.BgControl;
            sw.Anchor = AnchorStyles.None;
            Controls.Add(_title);
            Controls.Add(_sub);
            Controls.Add(sw);

            void Wire(Control c)
            {
                c.MouseEnter += (_, _) => { _hover = true; RefreshBg(); };
                c.MouseLeave += (_, _) => { _hover = false; RefreshBg(); };
            }
            Wire(this); Wire(_title); Wire(_sub);
            Click += (_, _) => sw.Checked = !sw.Checked;
            _title.Click += (_, _) => sw.Checked = !sw.Checked;
            _sub.Click += (_, _) => sw.Checked = !sw.Checked;
            sw.CheckedChanged += (_, _) => Invalidate();
        }

        private void PositionSwitch()
        {
            _sw.Location = new Point(Math.Max(12, Width - _sw.Width - 10), Math.Max(4, (Height - _sw.Height) / 2));
            int maxTextW = Math.Max(60, Width - _sw.Width - 28);
            _title.MaximumSize = new Size(maxTextW, 0);
            _sub.MaximumSize = new Size(maxTextW, 0);
            int th = _title.PreferredHeight;
            int sh = _sub.PreferredHeight;
            int gap = 3;
            int topY = Math.Max(4, (Height - (th + gap + sh)) / 2);
            _title.Location = new Point(12, topY);
            _sub.Location = new Point(12, topY + th + gap);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PositionSwitch();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            PositionSwitch();
        }

        private void RefreshBg()
        {
            Color bg = _hover ? PatiTheme.BgControlHover : PatiTheme.BgControl;
            _title.BackColor = bg;
            _sub.BackColor = bg;
            _sw.BackColor = bg;
            Invalidate();
        }

        public void RefreshTheme()
        {
            _title.ForeColor = PatiTheme.TextMain;
            _sub.ForeColor = PatiTheme.TextMuted;
            RefreshBg();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(PatiTheme.BgCard);
            using var path = PatiTheme.RoundRect(new RectangleF(0.6f, 0.6f, Width - 1.5f, Height - 1.5f), 10f);
            using var bg = new SolidBrush(_hover ? PatiTheme.BgControlHover : PatiTheme.BgControl);
            g.FillPath(bg, path);
            using var pen = new Pen(_sw.Checked ? Color.FromArgb(145, PatiTheme.Accent) : PatiTheme.Border, 1f);
            g.DrawPath(pen, path);
        }
    }

    private sealed class RoundedCardPanel : Panel
    {
        public RoundedCardPanel() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); BackColor = PatiTheme.BgCard; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? PatiTheme.BgWindow);
            using var path = PatiTheme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 10f);
            using var bg = new SolidBrush(PatiTheme.BgCard);
            using var brd = new Pen(PatiTheme.Border, 1f);
            g.FillPath(bg, path);
            g.DrawPath(brd, path);
        }
    }

    private sealed class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel() { DoubleBuffered = true; ResizeRedraw = true; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            FlushPendingSave();
            _saveDebounceTimer.Dispose();
            _previewTimer.Dispose();
            _footTip.Dispose();
        }
        base.Dispose(disposing);
    }
}
