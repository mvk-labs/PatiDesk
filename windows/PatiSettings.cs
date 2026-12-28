using System.Text.Json;

namespace PatiDesk;

public enum CatBreed
{
    OrangeTabby,
    Tuxedo,
    VoidBlack,
    SnowWhite,
    Calico,
    SilverTabby,
    Siamese
}

public enum CatAccessory
{
    None,
    RedBowTie,
    GoldBellCollar,
    BlueBandana,
    PartyHat,
    TinyGlasses,
    PinkFlower
}

public enum CatBehaviorMode
{
    Autonomous,
    FollowCursor,
    LaserToy,
    CozySleep
}

public enum LaserColorKind
{
    Red,
    Cyan,
    Green,
    Pink
}

public enum PropKind
{
    Cactus,
    CoffeeCup,
    YarnBall,
    FoodBowl,
    MonsteraPlant,
    DeskLamp
}

public enum SeasonTheme
{
    Auto = 0,
    Winter = 1,
    Spring = 2,
    Summer = 3,
    Autumn = 4,
    Off = 5
}

public enum CatSoundPack
{
    Mixed = 0,
    Kitten = 1,
    Classic = 2,
    Chirp = 3,
    Chonk = 4,
    SleepyMew = 5,
    Musical = 6,
    Curious = 7
}

public enum AppColorTheme
{
    Lavender = 0,
    Sakura = 1,
    Ocean = 2,
    Forest = 3,
    Sky = 4,
    Amber = 5
}

public sealed class HotkeyBinding
{
    public bool Enabled { get; set; } = true;
    public bool Ctrl { get; set; } = true;
    public bool Alt { get; set; } = true;
    public bool Shift { get; set; } = false;
    public string Key { get; set; } = "I";

    public static readonly string[] AllowedKeys =
        Enumerable.Range('A', 26).Select(c => ((char)c).ToString())
        .Concat(Enumerable.Range('0', 10).Select(c => ((char)c).ToString()))
        .Concat(Enumerable.Range(1, 12).Select(n => $"F{n}"))
        .ToArray();

    public HotkeyBinding Clone() => new() { Enabled = Enabled, Ctrl = Ctrl, Alt = Alt, Shift = Shift, Key = Key };

    public string Format()
    {
        var parts = new List<string>(4);
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        parts.Add(string.IsNullOrWhiteSpace(Key) ? "I" : Key.ToUpperInvariant());
        return string.Join("+", parts);
    }

    public int ToVirtualKey()
    {
        string k = (Key ?? "").Trim().ToUpperInvariant();
        if (k.Length == 1 && ((k[0] >= 'A' && k[0] <= 'Z') || (k[0] >= '0' && k[0] <= '9')))
            return k[0];
        if (k.StartsWith('F') && int.TryParse(k[1..], out int fn) && fn is >= 1 and <= 12)
            return 0x70 + (fn - 1); // VK_F1..VK_F12
        return 0;
    }

    public uint ToModifiers()
    {
        uint mod = 0x4000; // MOD_NOREPEAT
        if (Alt) mod |= 0x0001;
        if (Ctrl) mod |= 0x0002;
        if (Shift) mod |= 0x0004;
        return mod;
    }

    public void Normalize(string fallbackKey)
    {
        if (!Ctrl && !Alt && !Shift) { Ctrl = true; Alt = true; }
        string k = (Key ?? "").Trim().ToUpperInvariant();
        Key = AllowedKeys.Contains(k) ? k : fallbackKey;
    }
}

public sealed class CatProfile
{
    public string Name { get; set; } = "Tarçın";
    public CatBreed Breed { get; set; } = CatBreed.OrangeTabby;
    public CatAccessory Accessory { get; set; } = CatAccessory.None;

    public CatProfile Clone() => new() { Name = Name, Breed = Breed, Accessory = Accessory };
}

public sealed class SavedShelfPlacement
{
    public int CatIndex { get; set; }
    public float CenterX { get; set; }
    public float Y { get; set; }
}

public static class PatiLog
{
    private static readonly object LogLock = new();
    private const long MaxLogBytes = 128 * 1024;
    private static string WarnLogPath => Path.Combine(PatiSettings.SettingsDir, "warnings.log");

