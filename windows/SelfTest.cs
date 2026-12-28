using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;
using System.Text.Json;

namespace PatiDesk;

internal static class SelfTest
{
    public static string RunAll(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var sb = new StringBuilder();
        sb.AppendLine("=== PatiDesk Automated Verification ===");

        // 1. Render all 7 cat breeds showcase sheet
        var breeds = Enum.GetValues<CatBreed>();
        using (var bmp = new Bitmap(1120, 240, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(40, 44, 62));
            using var ledge = new SolidBrush(Color.FromArgb(24, 26, 36));
            g.FillRectangle(ledge, 0, 180, bmp.Width, 60);
            using var f = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            for (int i = 0; i < breeds.Length; i++)
            {
                float x = 80 + i * 160;
                CatRenderer.DrawCat(g, x, 180, new CatRenderInput
                {
                    Breed = breeds[i],
                    Accessory = i == 0 ? CatAccessory.None : (CatAccessory)((i % 6) + 1),
                    State = i % 3 == 0 ? CatAnimState.Sit : (i % 3 == 1 ? CatAnimState.Walk : CatAnimState.Loaf),
                    Facing = 1,
                    Time = 1.2f,
                    AnimPhase = 0.8f,
                    Scale = 1.55f,
                    Name = PatiSettings.BreedDisplayName(breeds[i]),
                    ShowName = false
                });
                var sz = g.MeasureString(PatiSettings.BreedDisplayName(breeds[i]), f);
                g.DrawString(PatiSettings.BreedDisplayName(breeds[i]), f, Brushes.WhiteSmoke, x - sz.Width * 0.5f, 198);
            }
            bmp.Save(Path.Combine(outDir, "breeds_and_accessories.png"), ImageFormat.Png);
        }
        sb.AppendLine($"BreedsRendered={breeds.Length}");

        // 2. Render all poses & floating particles showcase sheet (now including SnowCat PushSnow & Panic!)
        var states = new[] { CatAnimState.Idle, CatAnimState.Walk, CatAnimState.Sit, CatAnimState.Loaf, CatAnimState.Sleep, CatAnimState.Stretch, CatAnimState.Petted, CatAnimState.Grabbed, CatAnimState.Jump, CatAnimState.Nibble, CatAnimState.PushSnow, CatAnimState.Panic };
        using (var bmp = new Bitmap(1560, 260, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(34, 38, 54));
            using var ledge = new SolidBrush(Color.FromArgb(20, 22, 32));
            g.FillRectangle(ledge, 0, 195, bmp.Width, 65);
            using var f = new Font("Segoe UI", 9.0f, FontStyle.Bold);
            for (int i = 0; i < states.Length; i++)
            {
                float x = 66 + i * 128;
                var pts = states[i] == CatAnimState.Petted
                    ? new List<CatVisualParticle> { new() { Kind = 0, X = -10, Y = -58, Age = 0.3f, MaxAge = 1f, Size = 6.5f }, new() { Kind = 0, X = 12, Y = -66, Age = 0.45f, MaxAge = 1f, Size = 5.5f } }
                    : states[i] == CatAnimState.Sleep
                        ? new List<CatVisualParticle> { new() { Kind = 1, X = 24, Y = -52, Age = 0.4f, MaxAge = 1.5f, Size = 12f } }
                        : states[i] == CatAnimState.Panic
                            ? new List<CatVisualParticle> { new() { Kind = 4, X = 12, Y = -58, Age = 0.1f, MaxAge = 1f, Size = 10f } }
                            : null;
                CatRenderer.DrawCat(g, x, states[i] == CatAnimState.Grabbed ? 145 : (states[i] == CatAnimState.Jump ? 150 : 195), new CatRenderInput
                {
                    Breed = CatBreed.OrangeTabby,
                    State = states[i],
                    Facing = 1,
                    Time = 1.4f,
                    AnimPhase = 0.9f,
                    Scale = 1.32f,
                    IsGrounded = states[i] is not (CatAnimState.Grabbed or CatAnimState.Jump),
                    CarriedSnowballRadius = states[i] == CatAnimState.PushSnow ? 8.5f : 0f,
                    SnowballAngle = 0.7f,
                    Particles = pts
                });
                var lbl = states[i].ToString();
                var sz = g.MeasureString(lbl, f);
                g.DrawString(lbl, f, Brushes.LightGray, x - sz.Width * 0.5f, 212);
            }
            bmp.Save(Path.Combine(outDir, "poses_sheet.png"), ImageFormat.Png);
        }
        sb.AppendLine($"PosesRendered={states.Length}");

        // 3. Render all 6 props + laser dot
        var props = Enum.GetValues<PropKind>();
        using (var bmp = new Bitmap(1080, 220, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(38, 42, 58));
            using var ledge = new SolidBrush(Color.FromArgb(20, 22, 32));
            g.FillRectangle(ledge, 0, 160, bmp.Width, 60);
            using var f = new Font("Segoe UI", 9.0f, FontStyle.Bold);
            for (int i = 0; i < props.Length; i++)
            {
                float x = 86 + i * 150;
                CatRenderer.DrawProp(g, props[i], x, 160, 1.5f, 0.8f);
                var sz = g.MeasureString(PatiSettings.PropDisplayName(props[i]), f);
                g.DrawString(PatiSettings.PropDisplayName(props[i]), f, Brushes.WhiteSmoke, x - sz.Width * 0.5f, 178);
            }
            CatRenderer.DrawLaserDot(g, 995, 130, 1.8f, LaserColorKind.Red, 0.5f);
            g.DrawString("Lazer", f, Brushes.WhiteSmoke, 976, 178);
            bmp.Save(Path.Combine(outDir, "props_sheet.png"), ImageFormat.Png);
        }
        sb.AppendLine($"PropsRendered={props.Length}");

        // 4. Test WindowTracker occlusion slicing algorithm
        var occluders = new List<Rectangle> { new(200, 180, 150, 200) };
        var segs = WindowTracker.SubtractOccluders(100, 500, 200, occluders);
        bool occOk = segs.Count == 2 && segs[0].L == 100 && segs[0].R == 196 && segs[1].L == 354 && segs[1].R == 500;
        sb.AppendLine($"OcclusionSlicingOk={occOk} segs={segs.Count}");

        // 5. Test live WindowTracker enumeration (read-only)
        var tracker = new WindowTracker();
        tracker.Refresh(includeAppWindows: true, includeDesktopIcons: true);
        sb.AppendLine($"LiveLedgesFound={tracker.Ledges.Count} RawDesktopIcons={tracker.RawDesktopIconCount} VisibleDesktopIcons={tracker.VisibleDesktopIconCount}");

        // 6. Test SnowWindowEngine (SnowCat port: accumulation, shedding, prefix-sum target, snowball shatter, memory!)
        var snow = new SnowWindowEngine();
        var fakeWin = new SnowWindowInfo(new IntPtr(0x1234), 100, 200, 600, 300, 0, false, false);
        snow.ConfigureForWindow(fakeWin, 1.0f, resetForNewWindow: true);
        for (int col = 280; col < 580; col++) snow.SetColumnForTest(col, 11.5f);
        bool targetOk = snow.FindBestSnowTarget(150f, out int tCol, out int pDir) && pDir == 1 && tCol >= 275 && tCol <= 300;
        float sumBeforeShed = snow.SumSnow();
        for (int i = 0; i < 150; i++) snow.Step(1f / 60f, 1);
        bool shedOk = snow.SumSnow() < sumBeforeShed || snow.FallingParticleCount > 0;
        float carried = 18f, ang = 0f;
        snow.LaunchSnowball(1, ref carried, ref ang);
        bool launchOk = snow.LaunchedBallCount > 0;
        for (int i = 0; i < 30; i++) snow.Step(1f / 60f, 1);
        // Render visual preview of frosted snowbank + cat pushing a rolling snowball!
        using (var snowBmp = new Bitmap(snow.OverlayWidthPx, snow.OverlayHeightPx + 50, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(snowBmp))
        {
            g.Clear(Color.FromArgb(30, 34, 48));
            using var wb = new SolidBrush(Color.FromArgb(46, 50, 66));
            g.FillRectangle(wb, snow.WinLeftLog, snow.SurfaceYLog, snow.WinWidthLog, snowBmp.Height - snow.SurfaceYLog);
            using var border = new Pen(Color.FromArgb(88, 96, 128), 1f);
            g.DrawRectangle(border, snow.WinLeftLog, snow.SurfaceYLog, snow.WinWidthLog, snowBmp.Height - snow.SurfaceYLog);

            using var overlayBmp = new Bitmap(snow.OverlayWidthPx, snow.OverlayHeightPx, PixelFormat.Format32bppPArgb);
            var bd = overlayBmp.LockBits(new Rectangle(0, 0, overlayBmp.Width, overlayBmp.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            var snowSw = Stopwatch.StartNew();
            for (int f = 0; f < 40; f++) snow.RenderBgra(bd.Scan0, overlayBmp.Width, overlayBmp.Height);
            snowSw.Stop();
            overlayBmp.UnlockBits(bd);
            sb.AppendLine($"SnowRenderBench({overlayBmp.Width}x{overlayBmp.Height}): avg={snowSw.Elapsed.TotalMilliseconds / 40.0:F3}ms");
            g.DrawImageUnscaled(overlayBmp, 0, 0);

            CatRenderer.DrawCat(g, snow.WinLeftLog + 250f, snow.SurfaceYLog, new CatRenderInput
            {
                Breed = CatBreed.OrangeTabby,
                State = CatAnimState.PushSnow,
                Facing = 1,
                Time = 0.8f,
                AnimPhase = 1.2f,
                Scale = 1.0f,
                IsGrounded = true,
                CarriedSnowballRadius = 8.0f,
                SnowballAngle = 0.8f
            });
            snowBmp.Save(Path.Combine(outDir, "snow_preview.png"), ImageFormat.Png);
        }

        // Render 2x2 seasonal showcase sheet (Winter, Spring, Summer, Autumn!)
        var allSeasons = new[] { SeasonTheme.Winter, SeasonTheme.Spring, SeasonTheme.Summer, SeasonTheme.Autumn };
        using (var grid = new Bitmap(1280, 320, PixelFormat.Format32bppArgb))
        using (var gg = Graphics.FromImage(grid))
        {
            gg.Clear(Color.FromArgb(24, 27, 38));
            using var sf = new Font("Segoe UI", 10f, FontStyle.Bold);
            for (int si = 0; si < allSeasons.Length; si++)
            {
                var st = allSeasons[si];
                var eng = new SnowWindowEngine { ActiveSeason = st };
                var sWin = new SnowWindowInfo(new IntPtr(0x9000 + si), 0, 0, 560, 180, 0, false, false);
                eng.ConfigureForWindow(sWin, 1.0f, resetForNewWindow: true);
                for (int col = 240; col < 545; col++) eng.SetColumnForTest(col, 10.2f);
                for (int f = 0; f < 45; f++) eng.Step(1f / 30f, 2);

                int ox = (si % 2) * 640 + 12;
                int oy = (si / 2) * 160 + 8;
                gg.SetClip(new Rectangle(ox, oy, 616, 144));
                using var wb = new SolidBrush(Color.FromArgb(42, 46, 62));
                gg.FillRectangle(wb, ox + eng.WinLeftLog, oy + eng.SurfaceYLog, eng.WinWidthLog, 100);
                using var ov = new Bitmap(eng.OverlayWidthPx, eng.OverlayHeightPx, PixelFormat.Format32bppPArgb);
                var bd2 = ov.LockBits(new Rectangle(0, 0, ov.Width, ov.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                eng.RenderBgra(bd2.Scan0, ov.Width, ov.Height);
                ov.UnlockBits(bd2);
                gg.DrawImageUnscaled(ov, ox, oy);
                CatRenderer.DrawCat(gg, ox + eng.WinLeftLog + 210f, oy + eng.SurfaceYLog, new CatRenderInput
                {
                    Breed = CatBreed.OrangeTabby,
                    Accessory = CatAccessory.PinkFlower,
                    State = CatAnimState.PushSnow,
                    Facing = 1, Time = 0.8f, AnimPhase = 1.2f, Scale = 0.95f,
                    IsGrounded = true, CarriedSnowballRadius = 8.0f, SnowballAngle = 0.8f, Season = st
                });
                gg.DrawString(PatiSettings.SeasonDisplayName(st), sf, Brushes.WhiteSmoke, ox + 12, oy + 10);
                gg.ResetClip();
            }
            grid.Save(Path.Combine(outDir, "seasons_sheet.png"), ImageFormat.Png);
        }
        sb.AppendLine($"EarClearance100={SnowWindowEngine.ComputeInsideTopOffsetPx(1.25f, 100f)}px EarClearance150={SnowWindowEngine.ComputeInsideTopOffsetPx(1.25f, 150f)}px");

        // Save/restore per-window memory test
        snow.SetColumnForTest(80, 9.2f);
        snow.ConfigureForWindow(new SnowWindowInfo(new IntPtr(0x5678), 50, 100, 500, 300, 0, false, false), 1.0f, resetForNewWindow: true);
        bool switchClearOk = snow.ColumnAt(80) < 0.01f;
        snow.ConfigureForWindow(fakeWin, 1.0f, resetForNewWindow: true);
        bool memRestoreOk = Math.Abs(snow.ColumnAt(80) - 9.2f) < 0.01f;
        sb.AppendLine($"SnowTargetOk={targetOk}(col={tCol},dir={pDir}) SnowShedOk={shedOk} SnowLaunchOk={launchOk} SnowMemoryOk={switchClearOk && memRestoreOk}");

        // 7. Test Settings JSON roundtrip (including per-monitor independent scales, shelf persistence & stale empty pruning!)
        var s0 = new PatiSettings { ActiveCatCount = 3, BehaviorMode = CatBehaviorMode.LaserToy, ScalePercent = 135, SoundEnabled = true, EnableDeskLamp = true, RestRatioPercent = 80, StateDurationPreset = 3 };
        s0.SetScaleForMonitor(@"\\.\DISPLAY5", 130f, isPrimary: true);
        s0.SetScaleForMonitor(@"\\.\DISPLAY1", 80f, isPrimary: false);
        s0.MonitorProps[@"\\.\DISPLAY_STALE_EMPTY"] = new();
        s0.MonitorShelves[@"\\.\DISPLAY_STALE_EMPTY"] = new();
        s0.MonitorShelves[@"\\.\DISPLAY5"] = new() { new SavedShelfPlacement { CatIndex = 0, CenterX = 420f, Y = 360f } };
        s0.Cats[1].Breed = CatBreed.Calico;
        s0.Cats[1].Accessory = CatAccessory.PartyHat;
        string json = JsonSerializer.Serialize(s0);
        var s1 = JsonSerializer.Deserialize<PatiSettings>(json)!;
        s1.Normalize();
        bool perMonOk = Math.Abs(s1.GetScaleForMonitor(@"\\.\DISPLAY5") - 130f) < 0.1f
            && Math.Abs(s1.GetScaleForMonitor(@"\\.\DISPLAY1") - 80f) < 0.1f
            && Math.Abs(s1.GetScaleForMonitor(@"\\.\display1") - 80f) < 0.1f
            && Math.Abs(s1.GetScaleForMonitor(@"\\.\DISPLAY99") - 130f) < 0.1f;
        bool shelfOk = s1.MonitorShelves.TryGetValue(@"\\.\DISPLAY5", out var shList) && shList.Count == 1
            && Math.Abs(shList[0].CenterX - 420f) < 0.1f && Math.Abs(shList[0].Y - 360f) < 0.1f;
        bool pruneOk = !s1.MonitorProps.ContainsKey(@"\\.\DISPLAY_STALE_EMPTY")
            && !s1.MonitorShelves.ContainsKey(@"\\.\DISPLAY_STALE_EMPTY");
        int maxHz = PatiSettings.GetMaxMonitorHz();
        bool hzOk = maxHz is >= 24 and <= 480;
        bool rhythmOk = s1.RestRatioPercent == 80 && s1.StateDurationPreset == 3;
        bool jsonOk = perMonOk && shelfOk && pruneOk && hzOk && rhythmOk && s1.ActiveCatCount == 3 && s1.BehaviorMode == CatBehaviorMode.LaserToy && s1.Cats[1].Breed == CatBreed.Calico && s1.Cats[1].Accessory == CatAccessory.PartyHat && s1.EnableDeskLamp;
        sb.AppendLine($"SettingsRoundtripOk={jsonOk} PerMonitorScaleOk={perMonOk} ShelfPersistOk={shelfOk} PruneEmptyOk={pruneOk} RhythmOk={rhythmOk} MaxMonitorHz={maxHz}");

        // 7. Benchmark 200 full cat+prop+shadow renders (196x180 canvas)
        var sw = Stopwatch.StartNew();
        using (var canvas = new Bitmap(245, 225, PixelFormat.Format32bppPArgb))
        using (var g = Graphics.FromImage(canvas))
        {
            var inp = new CatRenderInput { Breed = CatBreed.OrangeTabby, Accessory = CatAccessory.GoldBellCollar, State = CatAnimState.Walk, Scale = 1.25f, Name = "Tarçın", ShowName = true };
            for (int i = 0; i < 200; i++)
            {
                inp.Time = i * 0.016f;
                inp.AnimPhase = i * 0.25f;
                g.Clear(Color.Transparent);
                CatRenderer.DrawCat(g, 122, 175, inp);
            }
        }
        double avgMs = sw.Elapsed.TotalMilliseconds / 200.0;
        sb.AppendLine($"CatRenderBench(245x225): avg={avgMs:F3}ms ({1000.0 / avgMs:F0} FPS capacity)");

        // 7b. Probe Win32 global hotkey registration (then immediately release!)
        var audioAudit = new CatAudio().AnalyzeVoicesForAudit();
        sb.AppendLine($"AudioLevels={audioAudit}");
        using (var hk = new GlobalHotkeys(_ => { }))
        {
            hk.Apply(new PatiSettings());
            sb.AppendLine($"GlobalHotkeys={hk.SummaryReport()}");
        }

        // 8. Showcase floating desktop shelf, cozy spot vignettes & paw trail!
        using (var lBmp = new Bitmap(760, 320, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(lBmp))
        {
            g.Clear(Color.FromArgb(32, 30, 48));
            using var floorBar = new SolidBrush(Color.FromArgb(24, 22, 36));
            g.FillRectangle(floorBar, 0, 260, lBmp.Width, 60);
            using var f = new Font("Segoe UI", 9.0f, FontStyle.Bold);

            // (a) Cat placed in open desktop space walking on its cute floating pastel shelf!
            CatRenderer.DrawCat(g, 140, 165, new CatRenderInput
            {
                Breed = CatBreed.OrangeTabby, Accessory = CatAccessory.PinkFlower,
                State = CatAnimState.Walk, Facing = 1, Time = 1.0f, AnimPhase = 1.1f, Scale = 1.25f,
                FreeShelf = true, FreeShelfOffsetX = -12f, SpotThemeIdx = 0
            });
            g.DrawString("İstediğin Yere Koy (Mini Raf)", f, Brushes.WhiteSmoke, 48, 276);

            // (b) Cozy spot vignette 0: Sleep pillow + dream fish bubble + tiny teacup!
            CatRenderer.DrawCat(g, 330, 260, new CatRenderInput
            {
                Breed = CatBreed.Calico, State = CatAnimState.Sleep, Facing = 1, Time = 0.9f, Scale = 1.3f,
                SpotAlpha = 1f, SpotThemeIdx = 0, ShowDreamBubble = true
            });
            g.DrawString("Yastık + Rüya + Fincan", f, Brushes.WhiteSmoke, 262, 276);

            // (c) Cozy spot vignette 1: Mint mat + tiny swaying daisy sprout!
            CatRenderer.DrawCat(g, 495, 260, new CatRenderInput
            {
                Breed = CatBreed.SnowWhite, Accessory = CatAccessory.BlueBandana,
                State = CatAnimState.Sit, Facing = 1, Time = 1.2f, Scale = 1.3f,
                SpotAlpha = 1f, SpotThemeIdx = 1
            });
            g.DrawString("Pati Halısı + Papatya", f, Brushes.WhiteSmoke, 430, 276);

            // (d) Cozy spot vignette 2: Lavender mat + yarn curl + paw-print trail!
            var trail = new List<CatPawPrint>
            {
                new(-24f, -1f, 0.95f),
                new(-42f, -1f, 0.65f),
                new(-60f, -1f, 0.35f)
            };
            CatRenderer.DrawCat(g, 660, 260, new CatRenderInput
            {
                Breed = CatBreed.Tuxedo, Accessory = CatAccessory.GoldBellCollar,
                State = CatAnimState.Loaf, Facing = 1, Time = 1.4f, Scale = 1.3f,
                SpotAlpha = 1f, SpotThemeIdx = 2, PawTrail = trail
            });
            g.DrawString("Minder + Yumak + İz", f, Brushes.WhiteSmoke, 594, 276);

            lBmp.Save(Path.Combine(outDir, "shelf_and_spots.png"), ImageFormat.Png);
        }
        sb.AppendLine("ShelfAndSpotsRendered=True");

        // 9. Capture ALL 4 SettingsForm tabs (offscreen handle, zero focus steal!)
        using (var form = new SettingsForm(new PatiSettings(), null, () => { }))
        {
            form.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
            form.Location = new Point(-3200, -3200);
            form.ShowInTaskbar = false;
            form.Show();
            for (int tab = 0; tab < 4; tab++)
            {
                form.SelectTabForAudit(tab);
                System.Windows.Forms.Application.DoEvents();
                using var uiBmp = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(uiBmp, new Rectangle(0, 0, form.Width, form.Height));
                uiBmp.Save(Path.Combine(outDir, $"settings_tab{tab}.png"), ImageFormat.Png);
                if (tab == 1)
                {
                    form.TickDemosForAudit(1.35f);
                    System.Windows.Forms.Application.DoEvents();
                    using var topDemoBmp = new Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(topDemoBmp, new Rectangle(0, 0, form.Width, form.Height));
                    topDemoBmp.Save(Path.Combine(outDir, "settings_tab1.png"), ImageFormat.Png);

                    form.ScrollBehaviorPageForAudit(920);
                    System.Windows.Forms.Application.DoEvents();
                    using var botBmp = new Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(botBmp, new Rectangle(0, 0, form.Width, form.Height));
                    botBmp.Save(Path.Combine(outDir, "settings_tab1_bottom.png"), ImageFormat.Png);
                }
            }
            form.Hide();
        }
        using (var pal = new QuickPaletteForm(new PatiSettings(), _ => { }, () => { }))
        {
            pal.Location = new Point(-3200, -3200);
            pal.Show();
            System.Windows.Forms.Application.DoEvents();
            using var pBmp = new Bitmap(pal.Width, pal.Height);
            pal.DrawToBitmap(pBmp, new Rectangle(0, 0, pal.Width, pal.Height));
            pBmp.Save(Path.Combine(outDir, "quick_palette.png"), ImageFormat.Png);
            pal.Hide();
        }
        sb.AppendLine("SettingsFormCaptured=True QuickPaletteCaptured=True");

        string report = sb.ToString();
        File.WriteAllText(Path.Combine(outDir, "selftest_report.txt"), report);
        return report;
    }
}
