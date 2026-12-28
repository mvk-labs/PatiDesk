using System.Drawing;
using System.Windows.Forms;

namespace PatiDesk;

public sealed class TrayAppContext : ApplicationContext
{
    private readonly PatiSettings _settings;
    private readonly MultiMonitorWorldHost _world;
    private readonly GlobalHotkeys _hotkeys;
    private readonly NotifyIcon _tray;
    private readonly Icon _icon;
    private SettingsForm? _settingsForm;
    private QuickPaletteForm? _paletteForm;

    public TrayAppContext(PatiSettings settings)
    {
        _settings = settings;
        _icon = IconBuilder.CreateTrayIcon(32);

        _world = new MultiMonitorWorldHost(_settings, ShowQuickContextMenu);
        _hotkeys = new GlobalHotkeys(HandleHotkey);
        _hotkeys.Apply(_settings);

        _tray = new NotifyIcon
        {
            Icon = _icon,
            Text = "PatiDesk — Masaüstü Kedisi",
            Visible = true,
            ContextMenuStrip = BuildMenu(clickedCatIdx: null, clickedDeviceName: null)
        };
        _tray.DoubleClick += (_, _) => OpenSettings();
        _tray.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                _tray.ContextMenuStrip = BuildMenu(clickedCatIdx: null, clickedDeviceName: null);
        };
    }

    private void HandleHotkey(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.JumpIcons: _world.JumpToNearestIcon(); break;
            case HotkeyAction.SwitchLevel: _world.SwitchLevelNow(); break;
            case HotkeyAction.CatsPlay: _world.TriggerCatsPlay(); break;
            case HotkeyAction.ToggleHide:
                _settings.Hidden = !_settings.Hidden;
                ApplyAndSave();
                break;
            case HotkeyAction.QuickMenu:
                ShowQuickPalette();
                break;
        }
    }

    private void ShowQuickPalette()
    {
        if (_paletteForm is { IsDisposed: false })
        {
            _paletteForm.Close();
            _paletteForm = null;
            return;
        }
        _paletteForm = new QuickPaletteForm(_settings, HandleHotkey, OpenSettings);
        _paletteForm.FormClosed += (_, _) => _paletteForm = null;
        _paletteForm.Show();
        _paletteForm.Activate();
    }

    private ContextMenuStrip BuildMenu(int? clickedCatIdx, string? clickedDeviceName = null)
    {
        var menu = new ContextMenuStrip
        {
            Renderer = new DarkMenuRenderer(),
            BackColor = PatiTheme.BgCard,
            ForeColor = PatiTheme.TextMain
        };

        var miOpen = new ToolStripMenuItem("Ayarlar...") { Font = new Font(menu.Font, FontStyle.Bold) };
        miOpen.Click += (_, _) => OpenSettings();
        menu.Items.Add(miOpen);
        menu.Items.Add(new ToolStripSeparator());

        // Everyday quick actions right at the top
        menu.Items.Add("Kediyi Sev", null, (_, _) => _world.PetAllCats());
        menu.Items.Add("Çağır", null, (_, _) => _world.SummonAllCats());
        menu.Items.Add("Uyut / Uyandır", null, (_, _) => _world.ToggleSleepAllCats());

        var actionsMenu = new ToolStripMenuItem("Oyun & Hareket");
        string hkIcons = _settings.EnableGlobalHotkeys && _settings.HotkeyIcons.Enabled ? $" ({_settings.HotkeyIcons.Format()})" : "";
        string hkSwitch = _settings.EnableGlobalHotkeys && _settings.HotkeySwitch.Enabled ? $" ({_settings.HotkeySwitch.Format()})" : "";
        string hkPlay = _settings.EnableGlobalHotkeys && _settings.HotkeyPlay.Enabled ? $" ({_settings.HotkeyPlay.Format()})" : "";
        string hkMenu = _settings.EnableGlobalHotkeys && _settings.HotkeyMenu.Enabled ? $" ({_settings.HotkeyMenu.Format()})" : "";
        actionsMenu.DropDownItems.Add("Zıplat", null, (_, _) => _world.JumpAllCats());
        actionsMenu.DropDownItems.Add($"İkona Zıplat{hkIcons}", null, (_, _) => _world.JumpToNearestIcon());
        actionsMenu.DropDownItems.Add($"Kat Değiştir (Üst ↔ Alt){hkSwitch}", null, (_, _) => _world.SwitchLevelNow());
        actionsMenu.DropDownItems.Add($"Kedileri Oynat{hkPlay}", null, (_, _) => _world.TriggerCatsPlay());
        actionsMenu.DropDownItems.Add("Yün Yumağı At", null, (_, _) => _world.ThrowYarnBall());
        actionsMenu.DropDownItems.Add(new ToolStripSeparator());
        actionsMenu.DropDownItems.Add($"Hızlı Komut Menüsü{hkMenu}", null, (_, _) => ShowQuickPalette());
        menu.Items.Add(actionsMenu);
        menu.Items.Add(new ToolStripSeparator());

        // 1) Appearance submenu
        var lookMenu = new ToolStripMenuItem("Görünüm");
        int targetIdx = clickedCatIdx ?? 0;

        var breedMenu = new ToolStripMenuItem($"{targetIdx + 1}. Kedi Rengi");
        foreach (CatBreed b in Enum.GetValues<CatBreed>())
        {
            var item = new ToolStripMenuItem(PatiSettings.BreedDisplayName(b)) { Checked = _settings.Cats[targetIdx].Breed == b };
            item.Click += (_, _) => { _settings.Cats[targetIdx].Breed = b; ApplyAndSave(); };
            breedMenu.DropDownItems.Add(item);
        }
        lookMenu.DropDownItems.Add(breedMenu);

        var accMenu = new ToolStripMenuItem($"{targetIdx + 1}. Kedi Aksesuarı");
        foreach (CatAccessory a in Enum.GetValues<CatAccessory>())
        {
            var item = new ToolStripMenuItem(PatiSettings.AccessoryDisplayName(a)) { Checked = _settings.Cats[targetIdx].Accessory == a };
            item.Click += (_, _) => { _settings.Cats[targetIdx].Accessory = a; ApplyAndSave(); };
            accMenu.DropDownItems.Add(item);
        }
        lookMenu.DropDownItems.Add(accMenu);

        var orderedScreens = PatiSettings.GetOrderedScreens();
        ToolStripMenuItem BuildScaleSubmenu(string title, string? deviceName, float currentPct)
        {
            var sub = new ToolStripMenuItem(title);
            sub.DropDownItems.Add("Büyüt (+15%)", null, (_, _) =>
            {
                if (deviceName is null) _world.AdjustScale(15f);
                else _world.AdjustScaleForMonitor(deviceName, 15f);
            });
            sub.DropDownItems.Add("Küçült (−15%)", null, (_, _) =>
            {
                if (deviceName is null) _world.AdjustScale(-15f);
                else _world.AdjustScaleForMonitor(deviceName, -15f);
            });
            sub.DropDownItems.Add(new ToolStripSeparator());
            foreach (var (lbl, pct) in new[] { ("Minik (%60)", 60f), ("Küçük (%80)", 80f), ("Normal (%100)", 100f), ("Orta (%125)", 125f), ("Büyük (%150)", 150f), ("Dev (%180)", 180f) })
            {
                var item = new ToolStripMenuItem(lbl) { Checked = deviceName is not null && Math.Abs(currentPct - pct) < 2f };
                item.Click += (_, _) =>
                {
                    if (deviceName is null) _world.SetScale(pct);
                    else _world.SetScaleForMonitor(deviceName, pct);
                };
                sub.DropDownItems.Add(item);
            }
            return sub;
        }

        if (orderedScreens.Length <= 1)
        {
            string? onlyDev = orderedScreens.Length == 1 ? orderedScreens[0].DeviceName : null;
            float onlyPct = _settings.GetScaleForMonitor(onlyDev);
            lookMenu.DropDownItems.Add(BuildScaleSubmenu($"Boyut (%{onlyPct:0})", onlyDev, onlyPct));
        }
        else
        {
            var sizeMenu = new ToolStripMenuItem("Boyut");
            for (int i = 0; i < orderedScreens.Length; i++)
            {
                var scr = orderedScreens[i];
                string sLbl = PatiSettings.GetScreenDisplayLabel(scr, i);
                float sPct = _settings.GetScaleForMonitor(scr.DeviceName);
                bool isThis = !string.IsNullOrEmpty(clickedDeviceName) && string.Equals(scr.DeviceName, clickedDeviceName, StringComparison.OrdinalIgnoreCase);
                sizeMenu.DropDownItems.Add(BuildScaleSubmenu(isThis ? $"{sLbl} · Bu Ekran (%{sPct:0})" : $"{sLbl} (%{sPct:0})", scr.DeviceName, sPct));
            }
            sizeMenu.DropDownItems.Add(new ToolStripSeparator());
            sizeMenu.DropDownItems.Add(BuildScaleSubmenu("Tüm Ekranlar", null, _settings.ScalePercent));
            lookMenu.DropDownItems.Add(sizeMenu);
        }

        var propsMenu = new ToolStripMenuItem("Dekorlar");
        foreach (PropKind pk in Enum.GetValues<PropKind>())
        {
            var item = new ToolStripMenuItem(PatiSettings.PropDisplayName(pk)) { Checked = _settings.IsPropEnabled(pk) };
            item.Click += (_, _) => { _settings.SetPropEnabled(pk, !_settings.IsPropEnabled(pk)); ApplyAndSave(); };
            propsMenu.DropDownItems.Add(item);
        }
        propsMenu.DropDownItems.Add(new ToolStripSeparator());
        propsMenu.DropDownItems.Add("Güzel Yerlere Diz", null, (_, _) => _world.ResetPropsToNiceSpots());
        lookMenu.DropDownItems.Add(propsMenu);

        bool seasonOn = _settings.EnableSnowMode && _settings.Season != SeasonTheme.Off;
        var seasonMenu = new ToolStripMenuItem("Mevsim Efekti");
        foreach (var st in new[] { SeasonTheme.Off, SeasonTheme.Auto, SeasonTheme.Winter, SeasonTheme.Spring, SeasonTheme.Summer, SeasonTheme.Autumn })
        {
            bool isChecked = st == SeasonTheme.Off ? !seasonOn : (seasonOn && _settings.Season == st);
            var item = new ToolStripMenuItem(PatiSettings.SeasonDisplayName(st)) { Checked = isChecked };
            item.Click += (_, _) =>
            {
                if (st == SeasonTheme.Off) _settings.EnableSnowMode = false;
                else { _settings.Season = st; _settings.EnableSnowMode = true; }
                ApplyAndSave();
            };
            seasonMenu.DropDownItems.Add(item);
        }
        seasonMenu.DropDownItems.Add(new ToolStripSeparator());
        seasonMenu.DropDownItems.Add("Birikintiyi Temizle", null, (_, _) => _world.ClearSnow());
        lookMenu.DropDownItems.Add(seasonMenu);

        var themeMenu = new ToolStripMenuItem("Uygulama Teması");
        foreach (AppColorTheme th in Enum.GetValues<AppColorTheme>())
        {
            var item = new ToolStripMenuItem(PatiSettings.AppThemeDisplayName(th)) { Checked = _settings.AppTheme == th };
            item.Click += (_, _) =>
            {
                _settings.AppTheme = th;
                PatiTheme.ApplyTheme(th);
                ApplyAndSave();
                _settingsForm?.ApplyLiveTheme();
            };
            themeMenu.DropDownItems.Add(item);
        }
        lookMenu.DropDownItems.Add(themeMenu);
        menu.Items.Add(lookMenu);

        // 2) Behavior & Sound submenu
        var behMenu = new ToolStripMenuItem("Davranış & Ses");

        var modeMenu = new ToolStripMenuItem("Davranış Modu");
        foreach (CatBehaviorMode m in Enum.GetValues<CatBehaviorMode>())
        {
            var item = new ToolStripMenuItem(PatiSettings.ModeDisplayName(m)) { Checked = _settings.BehaviorMode == m };
            item.Click += (_, _) => { _settings.BehaviorMode = m; ApplyAndSave(); };
            modeMenu.DropDownItems.Add(item);
        }
        behMenu.DropDownItems.Add(modeMenu);

        var restMenu = new ToolStripMenuItem("Dinlenme / Uyku Oranı");
        foreach (var (lbl, pct) in new[]
        {
            ("Sürekli Aktif (%0)", 0),
            ("Hareketli (%30)", 30),
            ("Doğal Kedi (%60)", 60),
            ("Sakin (%80)", 80),
            ("Uykucu (%100)", 100)
        })
        {
            var item = new ToolStripMenuItem(lbl) { Checked = _settings.RestRatioPercent == pct };
            item.Click += (_, _) => { _settings.RestRatioPercent = pct; ApplyAndSave(); };
            restMenu.DropDownItems.Add(item);
        }
        restMenu.DropDownItems.Add(new ToolStripSeparator());
        for (int dp = 0; dp < 4; dp++)
        {
            int preset = dp;
            var item = new ToolStripMenuItem($"Süre: {PatiSettings.StateDurationDisplayName(preset)}") { Checked = _settings.StateDurationPreset == preset };
            item.Click += (_, _) => { _settings.StateDurationPreset = preset; ApplyAndSave(); };
            restMenu.DropDownItems.Add(item);
        }
        behMenu.DropDownItems.Add(restMenu);

        var switchMenu = new ToolStripMenuItem("Kat Değişim Süresi");
        foreach (var (lbl, on, mn, mx) in new[]
        {
            ("Kapalı", false, 20, 45),
            ("Hızlı (10–20 sn)", true, 10, 20),
            ("Normal (20–45 sn)", true, 20, 45),
            ("Sakin (45–90 sn)", true, 45, 90),
            ("Uzun (90–180 sn)", true, 90, 180)
        })
        {
            bool chk = (!on && !_settings.AutoSwitchTopBottom) || (on && _settings.AutoSwitchTopBottom && _settings.SwitchIntervalMinSec == mn && _settings.SwitchIntervalMaxSec == mx);
            var item = new ToolStripMenuItem(lbl) { Checked = chk };
            item.Click += (_, _) => { _settings.AutoSwitchTopBottom = on; _settings.SwitchIntervalMinSec = mn; _settings.SwitchIntervalMaxSec = mx; ApplyAndSave(); };
            switchMenu.DropDownItems.Add(item);
        }
        behMenu.DropDownItems.Add(switchMenu);

        behMenu.DropDownItems.Add(new ToolStripSeparator());

        var miWin = new ToolStripMenuItem("Pencere Üstlerine Zıplasın") { Checked = _settings.JumpOnWindows };
        miWin.Click += (_, _) => { _settings.JumpOnWindows = !_settings.JumpOnWindows; ApplyAndSave(); };
        behMenu.DropDownItems.Add(miWin);

        var miIcons = new ToolStripMenuItem("Masaüstü İkonlarına Zıplasın") { Checked = _settings.JumpOnDesktopIcons };
        miIcons.Click += (_, _) => { _settings.JumpOnDesktopIcons = !_settings.JumpOnDesktopIcons; ApplyAndSave(); };
        behMenu.DropDownItems.Add(miIcons);

        var miPlay = new ToolStripMenuItem("Kediler Birlikte Oynasın") { Checked = _settings.CatsPlayTogether };
        miPlay.Click += (_, _) => { _settings.CatsPlayTogether = !_settings.CatsPlayTogether; ApplyAndSave(); };
        behMenu.DropDownItems.Add(miPlay);

        var miSpots = new ToolStripMenuItem("Köşe Süsleri & Pati İzleri") { Checked = _settings.EnableMiniLadderAndSpots };
        miSpots.Click += (_, _) => { _settings.EnableMiniLadderAndSpots = !_settings.EnableMiniLadderAndSpots; ApplyAndSave(); };
        behMenu.DropDownItems.Add(miSpots);

        behMenu.DropDownItems.Add(new ToolStripSeparator());

        var miSound = new ToolStripMenuItem("Ses Efektleri") { Checked = _settings.SoundEnabled };
        miSound.Click += (_, _) => { _settings.SoundEnabled = !_settings.SoundEnabled; ApplyAndSave(); };
        behMenu.DropDownItems.Add(miSound);

        var miAmbSound = new ToolStripMenuItem("Kendi Kendine Ses") { Checked = _settings.AmbientCatSounds };
        miAmbSound.Click += (_, _) => { _settings.AmbientCatSounds = !_settings.AmbientCatSounds; ApplyAndSave(); };
        behMenu.DropDownItems.Add(miAmbSound);

        var soundPackMenu = new ToolStripMenuItem("Kedi Sesi Tipi");
        foreach (CatSoundPack sp in Enum.GetValues<CatSoundPack>())
        {
            var item = new ToolStripMenuItem(PatiSettings.SoundPackDisplayName(sp)) { Checked = _settings.SoundPack == sp };
            item.Click += (_, _) => { _settings.SoundPack = sp; _settings.SoundEnabled = true; ApplyAndSave(); _world.TestMeow(); };
            soundPackMenu.DropDownItems.Add(item);
        }
        behMenu.DropDownItems.Add(soundPackMenu);
        menu.Items.Add(behMenu);

        // 3) System submenu
        var sysMenu = new ToolStripMenuItem("Sistem");
        var miPause = new ToolStripMenuItem(_settings.Paused ? "Devam Et" : "Duraklat") { Checked = _settings.Paused };
        miPause.Click += (_, _) => { _settings.Paused = !_settings.Paused; ApplyAndSave(); };
        sysMenu.DropDownItems.Add(miPause);

        int monCount = Screen.AllScreens.Length;
        var miAllMons = new ToolStripMenuItem($"Tüm Ekranlarda Göster ({monCount} ekran)") { Checked = _settings.EnableAllMonitors };
        miAllMons.Click += (_, _) => { _settings.EnableAllMonitors = !_settings.EnableAllMonitors; ApplyAndSave(); };
        sysMenu.DropDownItems.Add(miAllMons);

        var miHotkeys = new ToolStripMenuItem("Klavye Kısayolları") { Checked = _settings.EnableGlobalHotkeys };
        miHotkeys.Click += (_, _) => { _settings.EnableGlobalHotkeys = !_settings.EnableGlobalHotkeys; ApplyAndSave(); };
        sysMenu.DropDownItems.Add(miHotkeys);

        var miAuto = new ToolStripMenuItem("Başlangıçta Çalıştır") { Checked = SettingsForm.IsAutostartEnabled() };
        miAuto.Click += (_, _) => SettingsForm.SetAutostart(!SettingsForm.IsAutostartEnabled());
        sysMenu.DropDownItems.Add(miAuto);
        menu.Items.Add(sysMenu);

        menu.Items.Add(new ToolStripSeparator());

        string hkHide = _settings.EnableGlobalHotkeys && _settings.HotkeyHide.Enabled ? $" ({_settings.HotkeyHide.Format()})" : "";
        var miHide = new ToolStripMenuItem((_settings.Hidden ? "Kedileri Göster" : "Kedileri Gizle") + hkHide);
        miHide.Click += (_, _) => { _settings.Hidden = !_settings.Hidden; ApplyAndSave(); };
        menu.Items.Add(miHide);

        menu.Items.Add("Çıkış", null, (_, _) => ExitThread());
        return menu;
    }

    private void ShowQuickContextMenu(Point screenPt, int? catIdx)
    {
        string dev = Screen.FromPoint(screenPt).DeviceName;
        var menu = BuildMenu(catIdx, dev);
        menu.Show(screenPt);
    }

    private void ApplyAndSave()
    {
        _settings.Save();
        _world.ApplySettings();
        _hotkeys.Apply(_settings);
    }

    public void OpenSettings()
    {
        if (_settingsForm is { IsDisposed: false })
        {
            _settingsForm.BringToFront();
            _settingsForm.Activate();
            return;
        }
        _settingsForm = new SettingsForm(_settings, _world, () => { _world.ApplySettings(); _hotkeys.Apply(_settings); }, _hotkeys);
        _settingsForm.FormClosed += (_, _) => _settingsForm = null;
        _settingsForm.Show();
    }

    protected override void ExitThreadCore()
    {
        _tray.Visible = false;
        _paletteForm?.Close();
        _settingsForm?.Close();
        _hotkeys.Dispose();
        _world.Dispose();
        _tray.Dispose();
        _icon.Dispose();
        base.ExitThreadCore();
    }
}