    public static void Warn(string context, Exception ex)
    {
        try
        {
            lock (LogLock)
            {
                Directory.CreateDirectory(PatiSettings.SettingsDir);
                if (File.Exists(WarnLogPath) && new FileInfo(WarnLogPath).Length > MaxLogBytes)
                    File.WriteAllText(WarnLogPath, "");
                File.AppendAllText(WarnLogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}: {ex.GetType().Name}: {ex.Message}{Environment.NewLine}");
            }
        }
        catch { }
    }
}

public sealed class PropPlacement
{
    public PropKind Kind { get; set; }
    public bool Enabled { get; set; } = true;
    public float ScreenX { get; set; }
    public float ScreenY { get; set; }
    public bool FreePinned { get; set; }
    public bool Initialized { get; set; }
}

public sealed class PatiSettings
{
    public List<CatProfile> Cats { get; set; } = new()
    {
        new CatProfile { Name = "Tarçın", Breed = CatBreed.OrangeTabby, Accessory = CatAccessory.None },
        new CatProfile { Name = "Bulut", Breed = CatBreed.SnowWhite, Accessory = CatAccessory.BlueBandana },
        new CatProfile { Name = "Zeytin", Breed = CatBreed.Tuxedo, Accessory = CatAccessory.GoldBellCollar }
    };

    public int ActiveCatCount { get; set; } = 1;
    public bool ShowCatNames { get; set; } = false;
    public float ScalePercent { get; set; } = 100f;      // 65..180
    public float SpeedMultiplier { get; set; } = 1.0f;   // 0.5..2.0
    public float OpacityPercent { get; set; } = 100f;    // 55..100
    public bool ShowShadow { get; set; } = true;

    public CatBehaviorMode BehaviorMode { get; set; } = CatBehaviorMode.Autonomous;
    public bool JumpOnWindows { get; set; } = true;
    public bool JumpOnDesktopIcons { get; set; } = true;
    public bool CatsPlayTogether { get; set; } = true;
    public bool EnableMiniLadderAndSpots { get; set; } = true;
    public bool AutoSwitchTopBottom { get; set; } = true;
    public int SwitchIntervalMinSec { get; set; } = 20;
    public int SwitchIntervalMaxSec { get; set; } = 45;
    public int EdgePreferencePercent { get; set; } = 75; // 0=everywhere, 100=strictly screen edges
    public int RestRatioPercent { get; set; } = 60;      // 0=always active, 100=always sleeping/lounging
    public int StateDurationPreset { get; set; } = 2;    // 0=Short(0.6x), 1=Normal(1x), 2=Long(1.8x), 3=VeryLong(3x)
    public bool LookAtCursor { get; set; } = true;
    public bool ReactToHover { get; set; } = true;
    public bool FollowCursorAlways { get; set; } = false;
    public bool AutoLaserMode { get; set; } = false;
    public LaserColorKind LaserColor { get; set; } = LaserColorKind.Red;

    public bool EnableCactus { get; set; } = true;
    public bool EnableCoffee { get; set; } = true;
    public bool EnableYarn { get; set; } = true;
    public bool EnableFoodBowl { get; set; } = false;
    public bool EnablePlant { get; set; } = false;
    public bool EnableDeskLamp { get; set; } = false;
    public bool LockProps { get; set; } = false;
    public bool PropGravity { get; set; } = false; // Default false: decorative props stay calmly where dropped!

    public List<PropPlacement> Props { get; set; } = new();
    public bool EnableAllMonitors { get; set; } = true;
    public Dictionary<string, List<PropPlacement>> MonitorProps { get; set; } = new();
    public Dictionary<string, float> MonitorScales { get; set; } = new();
    public Dictionary<string, List<SavedShelfPlacement>> MonitorShelves { get; set; } = new();

    public float GetScaleForMonitor(string? deviceName)
    {
        if (!string.IsNullOrEmpty(deviceName) && MonitorScales is not null)
        {
            foreach (var kv in MonitorScales)
            {
                if (string.Equals(kv.Key, deviceName, StringComparison.OrdinalIgnoreCase))
                    return Math.Clamp(kv.Value, 55f, 180f);
            }
        }
        return Math.Clamp(ScalePercent, 55f, 180f);
    }

