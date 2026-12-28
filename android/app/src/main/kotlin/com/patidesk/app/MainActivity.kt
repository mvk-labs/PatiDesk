package com.patidesk.app

import android.Manifest
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Canvas
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.Settings
import android.view.View
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.systemBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameNanos
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.content.ContextCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleEventObserver
import androidx.lifecycle.compose.LocalLifecycleOwner
import kotlin.math.min
import kotlin.math.roundToInt
import kotlin.random.Random

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        PatiStore.load(this)
        enableEdgeToEdge()
        // Keep status bar & navigation bar icons crisp light on dark studio theme
        WindowInsetsControllerCompat(window, window.decorView).apply {
            isAppearanceLightStatusBars = false
            isAppearanceLightNavigationBars = false
        }
        setContent {
            PatiDeskTabletApp(
                onToggleOverlay = { start -> handleToggleOverlay(start) },
                onSendAction = { action -> sendOverlayAction(action) },
                onOpenOverlayPerm = { openOverlayPermission() },
                onOpenNotifSettings = { openNotifSettings() },
                onOpenA11ySettings = { openA11ySettings() },
                onOpenAppInfo = { openAppInfo() }
            )
        }
    }

    private fun handleToggleOverlay(start: Boolean) {
        if (!start) {
            stopService(Intent(this, CatOverlayService::class.java))
            return
        }
        if (!hasOverlayPerm(this) && !isA11yServiceEnabled(this)) {
            openOverlayPermission()
            return
        }
        val intent = Intent(this, CatOverlayService::class.java)
        if (Build.VERSION.SDK_INT >= 26) startForegroundService(intent) else startService(intent)
    }

    private fun sendOverlayAction(action: String) {
        if (!PatiStore.config.value.overlayRunning) return
        try {
            startService(Intent(this, CatOverlayService::class.java).apply { this.action = action })
        } catch (_: Throwable) {}
    }

    private fun openOverlayPermission() {
        try {
            startActivity(Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:$packageName")))
        } catch (_: Throwable) {}
    }

    private fun openA11ySettings() {
        try {
            startActivity(Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS))
        } catch (_: Throwable) {}
    }

    private fun openAppInfo() {
        try {
            startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$packageName")))
        } catch (_: Throwable) {}
    }

    private fun openNotifSettings() {
        try {
            val intent = if (Build.VERSION.SDK_INT >= 26) {
                Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, packageName)
            } else {
                Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$packageName"))
            }
            startActivity(intent)
        } catch (_: Throwable) {}
    }
}

private fun hasOverlayPerm(ctx: Context): Boolean =
    Build.VERSION.SDK_INT < 23 || Settings.canDrawOverlays(ctx)