    public void SetScaleForMonitor(string? deviceName, float percent, bool isPrimary = false)
    {
        float clamped = Math.Clamp(MathF.Round(percent), 55f, 180f);
        MonitorScales ??= new();
        if (string.IsNullOrEmpty(deviceName))
        {
            ScalePercent = clamped;
            return;
        }
        string? existingKey = null;
        foreach (var k in MonitorScales.Keys)
        {
            if (string.Equals(k, deviceName, StringComparison.OrdinalIgnoreCase))
            {
                existingKey = k;
                break;
            }
        }
        MonitorScales[existingKey ?? deviceName] = clamped;
        if (isPrimary)
            ScalePercent = clamped;
    }

    public static System.Windows.Forms.Screen[] GetOrderedScreens() =>
        System.Windows.Forms.Screen.AllScreens
            .OrderByDescending(s => s.Primary)
            .ThenBy(s => s.Bounds.Left)
            .ThenBy(s => s.Bounds.Top)
            .ToArray();

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsW(string? lpszDeviceName, int iModeNum, ref DisplayDevMode lpDevMode);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private struct DisplayDevMode
    {
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public uint dmFields;
        public int dmPositionX, dmPositionY;
        public uint dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
    }

    public static int GetMaxMonitorHz()
    {
        int best = 60;
        try
        {
            foreach (var scr in System.Windows.Forms.Screen.AllScreens)
            {
                var dm = new DisplayDevMode { dmSize = (ushort)System.Runtime.InteropServices.Marshal.SizeOf<DisplayDevMode>() };
                if (EnumDisplaySettingsW(scr.DeviceName, -1, ref dm) && dm.dmDisplayFrequency is >= 24 and <= 480)
                    best = Math.Max(best, (int)dm.dmDisplayFrequency);
            }
        }
        catch (Exception ex) { PatiLog.Warn("GetMaxMonitorHz", ex); }
        return best;
    }

    public static string GetScreenDisplayLabel(System.Windows.Forms.Screen scr, int index) =>
        scr.Primary
            ? $"{index + 1}. Ekran (Ana)"
            : $"{index + 1}. Ekran";

    public bool SoundEnabled { get; set; } = false;
    public int SoundVolumePercent { get; set; } = 40;
    public CatSoundPack SoundPack { get; set; } = CatSoundPack.Mixed;
    public bool AmbientCatSounds { get; set; } = true;
    public int AmbientSoundMinSec { get; set; } = 35;
    public int AmbientSoundMaxSec { get; set; } = 90;
    public AppColorTheme AppTheme { get; set; } = AppColorTheme.Lavender;
    public bool PauseWhenFullscreen { get; set; } = true;
    public bool Paused { get; set; } = false;
    public bool Hidden { get; set; } = false;
    public bool EnableGlobalHotkeys { get; set; } = true;
    public HotkeyBinding HotkeyIcons { get; set; } = new() { Enabled = true, Ctrl = true, Alt = true, Shift = false, Key = "1" };
    public HotkeyBinding HotkeySwitch { get; set; } = new() { Enabled = true, Ctrl = true, Alt = true, Shift = false, Key = "3" };
    public HotkeyBinding HotkeyPlay { get; set; } = new() { Enabled = true, Ctrl = true, Alt = true, Shift = false, Key = "4" };
    public HotkeyBinding HotkeyHide { get; set; } = new() { Enabled = true, Ctrl = true, Alt = true, Shift = false, Key = "5" };
    public HotkeyBinding HotkeyMenu { get; set; } = new() { Enabled = true, Ctrl = true, Alt = true, Shift = false, Key = "P" };
    public bool EnableSnowMode { get; set; } = true;
    public SeasonTheme Season { get; set; } = SeasonTheme.Auto;
    public int SnowIntensity { get; set; } = 1; // 0=Hafif, 1=Normal, 2=Yoğun
    public int TargetFps { get; set; } = 0; // 0 = Auto monitor VSync (144 Hz)

    public static string SettingsDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PatiDesk");

    public static string SettingsPath => Path.Combine(SettingsDir, "settings.json");

    public static string CrashLogPath => Path.Combine(SettingsDir, "crash.log");

    public static string BreedDisplayName(CatBreed b) => b switch
    {
        CatBreed.OrangeTabby => "Turuncu Tekir",
        CatBreed.Tuxedo => "Smokin",
        CatBreed.VoidBlack => "Siyah Kedi",
        CatBreed.SnowWhite => "Kar Beyaz",
        CatBreed.Calico => "Kaliko (Üç Renkli)",
        CatBreed.SilverTabby => "Gri Tekir",
        CatBreed.Siamese => "Siyam",
        _ => b.ToString()
    };

    public static string AccessoryDisplayName(CatAccessory a) => a switch
    {
        CatAccessory.None => "Yok",
        CatAccessory.RedBowTie => "Kırmızı Papyon",
        CatAccessory.GoldBellCollar => "Çıngıraklı Tasma",
        CatAccessory.BlueBandana => "Mavi Fular",
        CatAccessory.PartyHat => "Parti Şapkası",
        CatAccessory.TinyGlasses => "Mini Gözlük",
        CatAccessory.PinkFlower => "Pembe Çiçek",
        _ => a.ToString()
    };

    public static string ModeDisplayName(CatBehaviorMode m) => m switch
    {
        CatBehaviorMode.Autonomous => "Doğal Gezinti",
        CatBehaviorMode.FollowCursor => "İmleç Takipçisi",
        CatBehaviorMode.LaserToy => "Lazer Oyuncağı",
        CatBehaviorMode.CozySleep => "Sakin / Uyku",
        _ => m.ToString()
    };

    public static string LaserDisplayName(LaserColorKind l) => l switch
    {
        LaserColorKind.Red => "Kırmızı",
        LaserColorKind.Cyan => "Turkuaz",
        LaserColorKind.Green => "Yeşil",
        LaserColorKind.Pink => "Pembe",
        _ => l.ToString()
    };

    public static string SnowIntensityDisplayName(int level) => level switch
    {
        0 => "Hafif",
        2 => "Yoğun",
        _ => "Normal"
    };

    public static string SoundPackDisplayName(CatSoundPack p) => p switch
    {
        CatSoundPack.Kitten => "Minik Yavru (İnce & Şirin)",
        CatSoundPack.Classic => "Tatlı & Yumuşak (Klasik)",
        CatSoundPack.Chirp => "Mırıl / Cıvıl (Trill)",
        CatSoundPack.Chonk => "Kalın & Sakin",
        CatSoundPack.SleepyMew => "Uykulu & Kadife (Sakin)",
        CatSoundPack.Musical => "Melodik & Çıngıraklı (Lo-Fi)",
        CatSoundPack.Curious => "Meraklı (Soru Soran Mır?)",
        _ => "Karışık (Hepsi Sırayla)"
    };

    public static string AppThemeDisplayName(AppColorTheme t) => t switch
    {
        AppColorTheme.Sakura => "Sakura & Altın",
        AppColorTheme.Ocean => "Okyanus & Kehribar",
        AppColorTheme.Forest => "Orman & Bal",
        AppColorTheme.Sky => "Gökyüzü & Şeftali",
        AppColorTheme.Amber => "Kehribar & Adaçayı",
        _ => "Lavanta & Nane"
    };

    public static string SeasonDisplayName(SeasonTheme s) => s switch
    {
        SeasonTheme.Off => "Kapalı (Efekt Yok)",
        SeasonTheme.Auto => $"Otomatik ({SeasonShortName(ResolveSeason(SeasonTheme.Auto))})",
        SeasonTheme.Winter => "Kış — Kar & Kartopu",
        SeasonTheme.Spring => "İlkbahar — Kiraz Çiçeği",
        SeasonTheme.Summer => "Yaz — Ateş Böceği & Çimen",
        SeasonTheme.Autumn => "Sonbahar — Dökülen Yapraklar",
        _ => s.ToString()
    };