private fun hasNotifPerm(ctx: Context): Boolean =
    Build.VERSION.SDK_INT < 33 ||
        ContextCompat.checkSelfPermission(ctx, Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED

private fun isA11yServiceEnabled(ctx: Context): Boolean {
    if (PatiAccessibilityService.isActive.value) return true
    val enabled = Settings.Secure.getString(
        ctx.contentResolver,
        Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES
    ) ?: return false
    val full = "${ctx.packageName}/${PatiAccessibilityService::class.java.name}"
    val short = "${ctx.packageName}/.PatiAccessibilityService"
    return enabled.split(':').any { it.equals(full, true) || it.equals(short, true) }
}

@Composable
private fun PatiDeskTabletApp(
    onToggleOverlay: (Boolean) -> Unit,
    onSendAction: (String) -> Unit,
    onOpenOverlayPerm: () -> Unit,
    onOpenNotifSettings: () -> Unit,
    onOpenA11ySettings: () -> Unit,
    onOpenAppInfo: () -> Unit
) {
    val ctx = LocalContext.current
    val lifecycleOwner = LocalLifecycleOwner.current
    val cfg by PatiStore.config.collectAsState()
    val diag by PatiStore.diag.collectAsState()
    val a11yLive by PatiAccessibilityService.isActive.collectAsState()
    val pal = paletteFor(cfg.theme)

    var selectedTab by remember { mutableIntStateOf(0) } // 0=Kediler, 1=Davranış, 2=Dekorlar, 3=Sistem
    var previewPose by remember { mutableStateOf(CatPose.SIT) }
    var previewPetCount by remember { mutableIntStateOf(0) }
    var animTime by remember { mutableFloatStateOf(0f) }
    var overlayGranted by remember { mutableStateOf(hasOverlayPerm(ctx)) }
    var notifGranted by remember { mutableStateOf(hasNotifPerm(ctx)) }
    var a11ySettingOn by remember { mutableStateOf(isA11yServiceEnabled(ctx)) }
    val paneScroll = rememberScrollState()

    LaunchedEffect(selectedTab) {
        paneScroll.scrollTo(0)
    }

    fun petPreview() {
        previewPetCount++
        previewPose = CatPose.PETTED
        if (cfg.soundEnabled) {
            if (previewPetCount % 2 == 0) CatVoiceEngine.playPurr(cfg.soundPack, cfg.soundVolumePct, true)
            else CatVoiceEngine.playMeow(cfg.soundPack, cfg.soundVolumePct, 1f, true)
        }
    }

    val notifLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        notifGranted = granted
        onToggleOverlay(true)
    }

    DisposableEffect(lifecycleOwner) {
        val obs = LifecycleEventObserver { _, event ->
            if (event == Lifecycle.Event.ON_RESUME) {
                overlayGranted = hasOverlayPerm(ctx)
                notifGranted = hasNotifPerm(ctx)
                a11ySettingOn = isA11yServiceEnabled(ctx)
            }
        }
        lifecycleOwner.lifecycle.addObserver(obs)
        onDispose { lifecycleOwner.lifecycle.removeObserver(obs) }
    }

    LaunchedEffect(Unit) {
        var lastNs = 0L
        while (true) {
            withFrameNanos { ns ->
                if (lastNs != 0L) {
                    val dt = ((ns - lastNs) / 1_000_000_000f).coerceIn(0.001f, 0.05f)
                    animTime += dt
                }
                lastNs = ns
            }
        }
    }

    fun startOrStopClicked() {
        if (cfg.overlayRunning) {
            onToggleOverlay(false)
            return
        }
        if (!hasOverlayPerm(ctx) && !isA11yServiceEnabled(ctx)) {
            onOpenOverlayPerm()
            return
        }
        if (Build.VERSION.SDK_INT >= 33 && !hasNotifPerm(ctx)) {
            notifLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
            return
        }
        onToggleOverlay(true)
    }

    val editingCat = cfg.activeCat
    val tabs = listOf("Kediler", "Davranış", "Dekorlar", "Sistem")

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(pal.bgWindow)
            .systemBarsPadding()
            .padding(horizontal = 14.dp, vertical = 10.dp)
    ) {
        Column(modifier = Modifier.fillMaxSize(), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            // Header
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(14.dp))
                    .background(pal.bgHeader)
                    .border(1.dp, pal.border, RoundedCornerShape(14.dp))
                    .padding(horizontal = 16.dp, vertical = 10.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.SpaceBetween
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        Text("PatiDesk Tablet", color = pal.textMain, fontSize = 19.sp, fontWeight = FontWeight.Bold)
                        Box(
                            modifier = Modifier
                                .clip(RoundedCornerShape(6.dp))
                                .background(if (cfg.overlayRunning) pal.accent2.copy(alpha = 0.22f) else pal.bgControl)
                                .padding(horizontal = 8.dp, vertical = 2.dp)
                        ) {
                            Text(
                                if (cfg.overlayRunning) "Aktif · ${cfg.activeCatCount} kedi" else "Hazır",
                                color = if (cfg.overlayRunning) pal.accent2 else pal.textMuted,
                                fontSize = 11.sp,
                                fontWeight = FontWeight.SemiBold
                            )
                        }
                    }
                    Text(
                        "Bilgisayardaki peluş kedi görünümü · Pil dostu (10 FPS uyku / 0 FPS ekran kapalı)",
                        color = pal.textMuted,
                        fontSize = 11.sp,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                }
                Spacer(Modifier.width(10.dp))
                Button(
                    onClick = { startOrStopClicked() },
                    colors = ButtonDefaults.buttonColors(
                        containerColor = if (cfg.overlayRunning) pal.bgControl else pal.accent,
                        contentColor = if (cfg.overlayRunning) pal.textMain else pal.accentText
                    ),
                    shape = RoundedCornerShape(10.dp)
                ) {
                    Text(if (cfg.overlayRunning) "Durdur" else "Kediyi Başlat", fontWeight = FontWeight.SemiBold, maxLines = 1)
                }
            }

            // 4-Tab Bar
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(12.dp))
                    .background(pal.bgHeader)
                    .border(1.dp, pal.border, RoundedCornerShape(12.dp))
                    .padding(4.dp),
                horizontalArrangement = Arrangement.spacedBy(4.dp)
            ) {
                tabs.forEachIndexed { idx, label ->
                    val sel = selectedTab == idx
                    Box(
                        modifier = Modifier
                            .weight(1f)
                            .clip(RoundedCornerShape(9.dp))
                            .background(if (sel) pal.accent else Color.Transparent)
                            .clickable { selectedTab = idx }
                            .padding(vertical = 8.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Text(
                            label,
                            color = if (sel) pal.accentText else pal.textMuted,
                            fontSize = 13.sp,
                            fontWeight = if (sel) FontWeight.Bold else FontWeight.Medium,
                            maxLines = 1
                        )
                    }
                }
            }

            // Main Workspace: 2-pane on Tablets, 1-pane on Phones
            BoxWithConstraints(modifier = Modifier.weight(1f).fillMaxWidth()) {
                val wide = maxWidth >= 680.dp
                if (wide) {
                    Row(modifier = Modifier.fillMaxSize(), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                        PreviewPane(
                            modifier = Modifier.width(292.dp).fillMaxHeight(),
                            cfg = cfg, cat = editingCat, pal = pal, pose = previewPose, time = animTime,
                            onPet = { petPreview() },
                            onSwitchPose = { previewPose = nextPreviewPose(previewPose) }
                        )
                        Column(
                            modifier = Modifier.weight(1f).fillMaxHeight().verticalScroll(paneScroll),
                            verticalArrangement = Arrangement.spacedBy(10.dp)
                        ) {
                            TabContent(
                                tab = selectedTab, ctx = ctx, cfg = cfg, diag = diag, pal = pal, time = animTime,
                                overlayGranted = overlayGranted, notifGranted = notifGranted,
                                a11yLive = a11yLive, a11ySettingOn = a11ySettingOn,
                                onOpenOverlayPerm = onOpenOverlayPerm,
                                onOpenNotifSettings = onOpenNotifSettings,
                                onOpenA11ySettings = onOpenA11ySettings,
                                onOpenAppInfo = onOpenAppInfo,
                                onSendAction = onSendAction
                            )
                        }
                    }
                } else {
                    Column(
                        modifier = Modifier.fillMaxSize().verticalScroll(paneScroll),
                        verticalArrangement = Arrangement.spacedBy(10.dp)
                    ) {
                        PreviewPane(
                            modifier = Modifier.fillMaxWidth().height(235.dp),
                            cfg = cfg, cat = editingCat, pal = pal, pose = previewPose, time = animTime,
                            onPet = { petPreview() },
                            onSwitchPose = { previewPose = nextPreviewPose(previewPose) }
                        )
                        TabContent(
                            tab = selectedTab, ctx = ctx, cfg = cfg, diag = diag, pal = pal, time = animTime,
                            overlayGranted = overlayGranted, notifGranted = notifGranted,
                            a11yLive = a11yLive, a11ySettingOn = a11ySettingOn,
                            onOpenOverlayPerm = onOpenOverlayPerm,
                            onOpenNotifSettings = onOpenNotifSettings,
                            onOpenA11ySettings = onOpenA11ySettings,
                            onOpenAppInfo = onOpenAppInfo,
                            onSendAction = onSendAction
                        )
                    }
                }
            }

            // Persistent Quick Action Strip
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(12.dp))
                    .background(pal.bgHeader)
                    .border(1.dp, pal.border, RoundedCornerShape(12.dp))
                    .horizontalScroll(rememberScrollState())
                    .padding(horizontal = 8.dp, vertical = 7.dp),
                horizontalArrangement = Arrangement.spacedBy(7.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                SmallPillButton("Tümünü Çağır", pal.bgControl, pal.textMain) {
                    onSendAction(CatOverlayService.ACTION_SUMMON)
                }
                SmallPillButton("Sev", pal.accent, pal.accentText) {
                    if (cfg.overlayRunning) {
                        previewPose = CatPose.PETTED
                        onSendAction(CatOverlayService.ACTION_PET)
                    } else {
                        petPreview()
                    }
                }
                SmallPillButton("Zıplat", pal.bgControl, pal.textMain) {
                    previewPose = CatPose.JUMP
                    onSendAction(CatOverlayService.ACTION_JUMP)
                }
                SmallPillButton("Uyut / Uyandır", pal.bgControl, pal.textMain) {
                    previewPose = if (previewPose == CatPose.SLEEP) CatPose.SIT else CatPose.SLEEP
                    onSendAction(CatOverlayService.ACTION_SLEEP)
                }
                SmallPillButton("Yumak At", pal.accent2.copy(alpha = 0.24f), pal.accent2) {
                    onSendAction(CatOverlayService.ACTION_YARN)
                }
            }
        }
    }
}

private fun nextPreviewPose(p: CatPose): CatPose = when (p) {
    CatPose.SIT -> CatPose.WALK
    CatPose.WALK -> CatPose.LOAF
    CatPose.LOAF -> CatPose.SLEEP
    CatPose.SLEEP -> CatPose.STRETCH
    CatPose.STRETCH -> CatPose.CHASE
    CatPose.CHASE -> CatPose.GRABBED
    else -> CatPose.SIT
}

private fun poseTurkishLabel(p: CatPose): String = when (p) {
    CatPose.SIT -> "Oturuş"
    CatPose.WALK -> "Yürüyüş"
    CatPose.LOAF -> "Ekmek"
    CatPose.SLEEP -> "Uyku"
    CatPose.STRETCH -> "Esneme"
    CatPose.CHASE -> "Oyun / Koşu"
    CatPose.GRABBED -> "Taşınma"
    CatPose.PETTED -> "Sevilme"
    CatPose.JUMP -> "Zıplama"
    else -> "Duruş"
}

@Composable
private fun TabContent(
    tab: Int,
    ctx: Context,
    cfg: PatiConfig,
    diag: OverlayDiag,
    pal: PatiPalette,
    time: Float,
    overlayGranted: Boolean,
    notifGranted: Boolean,
    a11yLive: Boolean,
    a11ySettingOn: Boolean,
    onOpenOverlayPerm: () -> Unit,
    onOpenNotifSettings: () -> Unit,
    onOpenA11ySettings: () -> Unit,
    onOpenAppInfo: () -> Unit,
    onSendAction: (String) -> Unit
) {
    when (tab) {
        0 -> CatsTab(ctx, cfg, diag, pal, time, a11yLive, onOpenA11ySettings, onOpenAppInfo)
        1 -> BehaviorTab(ctx, cfg, pal)
        2 -> DecorTab(ctx, cfg, pal, time, onSendAction)
        else -> SystemTab(
            ctx, cfg, diag, pal, overlayGranted, notifGranted, a11yLive, a11ySettingOn,
            onOpenOverlayPerm, onOpenNotifSettings, onOpenA11ySettings, onOpenAppInfo
        )
    }
}

@Composable
private fun PreviewPane(
    modifier: Modifier,
    cfg: PatiConfig,
    cat: CatProfile,
    pal: PatiPalette,
    pose: CatPose,
    time: Float,
    onPet: () -> Unit,
    onSwitchPose: () -> Unit
) {
    Column(
        modifier = modifier
            .clip(RoundedCornerShape(14.dp))
            .background(pal.bgCard)
            .border(1.dp, pal.border, RoundedCornerShape(14.dp))
            .padding(12.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(8.dp)
    ) {
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            Text("CANLI ÖNİZLEME", color = pal.accent2, fontSize = 11.sp, fontWeight = FontWeight.Bold)
            Text(poseTurkishLabel(pose), color = pal.textMuted, fontSize = 11.sp)
        }
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .weight(1f)
                .clip(RoundedCornerShape(12.dp))
                .background(pal.bgControl)
                .clickable { onPet() }
        ) {
            AndroidView(
                modifier = Modifier.fillMaxSize(),
                factory = { c -> CatPreviewView(c) },
                update = { v ->
                    v.anchorYRatio = if (pose == CatPose.GRABBED) 0.66f else 0.72f
                    v.autoFitHero = true
                    v.drawState = CatDrawState(
                        breed = cat.breed,
                        accessory = cat.accessory,
                        pose = pose,
                        facing = 1,
                        time = time,
                        animPhase = time * 8.5f,
                        blink = if (time % 4.2f > 4.02f) 1f else 0f,
                        scale = 1f,
                        isGrounded = pose != CatPose.GRABBED,
                        showCushion = cfg.showCushion && pose != CatPose.GRABBED,
                        spotAlpha = if (cfg.enableCozySpots) 0.95f else 0f,
                        spotThemeIdx = cfg.editingCatIdx,
                        showDreamBubble = cfg.enableCozySpots,
                        showShadow = cfg.showShadow,
                        showName = cfg.showName,
                        name = cat.name
                    )
                    v.invalidate()
                }
            )
        }
        Text(
            "${cat.name} · ${cat.breed.label}",
            color = pal.textMain,
            fontSize = 13.sp,
            fontWeight = FontWeight.SemiBold,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis
        )
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            SmallPillButton("Sev", pal.accent, pal.accentText, Modifier.weight(1f), onPet)
            SmallPillButton("Poz Değiştir", pal.bgControl, pal.textMain, Modifier.weight(1f), onSwitchPose)
        }
    }
}