    public static string SeasonShortName(SeasonTheme s) => s switch
    {
        SeasonTheme.Off => "Kapalı",
        SeasonTheme.Winter => "Kış",
        SeasonTheme.Spring => "İlkbahar",
        SeasonTheme.Summer => "Yaz",
        SeasonTheme.Autumn => "Sonbahar",
        _ => "Otomatik"
    };

    public static SeasonTheme ResolveSeason(SeasonTheme s)
    {
        if (s is not (SeasonTheme.Auto or SeasonTheme.Off)) return s;
        return DateTime.Now.Month switch
        {
            3 or 4 or 5 => SeasonTheme.Spring,
            6 or 7 or 8 => SeasonTheme.Summer,
            9 or 10 or 11 => SeasonTheme.Autumn,
            _ => SeasonTheme.Winter
        };
    }

    public static float StateDurationMultiplier(int preset) => preset switch
    {
        0 => 0.6f,
        1 => 1.0f,
        3 => 3.0f,
        _ => 1.8f
    };

    public static string StateDurationDisplayName(int preset) => preset switch
    {
        0 => "Kısa (0.6×)",
        1 => "Normal (1×)",
        3 => "Çok Uzun (3×)",
        _ => "Uzun (1.8×)"
    };

    public static string PropDisplayName(PropKind p) => p switch
    {
        PropKind.Cactus => "Saksıda Kaktüs",
        PropKind.CoffeeCup => "Kahve Fincanı",
        PropKind.YarnBall => "Yün Yumağı",
        PropKind.FoodBowl => "Mama Kabı",
        PropKind.MonsteraPlant => "Monstera Bitkisi",
        PropKind.DeskLamp => "Mini Gece Lambası",
        _ => p.ToString()
    };

    public bool IsPropEnabled(PropKind kind) => kind switch
    {
        PropKind.Cactus => EnableCactus,
        PropKind.CoffeeCup => EnableCoffee,
        PropKind.YarnBall => EnableYarn,
        PropKind.FoodBowl => EnableFoodBowl,
        PropKind.MonsteraPlant => EnablePlant,
        PropKind.DeskLamp => EnableDeskLamp,
        _ => false
    };

    public void SetPropEnabled(PropKind kind, bool enabled)
    {
        switch (kind)
        {
            case PropKind.Cactus: EnableCactus = enabled; break;
            case PropKind.CoffeeCup: EnableCoffee = enabled; break;
            case PropKind.YarnBall: EnableYarn = enabled; break;
            case PropKind.FoodBowl: EnableFoodBowl = enabled; break;
            case PropKind.MonsteraPlant: EnablePlant = enabled; break;
            case PropKind.DeskLamp: EnableDeskLamp = enabled; break;
        }
    }