@Composable
private fun CatsTab(
    ctx: Context,
    cfg: PatiConfig,
    diag: OverlayDiag,
    pal: PatiPalette,
    time: Float,
    a11yLive: Boolean,
    onOpenA11ySettings: () -> Unit,
    onOpenAppInfo: () -> Unit
) {
    val editIdx = cfg.editingCatIdx.coerceIn(0, 2)
    val cat = cfg.activeCat

    CardBox("KEDİLERİM & PROFİL", pal) {
        Text("Ekrandaki Kedi Sayısı", color = pal.textMuted, fontSize = 12.sp)
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            (1..3).forEach { count ->
                Chip("$count Kedi", cfg.activeCatCount == count, pal, Modifier.weight(1f)) {
                    PatiStore.update(ctx) {
                        it.copy(
                            activeCatCount = count,
                            editingCatIdx = it.editingCatIdx.coerceAtMost(count - 1)
                        )
                    }
                }
            }
        }
        Spacer(Modifier.height(6.dp))
        Text("Düzenlenen Kedi", color = pal.textMuted, fontSize = 12.sp)
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            (0..2).forEach { idx ->
                val p = cfg.cats[idx]
                Chip("${idx + 1}. ${p.name}", editIdx == idx, pal, Modifier.weight(1f)) {
                    PatiStore.update(ctx) { it.copy(editingCatIdx = idx) }
                }
            }
        }
        Spacer(Modifier.height(6.dp))
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedTextField(
                value = cat.name,
                onValueChange = { s ->
                    PatiStore.update(ctx) { cur -> cur.withCat(editIdx) { it.copy(name = s) } }
                },
                label = { Text("İsim", color = pal.textMuted) },
                singleLine = true,
                colors = OutlinedTextFieldDefaults.colors(
                    focusedBorderColor = pal.accent,
                    unfocusedBorderColor = pal.border,
                    focusedTextColor = pal.textMain,
                    unfocusedTextColor = pal.textMain,
                    focusedContainerColor = pal.bgControl,
                    unfocusedContainerColor = pal.bgControl
                ),
                modifier = Modifier.weight(1f)
            )
            SmallPillButton("Rastgele", pal.bgControl, pal.accent2) {
                val nm = PatiConfig.randomNames.random()
                val br = CatBreed.entries[Random.nextInt(CatBreed.entries.size)]
                val ac = CatAccessory.entries[Random.nextInt(CatAccessory.entries.size)]
                PatiStore.update(ctx) { cur -> cur.withCat(editIdx) { CatProfile(nm, br, ac) } }
            }
        }
    }

    CardBox("CİNS & AKSESUAR GALERİSİ", pal) {
        Text("Cins / Renk", color = pal.textMuted, fontSize = 12.sp)
        Row(modifier = Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            CatBreed.entries.forEach { b ->
                Chip(b.label, cat.breed == b, pal) {
                    PatiStore.update(ctx) { cur -> cur.withCat(editIdx) { it.copy(breed = b) } }
                }
            }
        }
        Spacer(Modifier.height(8.dp))
        Text("Aksesuar (Dokunarak Seç)", color = pal.textMuted, fontSize = 12.sp)
        Row(modifier = Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            CatAccessory.entries.forEach { a ->
                val sel = cat.accessory == a
                Column(
                    modifier = Modifier
                        .width(82.dp)
                        .clip(RoundedCornerShape(10.dp))
                        .background(if (sel) pal.accent.copy(alpha = 0.22f) else pal.bgControl)
                        .border(if (sel) 1.6.dp else 1.dp, if (sel) pal.accent else pal.border, RoundedCornerShape(10.dp))
                        .clickable {
                            PatiStore.update(ctx) { cur -> cur.withCat(editIdx) { it.copy(accessory = a) } }
                        }
                        .padding(horizontal = 3.dp, vertical = 5.dp),
                    horizontalAlignment = Alignment.CenterHorizontally
                ) {
                    AndroidView(
                        modifier = Modifier.fillMaxWidth().height(54.dp),
                        factory = { c -> CatPreviewView(c) },
                        update = { v ->
                            v.anchorYRatio = 0.88f
                            v.autoFitHero = false
                            v.drawState = CatDrawState(
                                breed = cat.breed,
                                accessory = a,
                                pose = CatPose.SIT,
                                time = if (sel) time else 0f,
                                scale = v.resources.displayMetrics.density * 0.74f,
                                showShadow = false,
                                showDreamBubble = false
                            )
                            v.invalidate()
                        }
                    )
                    Spacer(Modifier.height(2.dp))
                    Text(
                        a.label,
                        color = if (sel) pal.accent else pal.textMain,
                        fontSize = 11.sp,
                        fontWeight = if (sel) FontWeight.Bold else FontWeight.Normal,
                        maxLines = 1
                    )
                }
            }
        }
    }

    CardBox("GÖRÜNÜM & ÖLÇÜLER", pal) {
        SliderRow("Boyut", "%${cfg.scalePct}", cfg.scalePct.toFloat(), 55f..180f, pal) { v ->
            PatiStore.update(ctx) { it.copy(scalePct = v.roundToInt()) }
        }
        SliderRow("Hareket Hızı", "%.1f×".format(cfg.speedMultiplier()), cfg.speedPct.toFloat(), 50f..200f, pal) { v ->
            PatiStore.update(ctx) { it.copy(speedPct = v.roundToInt()) }
        }
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Box(modifier = Modifier.weight(1f)) {
                SliderRow("Görünürlük (%100 = Tam Net)", "%${cfg.opacityPct}", cfg.opacityPct.toFloat(), 55f..100f, pal) { v ->
                    PatiStore.update(ctx) { it.copy(opacityPct = v.roundToInt()) }
                }
            }
            if (cfg.opacityPct < 100) {
                SmallPillButton("%100", pal.accent, pal.accentText) {
                    PatiStore.update(ctx) { it.copy(opacityPct = 100) }
                }
            }
        }
        ToggleTile("Tam Opak Pencere (One UI %80 Sınırını Aş)", cfg.opaqueBubbleMode, pal, Modifier.fillMaxWidth()) { v ->
            PatiStore.update(ctx) { it.copy(opaqueBubbleMode = v) }
        }
        DiagLine(diag, cfg, pal)
        if (Build.VERSION.SDK_INT >= 31 && !cfg.opaqueBubbleMode) {
            Spacer(Modifier.height(4.dp))
            if (a11yLive) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp))
                        .background(pal.accent2.copy(alpha = 0.16f))
                        .border(1.dp, pal.accent2.copy(alpha = 0.5f), RoundedCornerShape(10.dp))
                        .padding(horizontal = 11.dp, vertical = 8.dp),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text("Tam Net Mod aktif (%80 sınırı kapalı)", color = pal.accent2, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                    Text("%100", color = pal.accent2, fontSize = 12.sp, fontWeight = FontWeight.Bold)
                }
            } else {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp))
                        .background(pal.accent.copy(alpha = 0.12f))
                        .border(1.dp, pal.accent.copy(alpha = 0.5f), RoundedCornerShape(10.dp))
                        .padding(horizontal = 11.dp, vertical = 9.dp),
                    verticalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Text(
                        "Samsung / Android 12+ %80 Opaklık Sınırı",
                        color = pal.accent,
                        fontSize = 12.sp,
                        fontWeight = FontWeight.Bold
                    )
                    Text(
                        "One UI, normal katmanda kedileri en fazla %80 opak çizer. Ekran okuma kapalıdır; sadece kedileri tam %100 net yapmak için Tam Net Mod'u açın.",
                        color = pal.textMain,
                        fontSize = 11.sp
                    )
                    Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        SmallPillButton("Erişilebilirlik Aç", pal.accent, pal.accentText, Modifier.weight(1f), onOpenA11ySettings)
                        SmallPillButton("Kısıtlanan Ayar", pal.bgControl, pal.textMain, Modifier.weight(1f), onOpenAppInfo)
                    }
                }
            }
        }
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            ToggleTile("İsim Etiketi", cfg.showName, pal, Modifier.weight(1f)) { v ->
                PatiStore.update(ctx) { it.copy(showName = v) }
            }
            ToggleTile("Zemin Gölgesi", cfg.showShadow, pal, Modifier.weight(1f)) { v ->
                PatiStore.update(ctx) { it.copy(showShadow = v) }
            }
        }
    }
}

@Composable
private fun BehaviorTab(ctx: Context, cfg: PatiConfig, pal: PatiPalette) {
    CardBox("DAVRANIŞ MODU & ORTAM", pal) {
        Text("Hareket Modu", color = pal.textMuted, fontSize = 12.sp)
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            BehaviorMode.entries.forEach { m ->
                Chip(m.label, cfg.behaviorMode == m, pal, Modifier.weight(1f)) {
                    PatiStore.update(ctx) { it.copy(behaviorMode = m) }
                }
            }
        }
        Spacer(Modifier.height(6.dp))
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            ToggleTile("Yumuşak Minder", cfg.showCushion, pal, Modifier.weight(1f)) { v ->
                PatiStore.update(ctx) { it.copy(showCushion = v) }
            }
            ToggleTile("Köşe Süsleri & İz", cfg.enableCozySpots, pal, Modifier.weight(1f)) { v ->
                PatiStore.update(ctx) { it.copy(enableCozySpots = v) }
            }
        }
        Spacer(Modifier.height(6.dp))
        ToggleTile("Kediler Birlikte Oynasın (2–3 Kedi)", cfg.catsPlayTogether, pal, Modifier.fillMaxWidth()) { v ->
            PatiStore.update(ctx) { it.copy(catsPlayTogether = v) }
        }
    }

    CardBox("DİNLENME / UYKU DENGESİ", pal) {
        SliderRow("Dinlenme / Uyku", "%${cfg.restRatioPct}", cfg.restRatioPct.toFloat(), 0f..100f, pal) { v ->
            PatiStore.update(ctx) { it.copy(restRatioPct = v.roundToInt()) }
        }
        // Visual 2-band balance bar
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .height(16.dp)
                .clip(RoundedCornerShape(8.dp))
                .background(pal.bgWindow)
        ) {
            val restW = (cfg.restRatioPct / 100f).coerceIn(0.01f, 0.99f)
            if (cfg.restRatioPct > 0) {
                Box(modifier = Modifier.weight(restW).fillMaxHeight().background(pal.accent.copy(alpha = 0.85f)))
            }
            if (cfg.restRatioPct < 100) {
                Box(modifier = Modifier.weight(1f - restW).fillMaxHeight().background(pal.accent2.copy(alpha = 0.80f)))
            }
        }
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
            Text("Uyku / Keyif %${cfg.restRatioPct}", color = pal.accent, fontSize = 11.sp)
            Text("Aktif Oyun %${100 - cfg.restRatioPct}", color = pal.accent2, fontSize = 11.sp)
        }
        Spacer(Modifier.height(6.dp))
        Text("Durum Süresi", color = pal.textMuted, fontSize = 12.sp)
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            (0..3).forEach { dp ->
                Chip(PatiConfig.durationLabel(dp), cfg.durationPreset == dp, pal, Modifier.weight(1f)) {
                    PatiStore.update(ctx) { it.copy(durationPreset = dp) }
                }
            }
        }
    }

    CardBox("EKRAN KENARI TERCİHİ", pal) {
        SliderRow("Kenarda Kalma Eğilimi", "%${cfg.edgePreferencePct}", cfg.edgePreferencePct.toFloat(), 0f..100f, pal) { v ->
            PatiStore.update(ctx) { it.copy(edgePreferencePct = v.roundToInt()) }
        }
        val sideW = ((cfg.edgePreferencePct / 100f) * 0.44f).coerceIn(0.04f, 0.45f)
        val midW = (1f - sideW * 2f).coerceAtLeast(0.08f)
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .height(14.dp)
                .clip(RoundedCornerShape(7.dp))
                .background(pal.bgWindow)
        ) {
            Box(modifier = Modifier.weight(sideW).fillMaxHeight().background(pal.accent))
            Box(modifier = Modifier.weight(midW).fillMaxHeight().background(pal.bgControl))
            Box(modifier = Modifier.weight(sideW).fillMaxHeight().background(pal.accent))
        }
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
            Text("Sol Kenar", color = pal.textMuted, fontSize = 11.sp)
            Text("Orta Alan", color = pal.textMuted, fontSize = 11.sp)
            Text("Sağ Kenar", color = pal.textMuted, fontSize = 11.sp)
        }
    }

    CardBox("MEVSİM EFEKTLERİ", pal) {
        Row(modifier = Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            SeasonTheme.entries.forEach { s ->
                Chip(s.shortLabel, cfg.season == s, pal) {
                    PatiStore.update(ctx) { it.copy(season = s) }
                }
            }
        }
        if (cfg.season != SeasonTheme.OFF) {
            Spacer(Modifier.height(6.dp))
            Text("Yoğunluk (Pil dostu öneri: Hafif)", color = pal.textMuted, fontSize = 12.sp)
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                (0..2).forEach { lvl ->
                    Chip(PatiConfig.intensityLabel(lvl), cfg.seasonIntensity == lvl, pal, Modifier.weight(1f)) {
                        PatiStore.update(ctx) { it.copy(seasonIntensity = lvl) }
                    }
                }
            }
        }
    }
}