    public void Normalize()
    {
        if (Cats is null) Cats = new();
        string[] defaultNames = { "Tarçın", "Bulut", "Zeytin" };
        CatBreed[] defaultBreeds = { CatBreed.OrangeTabby, CatBreed.SnowWhite, CatBreed.Tuxedo };
        CatAccessory[] defaultAccs = { CatAccessory.None, CatAccessory.BlueBandana, CatAccessory.GoldBellCollar };
        while (Cats.Count < 3)
        {
            int idx = Cats.Count;
            Cats.Add(new CatProfile { Name = defaultNames[idx], Breed = defaultBreeds[idx], Accessory = defaultAccs[idx] });
        }
        foreach (var c in Cats)
        {
            if (string.IsNullOrWhiteSpace(c.Name)) c.Name = "Pati";
            if (c.Name.Length > 20) c.Name = c.Name[..20];
            if (!Enum.IsDefined(c.Breed)) c.Breed = CatBreed.OrangeTabby;
            if (!Enum.IsDefined(c.Accessory)) c.Accessory = CatAccessory.None;
        }
        ActiveCatCount = Math.Clamp(ActiveCatCount, 1, 3);
        ScalePercent = Math.Clamp(ScalePercent, 55f, 180f);
        SpeedMultiplier = Math.Clamp(SpeedMultiplier, 0.5f, 2.0f);
        OpacityPercent = Math.Clamp(OpacityPercent, 55f, 100f);
        SoundVolumePercent = Math.Clamp(SoundVolumePercent, 5, 100);
        AmbientSoundMinSec = Math.Clamp(AmbientSoundMinSec, 10, 240);
        AmbientSoundMaxSec = Math.Clamp(AmbientSoundMaxSec, AmbientSoundMinSec, 360);
        if (!Enum.IsDefined(BehaviorMode)) BehaviorMode = CatBehaviorMode.Autonomous;
        if (!Enum.IsDefined(LaserColor)) LaserColor = LaserColorKind.Red;
        if (!Enum.IsDefined(Season)) Season = SeasonTheme.Auto;
        if (!Enum.IsDefined(SoundPack)) SoundPack = CatSoundPack.Mixed;
        if (!Enum.IsDefined(AppTheme)) AppTheme = AppColorTheme.Lavender;
        SwitchIntervalMinSec = Math.Clamp(SwitchIntervalMinSec, 5, 180);
        SwitchIntervalMaxSec = Math.Clamp(SwitchIntervalMaxSec, SwitchIntervalMinSec, 240);
        EdgePreferencePercent = Math.Clamp(EdgePreferencePercent, 0, 100);
        RestRatioPercent = Math.Clamp(RestRatioPercent, 0, 100);
        StateDurationPreset = Math.Clamp(StateDurationPreset, 0, 3);
        SnowIntensity = Math.Clamp(SnowIntensity, 0, 2);
        TargetFps = TargetFps <= 0 ? 0 : Math.Clamp(TargetFps, 15, 240);
        Props ??= new();
        MonitorProps ??= new();
        MonitorScales ??= new();
        MonitorShelves ??= new();
        foreach (var k in MonitorScales.Keys.ToList())
            MonitorScales[k] = Math.Clamp(MonitorScales[k], 55f, 180f);

        // Safely prune only EMPTY entries belonging to disconnected monitors (never drops saved placements!)
        var connected = System.Windows.Forms.Screen.AllScreens
            .Select(s => s.DeviceName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var k in MonitorProps.Keys.ToList())
        {
            if ((MonitorProps[k] is null || MonitorProps[k].Count == 0) && !connected.Contains(k))
                MonitorProps.Remove(k);
        }
        foreach (var k in MonitorShelves.Keys.ToList())
        {
            if ((MonitorShelves[k] is null || MonitorShelves[k].Count == 0) && !connected.Contains(k))
                MonitorShelves.Remove(k);
        }
        HotkeyIcons ??= new() { Enabled = true, Ctrl = true, Alt = true, Shift = false, Key = "1" };
        HotkeySwitch ??= new() { Enabled = true, Ctrl = true, Alt = true, Shift = false, Key = "3" };
        HotkeyPlay ??= new() { Enabled = true, Ctrl = true, Alt = true, Shift = false, Key = "4" };
        HotkeyHide ??= new() { Enabled = true, Ctrl = true, Alt = true, Shift = false, Key = "5" };
        HotkeyMenu ??= new() { Enabled = true, Ctrl = true, Alt = true, Shift = false, Key = "P" };
        HotkeyIcons.Normalize("1");
        HotkeySwitch.Normalize("3");
        HotkeyPlay.Normalize("4");
        HotkeyHide.Normalize("5");
        HotkeyMenu.Normalize("P");
    }

    private static readonly object SaveLock = new();

    public static PatiSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var parsed = JsonSerializer.Deserialize<PatiSettings>(File.ReadAllText(SettingsPath));
                if (parsed is not null)
                {
                    parsed.Normalize();
                    return parsed;
                }
            }
        }
        catch (Exception ex) { PatiLog.Warn("PatiSettings.Load", ex); }
        var def = new PatiSettings();
        def.Normalize();
        return def;
    }

    public void Save()
    {
        try
        {
            lock (SaveLock)
            {
                Directory.CreateDirectory(SettingsDir);
                string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
                string tmpPath = SettingsPath + ".tmp";
                File.WriteAllText(tmpPath, json);
                File.Move(tmpPath, SettingsPath, overwrite: true);
            }
        }
        catch (Exception ex) { PatiLog.Warn("PatiSettings.Save", ex); }
    }
}