@Composable
private fun DecorTab(
    ctx: Context,
    cfg: PatiConfig,
    pal: PatiPalette,
    time: Float,
    onSendAction: (String) -> Unit
) {
    CardBox("EKRAN DEKORLARI (2×3 CANLI KARTLAR)", pal) {
        Text("Dokunarak açıp kapatın; ekran üzerinde sürükleyip istediğiniz yere bırakın.", color = pal.textMuted, fontSize = 12.sp)
        Spacer(Modifier.height(6.dp))
        val kinds = PropKind.entries
        for (rowIdx in 0 until 3) {
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                for (colIdx in 0 until 2) {
                    val kind = kinds[rowIdx * 2 + colIdx]
                    val enabled = cfg.isPropEnabled(kind)
                    PropPreviewCard(
                        modifier = Modifier.weight(1f),
                        kind = kind,
                        enabled = enabled,
                        pal = pal,
                        time = time,
                        onClick = {
                            PatiStore.update(ctx) { it.withPropEnabled(kind, !enabled) }
                        }
                    )
                }
            }
            Spacer(Modifier.height(4.dp))
        }
    }

    CardBox("DEKOR FİZİĞİ & DÜZEN", pal) {
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            ToggleTile("Yerçekimi", cfg.propGravity, pal, Modifier.weight(1f)) { v ->
                PatiStore.update(ctx) { it.copy(propGravity = v) }
            }
            ToggleTile("Konumları Kilitle", cfg.lockProps, pal, Modifier.weight(1f)) { v ->
                PatiStore.update(ctx) { it.copy(lockProps = v) }
            }
        }
        Spacer(Modifier.height(6.dp))
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            SmallPillButton("Otomatik Diz", pal.bgControl, pal.textMain, Modifier.weight(1f)) {
                onSendAction(CatOverlayService.ACTION_RESET_PROPS)
            }
            SmallPillButton("Yumak At", pal.accent, pal.accentText, Modifier.weight(1f)) {
                onSendAction(CatOverlayService.ACTION_YARN)
            }
        }
    }
}

@Composable
private fun PropPreviewCard(
    modifier: Modifier,
    kind: PropKind,
    enabled: Boolean,
    pal: PatiPalette,
    time: Float,
    onClick: () -> Unit
) {
    Column(
        modifier = modifier
            .clip(RoundedCornerShape(12.dp))
            .background(if (enabled) pal.bgControl else pal.bgWindow)
            .border(if (enabled) 1.5.dp else 1.dp, if (enabled) pal.accent else pal.border, RoundedCornerShape(12.dp))
            .clickable { onClick() }
            .padding(8.dp),
        horizontalAlignment = Alignment.CenterHorizontally
    ) {
        Box(modifier = Modifier.fillMaxWidth().height(72.dp), contentAlignment = Alignment.Center) {
            AndroidView(
                modifier = Modifier.fillMaxSize().alpha(if (enabled) 1f else 0.35f),
                factory = { c -> PropPreviewView(c) },
                update = { v ->
                    v.kind = kind
                    v.time = time + kind.ordinal
                    v.invalidate()
                }
            )
            if (!enabled) {
                Box(
                    modifier = Modifier
                        .clip(RoundedCornerShape(6.dp))
                        .background(pal.bgHeader.copy(alpha = 0.88f))
                        .border(1.dp, pal.border, RoundedCornerShape(6.dp))
                        .padding(horizontal = 8.dp, vertical = 2.dp)
                ) {
                    Text("KAPALI", color = pal.textMuted, fontSize = 10.sp, fontWeight = FontWeight.Bold)
                }
            }
        }
        Spacer(Modifier.height(4.dp))
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            Text(kind.label, color = if (enabled) pal.textMain else pal.textMuted, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Box(
                modifier = Modifier
                    .size(9.dp)
                    .clip(CircleShape)
                    .background(if (enabled) pal.accent2 else pal.border)
            )
        }
    }
}

@Composable
private fun SystemTab(
    ctx: Context,
    cfg: PatiConfig,
    diag: OverlayDiag,
    pal: PatiPalette,
    overlayGranted: Boolean,
    notifGranted: Boolean,
    a11yLive: Boolean,
    a11ySettingOn: Boolean,
    onOpenOverlayPerm: () -> Unit,
    onOpenNotifSettings: () -> Unit,
    onOpenA11ySettings: () -> Unit,
    onOpenAppInfo: () -> Unit
) {
    CardBox("RENK TEMALARI (3 RENK UYUMU)", pal) {
        val themes = AppColorTheme.entries
        for (r in 0 until 2) {
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                for (c in 0 until 3) {
                    val th = themes[r * 3 + c]
                    val tp = paletteFor(th)
                    val sel = cfg.theme == th
                    Column(
                        modifier = Modifier
                            .weight(1f)
                            .clip(RoundedCornerShape(10.dp))
                            .background(tp.bgCard)
                            .border(if (sel) 1.8.dp else 1.dp, if (sel) tp.accent else tp.border, RoundedCornerShape(10.dp))
                            .clickable { PatiStore.update(ctx) { it.copy(theme = th) } }
                            .padding(horizontal = 8.dp, vertical = 8.dp),
                        horizontalAlignment = Alignment.CenterHorizontally,
                        verticalArrangement = Arrangement.spacedBy(5.dp)
                    ) {
                        Row(horizontalArrangement = Arrangement.spacedBy(5.dp)) {
                            Box(Modifier.size(12.dp).clip(CircleShape).background(tp.bgWindow).border(1.dp, tp.border, CircleShape))
                            Box(Modifier.size(12.dp).clip(CircleShape).background(tp.accent))
                            Box(Modifier.size(12.dp).clip(CircleShape).background(tp.accent2))
                        }
                        Text(th.label, color = tp.textMain, fontSize = 11.sp, fontWeight = if (sel) FontWeight.Bold else FontWeight.Normal, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                }
            }
            Spacer(Modifier.height(4.dp))
        }
    }

    CardBox("SESLER", pal) {
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            ToggleTile("Ses Efektleri", cfg.soundEnabled, pal, Modifier.weight(1f)) { v ->
                PatiStore.update(ctx) { it.copy(soundEnabled = v) }
            }
            ToggleTile("Kendi Kendine Ses", cfg.ambientSound, pal, Modifier.weight(1f)) { v ->
                PatiStore.update(ctx) { it.copy(ambientSound = v) }
            }
        }
        Spacer(Modifier.height(6.dp))
        Text("Ses Tipi (8 Paket)", color = pal.textMuted, fontSize = 12.sp)
        Row(modifier = Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            CatSoundPack.entries.forEach { sp ->
                Chip(sp.label, cfg.soundPack == sp, pal) {
                    PatiStore.update(ctx) { it.copy(soundPack = sp, soundEnabled = true) }
                    CatVoiceEngine.playMeow(sp, cfg.soundVolumePct, 1f, true)
                }
            }
        }
        Spacer(Modifier.height(6.dp))
        Text("Kendiliğinden Ses Sıklığı", color = pal.textMuted, fontSize = 12.sp)
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            (0..2).forEach { fq ->
                Chip(PatiConfig.ambientFreqLabel(fq), cfg.ambientFreqPreset == fq, pal, Modifier.weight(1f)) {
                    PatiStore.update(ctx) { it.copy(ambientFreqPreset = fq) }
                }
            }
        }
        Spacer(Modifier.height(4.dp))
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Box(modifier = Modifier.weight(1f)) {
                SliderRow("Ses Seviyesi", "%${cfg.soundVolumePct}", cfg.soundVolumePct.toFloat(), 5f..100f, pal) { v ->
                    PatiStore.update(ctx) { it.copy(soundVolumePct = v.roundToInt()) }
                }
            }
            SmallPillButton("Miyav Test", pal.accent, pal.accentText) {
                CatVoiceEngine.playMeow(cfg.soundPack, cfg.soundVolumePct, 1f, true)
            }
        }
    }

    CardBox("PİL & İZİN DURUMU", pal) {
        ToggleTile("Pil Dostu Mod (10 FPS uyku / 0 FPS ekran kapalı)", cfg.batterySaverFps, pal, Modifier.fillMaxWidth()) { v ->
            PatiStore.update(ctx) { it.copy(batterySaverFps = v) }
        }
        Spacer(Modifier.height(6.dp))
        PermissionRow(
            label = "Üstte Gösterme İzni",
            granted = overlayGranted,
            pal = pal,
            onClick = onOpenOverlayPerm
        )
        PermissionRow(
            label = "Bildirim İzni (Durdur / Yumak kısayolu)",
            granted = notifGranted,
            pal = pal,
            onClick = onOpenNotifSettings
        )
        val realA11yBound = diag.running && diag.actualLayerType == android.view.WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY
        PermissionRow(
            label = "Tam Net Mod (Erişilebilirlik Katmanı)",
            granted = realA11yBound || (a11yLive && !diag.running),
            pal = pal,
            statusOverride = when {
                realA11yBound -> "Aktif (2032)"
                diag.running && a11yLive -> "Düştü (${diag.actualLayerType})"
                a11yLive -> "Hazır"
                a11ySettingOn -> "Bağlanıyor"
                else -> "Aç"
            },
            onClick = onOpenA11ySettings
        )
        ToggleTile("Tam Opak Pencere (Erişilebilirliksiz %100)", cfg.opaqueBubbleMode, pal, Modifier.fillMaxWidth()) { v ->
            PatiStore.update(ctx) { it.copy(opaqueBubbleMode = v) }
        }
        DiagLine(diag, cfg, pal)
        if (Build.VERSION.SDK_INT >= 31 && !a11yLive && !cfg.opaqueBubbleMode) {
            Text(
                "Erişilebilirlik anahtarı kilitliyse buraya dokun: Uygulama Bilgisi → sağ üst ⋮ → Kısıtlanan ayarlara izin ver",
                color = pal.textMuted,
                fontSize = 11.sp,
                modifier = Modifier
                    .fillMaxWidth()
                    .clickable { onOpenAppInfo() }
                    .padding(horizontal = 4.dp, vertical = 2.dp)
            )
        }
    }
}

@Composable
private fun DiagLine(diag: OverlayDiag, cfg: PatiConfig, pal: PatiPalette) {
    val modeStr = if (cfg.opaqueBubbleMode) "Opak Pencere" else "Tek Katman"
    val layerStr = if (!diag.running) "Kapalı" else "${diag.actualLayerType}"
    val errStr = if (diag.lastError.isBlank()) "yok" else diag.lastError.take(48)
    Box(
        modifier = Modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(8.dp))
            .background(pal.bgWindow)
            .border(1.dp, pal.border, RoundedCornerShape(8.dp))
            .padding(horizontal = 10.dp, vertical = 6.dp)
    ) {
        Text(
            "v1.0.4 · Katman: $layerStr · $modeStr · Opak: %${cfg.opacityPct} (v=${"%.2f".format(diag.viewAlpha)}, w=${"%.2f".format(diag.lpAlpha)}) · Geçirgen: ${if (diag.catNotTouchable) "E" else "H"} · Sınır: ${"%.2f".format(diag.maxObscuring)} · Hata: $errStr",
            color = pal.textMuted,
            fontSize = 10.sp
        )
    }
}

@Composable
private fun PermissionRow(
    label: String,
    granted: Boolean,
    pal: PatiPalette,
    statusOverride: String? = null,
    onClick: () -> Unit
) {
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(10.dp))
            .background(pal.bgControl)
            .border(1.dp, pal.border, RoundedCornerShape(10.dp))
            .clickable { onClick() }
            .padding(horizontal = 12.dp, vertical = 9.dp),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalAlignment = Alignment.CenterVertically
    ) {
        Text(label, color = pal.textMain, fontSize = 12.sp, modifier = Modifier.weight(1f), maxLines = 1, overflow = TextOverflow.Ellipsis)
        Text(
            statusOverride ?: if (granted) "Verildi" else "Ayarla",
            color = if (granted) pal.accent2 else pal.accent,
            fontSize = 12.sp,
            fontWeight = FontWeight.Bold
        )
    }
}

@Composable
private fun CardBox(title: String, pal: PatiPalette, content: @Composable () -> Unit) {
    Column(
        modifier = Modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(14.dp))
            .background(pal.bgCard)
            .border(1.dp, pal.border, RoundedCornerShape(14.dp))
            .padding(13.dp),
        verticalArrangement = Arrangement.spacedBy(5.dp)
    ) {
        Text(title, color = pal.accent2, fontSize = 11.sp, fontWeight = FontWeight.Bold)
        Spacer(Modifier.height(1.dp))
        content()
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun SliderRow(label: String, valueText: String, value: Float, range: ClosedFloatingPointRange<Float>, pal: PatiPalette, onChange: (Float) -> Unit) {
    Column {
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
            Text(label, color = pal.textMuted, fontSize = 12.sp)
            Text(valueText, color = pal.accent2, fontSize = 12.sp, fontWeight = FontWeight.Bold)
        }
        Slider(
            value = value,
            onValueChange = onChange,
            valueRange = range,
            thumb = {
                Box(
                    modifier = Modifier
                        .size(18.dp)
                        .clip(CircleShape)
                        .background(pal.accent)
                        .border(2.dp, pal.accentText, CircleShape)
                )
            },
            track = { state ->
                val frac = ((state.value - state.valueRange.start) / (state.valueRange.endInclusive - state.valueRange.start)).coerceIn(0f, 1f)
                Box(
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(8.dp)
                        .clip(RoundedCornerShape(4.dp))
                        .background(pal.bgControl)
                ) {
                    Box(
                        modifier = Modifier
                            .fillMaxWidth(frac)
                            .fillMaxHeight()
                            .clip(RoundedCornerShape(4.dp))
                            .background(pal.accent)
                    )
                }
            },
            colors = SliderDefaults.colors(
                thumbColor = pal.accent,
                activeTrackColor = pal.accent,
                inactiveTrackColor = pal.bgControl
            )
        )
    }
}

@Composable
private fun ToggleTile(label: String, checked: Boolean, pal: PatiPalette, modifier: Modifier = Modifier, onToggle: (Boolean) -> Unit) {
    Row(
        modifier = modifier
            .clip(RoundedCornerShape(10.dp))
            .background(pal.bgControl)
            .border(1.dp, if (checked) pal.accent.copy(alpha = 0.65f) else pal.border, RoundedCornerShape(10.dp))
            .clickable { onToggle(!checked) }
            .padding(horizontal = 10.dp, vertical = 5.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.SpaceBetween
    ) {
        Text(label, color = pal.textMain, fontSize = 12.sp, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
        Switch(
            checked = checked, onCheckedChange = onToggle,
            colors = SwitchDefaults.colors(
                checkedThumbColor = pal.accentText,
                checkedTrackColor = pal.accent,
                uncheckedThumbColor = pal.textMuted,
                uncheckedTrackColor = pal.bgWindow
            )
        )
    }
}

@Composable
private fun Chip(label: String, selected: Boolean, pal: PatiPalette, modifier: Modifier = Modifier, onClick: () -> Unit) {
    Box(
        modifier = modifier
            .clip(RoundedCornerShape(9.dp))
            .background(if (selected) pal.accent.copy(alpha = 0.22f) else pal.bgControl)
            .border(if (selected) 1.4.dp else 1.dp, if (selected) pal.accent else pal.border, RoundedCornerShape(9.dp))
            .clickable { onClick() }
            .padding(horizontal = 10.dp, vertical = 8.dp),
        contentAlignment = Alignment.Center
    ) {
        Text(
            label,
            color = if (selected) pal.accent else pal.textMain,
            fontSize = 12.sp,
            fontWeight = if (selected) FontWeight.Bold else FontWeight.Normal,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis
        )
    }
}

@Composable
private fun SmallPillButton(label: String, bg: Color, fg: Color, modifier: Modifier = Modifier, onClick: () -> Unit) {
    Box(
        modifier = modifier
            .clip(RoundedCornerShape(9.dp))
            .background(bg)
            .clickable { onClick() }
            .padding(horizontal = 13.dp, vertical = 9.dp),
        contentAlignment = Alignment.Center
    ) {
        Text(label, color = fg, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
    }
}

class CatPreviewView(ctx: Context) : View(ctx) {
    var drawState: CatDrawState? = null
    var anchorYRatio: Float = 0.78f
    var autoFitHero: Boolean = false
    override fun onDraw(canvas: Canvas) {
        val st = drawState ?: return
        val eff = if (autoFitHero && width > 0 && height > 0) {
            val fit = min(width / 138f, height / 132f).coerceIn(1.2f, 3.6f)
            st.copy(scale = fit)
        } else st
        CatCanvasRenderer.drawCat(canvas, width * 0.5f, height * anchorYRatio, eff)
    }
}

class PropPreviewView(ctx: Context) : View(ctx) {
    var kind: PropKind = PropKind.CACTUS
    var time: Float = 0f
    override fun onDraw(canvas: Canvas) {
        val s = resources.displayMetrics.density * (if (kind == PropKind.DESK_LAMP) 1.25f else 1.40f)
        CatCanvasRenderer.drawProp(canvas, kind, width * 0.5f, height * 0.90f, s, time)
    }
}
