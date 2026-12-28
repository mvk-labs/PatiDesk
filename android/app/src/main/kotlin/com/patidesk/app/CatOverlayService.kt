package com.patidesk.app

import android.annotation.SuppressLint
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.ServiceInfo
import android.content.res.Configuration
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.PixelFormat
import android.hardware.input.InputManager
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.SystemClock
import android.provider.Settings
import android.util.Log
import android.view.Choreographer
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.WindowManager
import java.util.Calendar
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.exp
import kotlin.math.hypot
import kotlin.math.max
import kotlin.math.min
import kotlin.math.sin
import kotlin.random.Random

/**
 * Zero-jitter, battery-friendly overlay service using a single VSync-locked
 * full-screen hardware-accelerated Canvas layer (FLAG_NOT_TOUCHABLE) plus tiny
 * invisible touch hitboxes over each cat and unlocked prop.
 *
 * Eliminates the classic Android WindowManager jitter caused by async Binder IPC
 * between updateViewLayout() and View.invalidate(), while keeping:
 * - True 60/120 Hz VSync smoothness while moving, chasing, jumping, or dragging
 * - 0% CPU (0 FPS) when screen is OFF
 * - ~10.5 FPS when resting peacefully in Battery Saver mode
 */
class CatOverlayService : Service() {
    companion object {
        const val ACTION_STOP = "com.patidesk.app.STOP_OVERLAY"
        const val ACTION_PET = "com.patidesk.app.PET_CAT"
        const val ACTION_SUMMON = "com.patidesk.app.SUMMON_CATS"
        const val ACTION_JUMP = "com.patidesk.app.JUMP_CATS"
        const val ACTION_SLEEP = "com.patidesk.app.TOGGLE_SLEEP"
        const val ACTION_YARN = "com.patidesk.app.THROW_YARN"
        const val ACTION_RESET_PROPS = "com.patidesk.app.RESET_PROPS"
        const val ACTION_SYNC_CONFIG = "com.patidesk.app.SYNC_CONFIG"
        const val ACTION_REFRESH_LAYER = "com.patidesk.app.REFRESH_LAYER"
        private const val CH_ID = "patidesk_overlay"
        private const val NOTIF_ID = 1001
        private const val HITBOX_SYNC_MS = 140L
    }

    private lateinit var wm: WindowManager
    private var activeWm: WindowManager? = null
    private var usingA11yLayer = false
    private var lastLayerError = ""
    private var lastDiagSig = 0
    private val handler = Handler(Looper.getMainLooper())
    private val choreographer = Choreographer.getInstance()
    private var screenOn = true
    private var running = false
    private var vsyncPending = false
    private var idleTimerPending = false
    private var lastFrameNs = 0L

    private var screenW = 1280
    private var screenH = 800
    private var lastTouchX = 640f
    private var seasonTime = 0f
    private val sceneLoc = IntArray(2)

    private var sceneView: SceneOverlayView? = null
    private var sceneLp: WindowManager.LayoutParams? = null
    private var lastSceneAlpha = -1f

    private val cats = mutableListOf<CatEntity>()
    private val props = mutableMapOf<PropKind, PropEntity>()
    private val seasonParticles = mutableListOf<SeasonFlake>()
    private var lastConfigSig = -1
    private var pairPlayCooldown = 6f
    private var ambientTimer = 42f

    private data class SeasonFlake(
        var x: Float,
        var y: Float,
        var vx: Float,
        var vy: Float,
        var size: Float,
        var spin: Float,
        var spinVel: Float,
        var phase: Float,
        var variant: Int,
        var alpha: Float
    )

    private inner class CatEntity(val idx: Int) {
        lateinit var hitView: View
        lateinit var hitLp: WindowManager.LayoutParams
        var lastHitX = Int.MIN_VALUE
        var lastHitY = Int.MIN_VALUE
        var lastHitW = -1
        var lastHitH = -1
        var lastHitSyncMs = 0L
        var dragging = false

        var x = 400f
        var y = 620f
        var vx = 0f
        var vy = 0f
        var grounded = true
        var onCushion = false
        var facing = 1
        var pose = CatPose.WALK
        var stateTimer = 3.5f
        var animTime = idx * 1.7f
        var animPhase = idx * 2.1f
        var blinkTimer = 2.2f + idx * 0.8f
        var blinkVal = 0f
        var squashX = 1f
        var squashY = 1f
        var grabTilt = 0f
        var spotAlpha = 0f
        var petCount = 0
        var petDecay = 0f
        var pendingNap = false
        var particleAccum = 0f
        var pawAccum = 0f
        var propBumpCooldown = 0f
        var lastTapMs = 0L
        var pendingTapRunnable: Runnable? = null
        val worldPawTrail = mutableListOf<CatPawPrint>()
        val particles = mutableListOf<CatParticle>()

        fun scalePx(cfg: PatiConfig): Float {
            val d = resources.displayMetrics.density
            return (cfg.scalePct / 100f) * d * 1.0f
        }

        fun syncHitbox(cfg: PatiConfig, force: Boolean = false) {
            val bubble = cfg.opaqueBubbleMode
            if (!bubble && dragging && !force) return
            val now = SystemClock.elapsedRealtime()
            if (!bubble && !force && now - lastHitSyncMs < HITBOX_SYNC_MS) return

            val s = scalePx(cfg)
            val wantW = if (bubble) (156f * s).toInt().coerceIn(130, max(180, screenW))
            else (96f * s).toInt().coerceIn(84, max(120, screenW))
            val wantH = if (bubble) (124f * s).toInt().coerceIn(110, max(160, screenH))
            else (86f * s).toInt().coerceIn(76, max(110, screenH))
            val anchorRatioY = if (bubble) 0.80f else 0.78f
            val wantX = (x - wantW * 0.5f - (if (bubble) 0 else sceneLoc[0])).toInt()
            val wantY = (y - wantH * anchorRatioY - (if (bubble) 0 else sceneLoc[1])).toInt()
            val wantAlpha = if (bubble) cfg.opacityPct / 100f else 1f
            if (hitView.alpha != wantAlpha) hitView.alpha = wantAlpha

            if (bubble) {
                if (wantX == lastHitX && wantY == lastHitY && wantW == lastHitW && wantH == lastHitH) return
            } else if (!force && abs(wantX - lastHitX) < 10 && abs(wantY - lastHitY) < 10 &&
                wantW == lastHitW && wantH == lastHitH
            ) return

            lastHitSyncMs = now
            lastHitX = wantX; lastHitY = wantY; lastHitW = wantW; lastHitH = wantH
            hitLp.x = wantX; hitLp.y = wantY; hitLp.width = wantW; hitLp.height = wantH
            hitLp.flags = WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or
                WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS
            hitLp.alpha = 1.0f
            try { activeWm?.updateViewLayout(hitView, hitLp) } catch (_: Throwable) {}
        }

        fun spawnParticles(kind: Int, count: Int) {
            repeat(count) {
                if (particles.size > 24) particles.removeAt(0)
                val px = if (kind == 1) 18f else (Random.nextFloat() - 0.5f) * 28f
                val py = if (kind == 1) -44f else -42f - Random.nextFloat() * 14f
                particles.add(
                    CatParticle(
                        kind = kind,
                        x = px, y = py,
                        vx = if (kind == 1) 8f else (Random.nextFloat() - 0.5f) * 20f,
                        vy = if (kind == 1) -18f else -24f - Random.nextFloat() * 16f,
                        maxAge = if (kind == 1) 1.5f else 1.15f,
                        size = if (kind == 1) 10f else if (kind == 3) 4.2f else 5.8f
                    )
                )
            }
        }
    }

    private inner class PropEntity(val sim: PropSimState) {
        lateinit var hitView: View
        lateinit var hitLp: WindowManager.LayoutParams
        var lastHitX = Int.MIN_VALUE
        var lastHitY = Int.MIN_VALUE
        var lastHitW = -1
        var lastHitH = -1
        var lastTouchable = true
        var lastHitSyncMs = 0L

        fun scalePx(): Float = resources.displayMetrics.density * 1.10f

        fun syncHitbox(cfg: PatiConfig, force: Boolean = false) {
            val bubble = cfg.opaqueBubbleMode
            if (!bubble && sim.dragging && !force) return
            val now = SystemClock.elapsedRealtime()
            // In opaqueBubbleMode, NEVER attach FLAG_NOT_TOUCHABLE so One UI cannot clamp opacity to 0.80.
            val wantTouchable = bubble || !cfg.lockProps
            if (!bubble && !force && wantTouchable == lastTouchable && now - lastHitSyncMs < HITBOX_SYNC_MS) return

            val s = scalePx()
            val isLamp = sim.kind == PropKind.DESK_LAMP
            val w = if (bubble) ((if (isLamp) 94f else 62f) * s).toInt().coerceIn(64, screenW)
            else (54f * s).toInt().coerceIn(56, screenW)
            val h = if (bubble) ((if (isLamp) 86f else 68f) * s).toInt().coerceIn(64, screenH)
            else (56f * s).toInt().coerceIn(56, screenH)
            val x = (sim.x - w * 0.5f - (if (bubble) 0 else sceneLoc[0])).toInt()
            val y = (sim.y - h * 0.86f - (if (bubble) 0 else sceneLoc[1])).toInt()
            val wantAlpha = if (bubble) cfg.opacityPct / 100f else 1f
            if (hitView.alpha != wantAlpha) hitView.alpha = wantAlpha

            if (bubble) {
                if (wantTouchable == lastTouchable && x == lastHitX && y == lastHitY && w == lastHitW && h == lastHitH) return
            } else if (!force && wantTouchable == lastTouchable &&
                abs(x - lastHitX) < 10 && abs(y - lastHitY) < 10 &&
                w == lastHitW && h == lastHitH
            ) return

            lastHitSyncMs = now
            lastHitX = x; lastHitY = y; lastHitW = w; lastHitH = h; lastTouchable = wantTouchable
            hitLp.x = x; hitLp.y = y; hitLp.width = w; hitLp.height = h
            hitLp.flags = if (wantTouchable) {
                WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                    WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or
                    WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS
            } else {
                WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                    WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE or
                    WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or
                    WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS
            }
            hitLp.alpha = 1.0f
            try { activeWm?.updateViewLayout(hitView, hitLp) } catch (_: Throwable) {}
        }
    }

    private val screenReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context?, intent: Intent?) {
            when (intent?.action) {
                Intent.ACTION_SCREEN_OFF -> {
                    screenOn = false
                    cancelLoops()
                }
                Intent.ACTION_SCREEN_ON -> {
                    screenOn = true
                    lastFrameNs = 0L
                    requestImmediateVsync()
                }
            }
        }
    }

    private val vsyncCallback = Choreographer.FrameCallback { frameTimeNs ->
        vsyncPending = false
        onFrame(frameTimeNs)
    }

    private val idleWakeRunnable = Runnable {
        idleTimerPending = false
        onFrame(System.nanoTime())
    }

    private fun cancelLoops() {
        if (vsyncPending) {
            choreographer.removeFrameCallback(vsyncCallback)
            vsyncPending = false
        }
        if (idleTimerPending) {
            handler.removeCallbacks(idleWakeRunnable)
            idleTimerPending = false
        }
    }

    /** Idempotent — safe to call on every touch event without ever starving the active frame! */
    private fun requestImmediateVsync() {
        if (!running || !screenOn) return
        if (idleTimerPending) {
            handler.removeCallbacks(idleWakeRunnable)
            idleTimerPending = false
        }
        if (!vsyncPending) {
            vsyncPending = true
            choreographer.postFrameCallback(vsyncCallback)
        }
    }

    private fun onFrame(frameTimeNs: Long) {
        if (!running || !screenOn) return
        val dt = if (lastFrameNs == 0L) {
            0.016f
        } else {
            ((frameTimeNs - lastFrameNs) / 1_000_000_000f).coerceIn(0.001f, 0.05f)
        }
        lastFrameNs = frameTimeNs

        val cfg = PatiStore.config.value
        val sig = cfg.hashCode()
        if (sig != lastConfigSig) {
            lastConfigSig = sig
            syncOverlays(cfg)
        }

        val activeSeason = resolvedSeason(cfg)
        val sv = sceneView
        if (sv != null) {
            val needScene = !cfg.opaqueBubbleMode || activeSeason != SeasonTheme.OFF
            val wantVis = if (needScene) View.VISIBLE else View.GONE
            if (sv.visibility != wantVis) sv.visibility = wantVis
            if (needScene && !cfg.opaqueBubbleMode) sv.getLocationOnScreen(sceneLoc)
            val wantAlpha = cfg.opacityPct / 100f
            if (wantAlpha != lastSceneAlpha) {
                lastSceneAlpha = wantAlpha
                sv.alpha = wantAlpha
            }
        }
        var anyCatBusy = false
        for (cat in cats) {
            stepCat(cat, cfg, dt)
            cat.syncHitbox(cfg)
            if (cfg.opaqueBubbleMode) cat.hitView.invalidate()
            if (cat.pose in listOf(
                    CatPose.WALK, CatPose.CHASE, CatPose.PANIC, CatPose.GRABBED,
                    CatPose.STRETCH, CatPose.JUMP, CatPose.FALL, CatPose.NIBBLE
                ) || !cat.grounded || cat.particles.isNotEmpty() ||
                cat.worldPawTrail.isNotEmpty() || abs(cat.squashX - 1f) > 0.015f ||
                abs(cat.grabTilt) > 0.25f
            ) {
                anyCatBusy = true
            }
        }

        if (cfg.catsPlayTogether && cats.size >= 2) {
            stepPairPlay(dt)
        }

        var anyPropActive = false
        val fy = floorY()
        val d = resources.displayMetrics.density
        for (pe in props.values) {
            val moved = CatSimLogic.stepPropPhysics(
                pe.sim, dt, fy, 44f * d, screenW - 44f * d, cfg.propGravity, d
            )
            pe.syncHitbox(cfg)
            if (cfg.opaqueBubbleMode) pe.hitView.invalidate()
            if (moved) anyPropActive = true
        }

        val seasonOn = activeSeason != SeasonTheme.OFF
        if (seasonOn) {
            seasonTime += dt
            stepSeason(activeSeason, cfg.seasonIntensity, dt)
        } else {
            seasonTime += dt
        }

        if (!cfg.opaqueBubbleMode || seasonOn) {
            sv?.invalidate()
        }
        publishDiag(cfg)

        val delay = CatSimLogic.computeFrameDelayMs(
            screenOn = screenOn,
            anyCatBusy = anyCatBusy,
            anyPropActive = anyPropActive,
            seasonActive = seasonOn,
            batterySaverFps = cfg.batterySaverFps
        )
        when {
            delay == 0L -> cancelLoops()
            delay <= 20L -> requestImmediateVsync()
            else -> {
                if (!idleTimerPending) {
                    idleTimerPending = true
                    handler.postDelayed(idleWakeRunnable, delay)
                }
            }
        }
    }

    private fun hasStandardOverlayPerm(): Boolean =
        Build.VERSION.SDK_INT < 23 || Settings.canDrawOverlays(this)

    private fun canDrawNow(): Boolean =
        hasStandardOverlayPerm() || PatiAccessibilityService.instance != null

    private fun resolveLayerTarget(): Pair<WindowManager, Boolean> {
        val a11y = PatiAccessibilityService.instance
        if (a11y != null) {
            return (a11y.getSystemService(WINDOW_SERVICE) as WindowManager) to true
        }
        return wm to false
    }

    private fun windowTypeFor(useA11y: Boolean): Int = when {
        useA11y -> WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY
        Build.VERSION.SDK_INT >= 26 -> WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY
        else -> @Suppress("DEPRECATION") WindowManager.LayoutParams.TYPE_PHONE
    }

    private fun publishDiag(cfg: PatiConfig) {
        val maxObs = if (Build.VERSION.SDK_INT >= 31) {
            try { getSystemService(InputManager::class.java)?.maximumObscuringOpacityForTouch ?: 0.8f }
            catch (_: Throwable) { 0.8f }
        } else 1f
        val d = OverlayDiag(
            running = running,
            actualLayerType = sceneLp?.type ?: windowTypeFor(usingA11yLayer),
            bubbleMode = cfg.opaqueBubbleMode,
            catNotTouchable = !cfg.opaqueBubbleMode,
            viewAlpha = if (cfg.opaqueBubbleMode) (cats.firstOrNull()?.hitView?.alpha ?: (cfg.opacityPct / 100f))
            else (sceneView?.alpha ?: (cfg.opacityPct / 100f)),
            lpAlpha = sceneLp?.alpha ?: 1f,
            maxObscuring = maxObs,
            lastError = lastLayerError
        )
        val sig = d.hashCode()
        if (sig != lastDiagSig) {
            lastDiagSig = sig
            PatiStore.setDiag(d)
        }
    }

    private fun safeRemove(targetWm: WindowManager?, view: View?) {
        if (targetWm == null || view == null) return
        try { targetWm.removeView(view) } catch (_: Throwable) {}
    }

    private fun floorY(): Float = screenH - 58f * resources.displayMetrics.density

    private fun resolvedSeason(cfg: PatiConfig): SeasonTheme {
        val month = Calendar.getInstance().get(Calendar.MONTH) + 1
        return CatSimLogic.resolveSeason(cfg.season, month)
    }

    override fun onCreate() {
        super.onCreate()
        PatiStore.load(this)
        if (!canDrawNow()) {
            stopSelf()
            return
        }

        wm = getSystemService(WINDOW_SERVICE) as WindowManager
        val (targetWm, useA11y) = resolveLayerTarget()
        activeWm = targetWm
        usingA11yLayer = useA11y
        updateScreenBounds()
        createChannel()
        if (Build.VERSION.SDK_INT >= 34) {
            startForeground(NOTIF_ID, buildNotification(), ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE)
        } else {
            startForeground(NOTIF_ID, buildNotification())
        }

        createSceneLayer()
        val cfg = PatiStore.config.value
        ambientTimer = randomAmbientInterval(cfg)
        lastConfigSig = cfg.hashCode()
        syncOverlays(cfg)

        registerReceiver(screenReceiver, IntentFilter().apply {
            addAction(Intent.ACTION_SCREEN_OFF)
            addAction(Intent.ACTION_SCREEN_ON)
        })

        running = true
        PatiStore.setOverlayRunning(true)
        lastFrameNs = 0L
        requestImmediateVsync()
    }

    private fun createSceneLayer() {
        val targetWm = activeWm ?: wm
        val sv = SceneOverlayView(this).apply {
            fitsSystemWindows = false
            alpha = PatiStore.config.value.opacityPct / 100f
        }
        val slp = WindowManager.LayoutParams(
            screenW, screenH, windowTypeFor(usingA11yLayer),
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE or
                WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or
                WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS,
            PixelFormat.TRANSLUCENT
        ).apply {
            gravity = Gravity.TOP or Gravity.START
            x = 0; y = 0
            alpha = 1.0f
            if (Build.VERSION.SDK_INT >= 28) {
                layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES
            }
        }
        try {
            targetWm.addView(sv, slp)
            sceneView = sv
            sceneLp = slp
            lastSceneAlpha = sv.alpha
            lastLayerError = ""
            sv.post { sv.getLocationOnScreen(sceneLoc) }
            Log.i("PatiDesk.Overlay", "Scene added type=${slp.type} a11y=$usingA11yLayer")
        } catch (t: Throwable) {
            lastLayerError = "${t.javaClass.simpleName}: ${t.message}"
            Log.e("PatiDesk.Overlay", "Scene addView failed type=${slp.type} a11y=$usingA11yLayer: $lastLayerError")
            if (usingA11yLayer && hasStandardOverlayPerm()) {
                usingA11yLayer = false
                activeWm = wm
                slp.type = windowTypeFor(false)
                try {
                    wm.addView(sv, slp)
                    sceneView = sv
                    sceneLp = slp
                    lastSceneAlpha = sv.alpha
                    sv.post { sv.getLocationOnScreen(sceneLoc) }
                    Log.i("PatiDesk.Overlay", "Scene fallback added type=${slp.type}")
                } catch (t2: Throwable) {
                    lastLayerError = "fallback ${t2.javaClass.simpleName}: ${t2.message}"
                    Log.e("PatiDesk.Overlay", "Scene fallback failed: $lastLayerError")
                }
            }
        }
        publishDiag(PatiStore.config.value)
    }

    private fun makeOverlayLp(w: Int, h: Int, useA11y: Boolean, flags: Int, x: Int, y: Int): WindowManager.LayoutParams =
        WindowManager.LayoutParams(w, h, windowTypeFor(useA11y), flags, PixelFormat.TRANSLUCENT).apply {
            gravity = Gravity.TOP or Gravity.START
            this.x = x
            this.y = y
            alpha = 1.0f
            token = null
        }

    private fun rebindOverlayLayer() {
        if (!running) return
        val (nextWm, nextUseA11y) = resolveLayerTarget()
        val a11yHash = PatiAccessibilityService.instance?.hashCode() ?: 0
        Log.i("PatiDesk.Overlay", "rebindOverlayLayer curA11y=$usingA11yLayer -> nextA11y=$nextUseA11y sameWm=${nextWm === activeWm} a11yHash=$a11yHash")
        if (nextUseA11y == usingA11yLayer && nextWm === activeWm) return

        val oldWm = activeWm
        cats.forEach { safeRemove(oldWm, it.hitView) }
        props.values.forEach { safeRemove(oldWm, it.hitView) }
        safeRemove(oldWm, sceneView)
        sceneView = null
        sceneLp = null

        if (!nextUseA11y && !hasStandardOverlayPerm()) {
            stopSelf()
            return
        }

        activeWm = nextWm
        usingA11yLayer = nextUseA11y
        lastSceneAlpha = -1f
        createSceneLayer()

        val cfg = PatiStore.config.value
        val activeUseA11y = usingA11yLayer
        var okProps = 0
        var okCats = 0
        props.values.forEach { pe ->
            val lp = makeOverlayLp(pe.hitLp.width, pe.hitLp.height, activeUseA11y, pe.hitLp.flags, pe.hitLp.x, pe.hitLp.y)
            pe.hitLp = lp
            try {
                activeWm?.addView(pe.hitView, lp)
                okProps++
            } catch (t: Throwable) {
                Log.e("PatiDesk.Overlay", "Prop rebind failed ${pe.sim.kind}: ${t.javaClass.simpleName}: ${t.message}")
            }
            pe.syncHitbox(cfg, force = true)
        }
        cats.forEach { c ->
            val lp = makeOverlayLp(c.hitLp.width, c.hitLp.height, activeUseA11y, c.hitLp.flags, c.hitLp.x, c.hitLp.y)
            c.hitLp = lp
            try {
                activeWm?.addView(c.hitView, lp)
                okCats++
            } catch (t: Throwable) {
                Log.e("PatiDesk.Overlay", "Cat rebind failed idx=${c.idx}: ${t.javaClass.simpleName}: ${t.message}")
            }
            c.syncHitbox(cfg, force = true)
        }
        Log.i("PatiDesk.Overlay", "rebind complete a11y=$activeUseA11y type=${windowTypeFor(activeUseA11y)} props=$okProps cats=$okCats")
        publishDiag(cfg)
        try {
            val nm = getSystemService(NOTIFICATION_SERVICE) as NotificationManager
            nm.notify(NOTIF_ID, buildNotification())
        } catch (_: Throwable) {}
        requestImmediateVsync()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        val cfg = PatiStore.config.value
        when (intent?.action) {
            ACTION_STOP -> { stopSelf(); return START_NOT_STICKY }
            ACTION_PET -> {
                cats.forEach { triggerPet(it) }
                requestImmediateVsync()
            }
            ACTION_SUMMON -> {
                val fy = floorY()
                cats.forEachIndexed { i, c ->
                    c.onCushion = false
                    c.grounded = true
                    c.x = (screenW * (0.28f + i * 0.22f)).coerceIn(72f, screenW - 72f)
                    c.y = fy
                    c.vx = 0f; c.vy = 0f
                    c.pose = CatPose.SIT
                    c.stateTimer = 4f
                    c.squashX = 1.15f; c.squashY = 0.87f
                    c.spawnParticles(3, 3)
                    c.syncHitbox(cfg, force = true)
                }
                if (cfg.soundEnabled) CatVoiceEngine.playMeow(cfg.soundPack, cfg.soundVolumePct, 1.06f, true)
                requestImmediateVsync()
            }
            ACTION_JUMP -> {
                val d = resources.displayMetrics.density
                cats.forEach { c ->
                    if (c.pose != CatPose.GRABBED) {
                        c.onCushion = false
                        c.grounded = false
                        c.vy = -(560f + Random.nextFloat() * 90f) * d
                        c.vx = c.facing * (110f + Random.nextFloat() * 70f) * d
                        c.pose = CatPose.JUMP
                        c.spawnParticles(2, 3)
                    }
                }
                if (cfg.soundEnabled) CatVoiceEngine.playMeow(cfg.soundPack, cfg.soundVolumePct, 1.14f, true)
                requestImmediateVsync()
            }
            ACTION_SLEEP -> {
                val anyAwake = cats.any { it.pose != CatPose.SLEEP && it.pose != CatPose.LOAF }
                cats.forEach { c ->
                    c.pose = if (anyAwake) CatPose.SLEEP else CatPose.SIT
                    c.stateTimer = if (anyAwake) 45f * cfg.durationMultiplier() else 6f * cfg.durationMultiplier()
                    if (!anyAwake) c.spawnParticles(3, 2)
                }
                requestImmediateVsync()
            }
            ACTION_YARN -> {
                val d = resources.displayMetrics.density
                if (!cfg.enableYarn) {
                    PatiStore.update(this) { it.copy(enableYarn = true) }
                }
                syncOverlays(PatiStore.config.value)
                props[PropKind.YARN_BALL]?.let { pe ->
                    pe.sim.x = screenW * (0.25f + Random.nextFloat() * 0.50f)
                    pe.sim.y = screenH * 0.30f
                    pe.sim.vx = (if (Random.nextBoolean()) 1f else -1f) * (260f + Random.nextFloat() * 140f) * d
                    pe.sim.vy = -190f * d
                    pe.sim.spinRad = 0f
                    pe.syncHitbox(PatiStore.config.value, force = true)
                    cats.forEach { c ->
                        if (c.pose != CatPose.GRABBED && c.pose != CatPose.SLEEP) {
                            c.facing = if (pe.sim.x >= c.x) 1 else -1
                            c.pose = CatPose.CHASE
                            c.stateTimer = 3.2f
                        }
                    }
                }
                requestImmediateVsync()
            }
            ACTION_RESET_PROPS -> {
                PatiStore.clearPropSpots(this)
                arrangePropsDefault()
                requestImmediateVsync()
            }
            ACTION_SYNC_CONFIG -> {
                syncOverlays(cfg)
                lastConfigSig = cfg.hashCode()
                requestImmediateVsync()
            }
            ACTION_REFRESH_LAYER -> {
                rebindOverlayLayer()
            }
        }
        return START_STICKY
    }

    override fun onConfigurationChanged(newConfig: Configuration) {
        super.onConfigurationChanged(newConfig)
        updateScreenBounds()
        sceneLp?.let { lp ->
            lp.width = screenW
            lp.height = screenH
            sceneView?.let { sv ->
                try { activeWm?.updateViewLayout(sv, lp) } catch (_: Throwable) {}
                sv.post { sv.getLocationOnScreen(sceneLoc) }
            }
        }
        val cfg = PatiStore.config.value
        val d = resources.displayMetrics.density
        val fy = floorY()
        cats.forEach { c ->
            c.x = c.x.coerceIn(60f, screenW - 60f)
            c.y = if (c.onCushion) c.y.coerceIn(100f * d, fy - 40f * d) else fy
            c.syncHitbox(cfg, force = true)
        }
        props.values.forEach { pe ->
            pe.sim.x = pe.sim.x.coerceIn(44f * d, screenW - 44f * d)
            pe.sim.y = min(pe.sim.y, fy)
            pe.syncHitbox(cfg, force = true)
        }
        requestImmediateVsync()
    }

    private fun updateScreenBounds() {
        if (Build.VERSION.SDK_INT >= 30) {
            val b = wm.currentWindowMetrics.bounds
            screenW = max(320, b.width())
            screenH = max(320, b.height())
        } else {
            val dm = resources.displayMetrics
            screenW = max(320, dm.widthPixels)
            screenH = max(320, dm.heightPixels)
        }
    }

    private fun syncOverlays(cfg: PatiConfig) {
        if (!canDrawNow()) return

        if (resolvedSeason(cfg) == SeasonTheme.OFF) {
            seasonParticles.clear()
        }

        // Sync prop touch hitboxes (rendered directly inside SceneOverlayView)
        for (kind in PropKind.entries) {
            val want = cfg.isPropEnabled(kind)
            val existing = props[kind]
            if (want && existing == null) {
                addPropHitbox(kind, cfg)
            } else if (!want && existing != null) {
                safeRemove(activeWm, existing.hitView)
                props.remove(kind)
            } else {
                existing?.syncHitbox(cfg, force = true)
            }
        }

        // Sync active cat count (1..3)
        val wantCats = cfg.activeCatCount.coerceIn(1, 3)
        while (cats.size > wantCats) {
            val removed = cats.removeAt(cats.lastIndex)
            removed.pendingTapRunnable?.let { handler.removeCallbacks(it) }
            safeRemove(activeWm, removed.hitView)
        }
        while (cats.size < wantCats) {
            addCatHitbox(cats.size, cfg)
        }
        cats.forEach { it.syncHitbox(cfg, force = true) }
    }

    @SuppressLint("ClickableViewAccessibility")
    private fun addCatHitbox(idx: Int, cfg: PatiConfig) {
        val cat = CatEntity(idx)
        val d = resources.displayMetrics.density
        val savedSpot = PatiStore.loadCushionSpot(this, idx)
        val defaultFrac = when (idx) {
            0 -> 0.78f
            1 -> 0.24f
            else -> 0.52f
        }
        if (savedSpot.third) {
            cat.x = (savedSpot.first * screenW).coerceIn(64f, screenW - 64f)
            cat.y = (savedSpot.second * screenH).coerceIn(100f * d, floorY() - 30f * d)
            cat.onCushion = true
            cat.pose = CatPose.SIT
        } else {
            cat.x = screenW * defaultFrac
            cat.y = floorY()
            cat.onCushion = false
            cat.pose = if (idx == 0) CatPose.WALK else CatPose.SIT
        }
        cat.facing = if (idx == 1) 1 else -1

        val s = cat.scalePx(cfg)
        val bubble = cfg.opaqueBubbleMode
        val w = if (bubble) (156f * s).toInt().coerceIn(130, max(180, screenW))
        else (96f * s).toInt().coerceIn(84, max(120, screenW))
        val h = if (bubble) (124f * s).toInt().coerceIn(110, max(160, screenH))
        else (86f * s).toInt().coerceIn(76, max(110, screenH))

        cat.hitView = CatWindowView(this, cat).apply {
            setBackgroundColor(Color.TRANSPARENT)
            alpha = if (bubble) cfg.opacityPct / 100f else 1f
        }
        cat.hitLp = makeOverlayLp(
            w, h, usingA11yLayer,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or
                WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS,
            (cat.x - w * 0.5f - (if (bubble) 0 else sceneLoc[0])).toInt(),
            (cat.y - h * (if (bubble) 0.80f else 0.78f) - (if (bubble) 0 else sceneLoc[1])).toInt()
        )

        var downRawX = 0f; var downRawY = 0f
        var startX = 0f; var startY = 0f
        var lastRawX = 0f; var downMs = 0L
        val slop = 10f * d

        cat.hitView.setOnTouchListener { _, ev ->
            val now = SystemClock.elapsedRealtime()
            when (ev.actionMasked) {
                MotionEvent.ACTION_DOWN -> {
                    downRawX = ev.rawX; downRawY = ev.rawY
                    lastRawX = ev.rawX; downMs = now
                    startX = cat.x; startY = cat.y
                    cat.dragging = false
                    lastTouchX = ev.rawX
                    true
                }
                MotionEvent.ACTION_MOVE -> {
                    val dx = ev.rawX - downRawX
                    val dy = ev.rawY - downRawY
                    if (!cat.dragging && hypot(dx, dy) > slop) {
                        cat.dragging = true
                        cat.pendingTapRunnable?.let { handler.removeCallbacks(it) }
                        cat.onCushion = false
                        cat.grounded = false
                        cat.pose = CatPose.GRABBED
                        val c = PatiStore.config.value
                        if (c.soundEnabled) CatVoiceEngine.playMeow(c.soundPack, c.soundVolumePct, 1.16f, true)
                    }
                    if (cat.dragging) {
                        val moveDx = ev.rawX - lastRawX
                        lastRawX = ev.rawX
                        cat.grabTilt = (cat.grabTilt * 0.65f + (-moveDx * 1.15f).coerceIn(-20f, 20f) * 0.35f)
                        cat.x = (startX + dx).coerceIn(50f, screenW - 50f)
                        cat.y = (startY + dy).coerceIn(90f * d, screenH - 32f * d)
                        val cur = PatiStore.config.value
                        if (cur.opaqueBubbleMode) cat.syncHitbox(cur, force = true)
                        // Idempotent VSync request — NEVER cancels or starves frame rendering!
                        requestImmediateVsync()
                    }
                    true
                }
                MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
                    if (cat.dragging) {
                        cat.dragging = false
                        val fy = floorY()
                        if (cat.y < fy - 68f * d) {
                            cat.onCushion = true
                            cat.grounded = true
                            cat.vx = 0f; cat.vy = 0f
                            cat.pose = CatPose.SIT
                            cat.stateTimer = 8f
                            cat.squashX = 1.18f; cat.squashY = 0.84f
                            cat.spawnParticles(2, 3)
                            PatiStore.saveCushionSpot(this, cat.idx, cat.x / screenW, cat.y / screenH, true)
                        } else {
                            cat.onCushion = false
                            cat.pose = CatPose.FALL
                            cat.stateTimer = 2.4f
                            cat.grounded = false
                            PatiStore.saveCushionSpot(this, cat.idx, 0.5f, 0.72f, false)
                        }
                        cat.syncHitbox(PatiStore.config.value, force = true)
                        requestImmediateVsync()
                    } else if (ev.actionMasked == MotionEvent.ACTION_UP && (now - downMs) < 420L) {
                        if (now - cat.lastTapMs < 300L) {
                            cat.lastTapMs = 0L
                            cat.pendingTapRunnable?.let { handler.removeCallbacks(it) }
                            cat.onCushion = false
                            cat.grounded = false
                            cat.vy = -560f * d
                            cat.vx = cat.facing * 130f * d
                            cat.pose = CatPose.JUMP
                            cat.spawnParticles(2, 4)
                            val c = PatiStore.config.value
                            if (c.soundEnabled) CatVoiceEngine.playMeow(c.soundPack, c.soundVolumePct, 1.12f, true)
                            requestImmediateVsync()
                        } else {
                            cat.lastTapMs = now
                            val r = Runnable { triggerPet(cat) }
                            cat.pendingTapRunnable = r
                            handler.postDelayed(r, 240L)
                        }
                    }
                    true
                }
                else -> false
            }
        }

        try {
            activeWm?.addView(cat.hitView, cat.hitLp)
            cats.add(cat)
            cat.syncHitbox(cfg, force = true)
        } catch (_: Throwable) {}
    }

    @SuppressLint("ClickableViewAccessibility")
    private fun addPropHitbox(kind: PropKind, cfg: PatiConfig) {
        val d = resources.displayMetrics.density
        val saved = PatiStore.loadPropSpot(this, kind)
        val defaultPos = defaultPropPos(kind)
        val px = ((saved?.first ?: defaultPos.first) * screenW).coerceIn(44f * d, screenW - 44f * d)
        val py = ((saved?.second ?: (floorY() / screenH)) * screenH).coerceIn(100f * d, floorY())
        val pe = PropEntity(PropSimState(kind = kind, x = px, y = py))
        val s = pe.scalePx()
        val bubble = cfg.opaqueBubbleMode
        val isLamp = kind == PropKind.DESK_LAMP
        val w = if (bubble) ((if (isLamp) 94f else 62f) * s).toInt().coerceIn(64, screenW)
        else (54f * s).toInt().coerceIn(56, screenW)
        val h = if (bubble) ((if (isLamp) 86f else 68f) * s).toInt().coerceIn(64, screenH)
        else (56f * s).toInt().coerceIn(56, screenH)

        pe.hitView = PropWindowView(this, pe).apply {
            setBackgroundColor(Color.TRANSPARENT)
            alpha = if (bubble) cfg.opacityPct / 100f else 1f
        }
        pe.hitLp = makeOverlayLp(
            w, h, usingA11yLayer,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or
                WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS,
            (pe.sim.x - w * 0.5f - (if (bubble) 0 else sceneLoc[0])).toInt(),
            (pe.sim.y - h * 0.86f - (if (bubble) 0 else sceneLoc[1])).toInt()
        )

        var downRawX = 0f; var downRawY = 0f
        var startX = 0f; var startY = 0f
        var lastRawX = 0f; var lastRawY = 0f
        val slop = 8f * d

        pe.hitView.setOnTouchListener { _, ev ->
            val curCfg = PatiStore.config.value
            if (curCfg.lockProps) return@setOnTouchListener false
            when (ev.actionMasked) {
                MotionEvent.ACTION_DOWN -> {
                    downRawX = ev.rawX; downRawY = ev.rawY
                    lastRawX = ev.rawX; lastRawY = ev.rawY
                    startX = pe.sim.x; startY = pe.sim.y
                    pe.sim.dragging = false
                    true
                }
                MotionEvent.ACTION_MOVE -> {
                    val dx = ev.rawX - downRawX
                    val dy = ev.rawY - downRawY
                    if (!pe.sim.dragging && hypot(dx, dy) > slop) {
                        pe.sim.dragging = true
                        pe.sim.vx = 0f; pe.sim.vy = 0f
                    }
                    if (pe.sim.dragging) {
                        val mdx = ev.rawX - lastRawX
                        val mdy = ev.rawY - lastRawY
                        lastRawX = ev.rawX; lastRawY = ev.rawY
                        if (kind == PropKind.YARN_BALL) {
                            pe.sim.vx = (pe.sim.vx * 0.5f + mdx * 24f).coerceIn(-650f * d, 650f * d)
                            pe.sim.vy = (pe.sim.vy * 0.5f + mdy * 24f).coerceIn(-650f * d, 650f * d)
                        }
                        pe.sim.x = (startX + dx).coerceIn(40f * d, screenW - 40f * d)
                        pe.sim.y = (startY + dy).coerceIn(90f * d, floorY())
                        if (curCfg.opaqueBubbleMode) pe.syncHitbox(curCfg, force = true)
                        requestImmediateVsync()
                    }
                    true
                }
                MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
                    if (pe.sim.dragging) {
                        pe.sim.dragging = false
                        pe.sim.wobbleVel += 95f
                        PatiStore.savePropSpot(this, kind, pe.sim.x / screenW, pe.sim.y / screenH)
                        pe.syncHitbox(curCfg, force = true)
                    } else {
                        pe.sim.wobbleVel += 120f
                        if (kind == PropKind.YARN_BALL) {
                            pe.sim.vx = (if (Random.nextBoolean()) 1f else -1f) * 260f * d
                            pe.sim.vy = -240f * d
                        }
                    }
                    requestImmediateVsync()
                    true
                }
                else -> false
            }
        }

        try {
            activeWm?.addView(pe.hitView, pe.hitLp)
            props[kind] = pe
            pe.syncHitbox(cfg, force = true)
        } catch (_: Throwable) {}
    }

    private fun defaultPropPos(kind: PropKind): Pair<Float, Float> {
        val fyFrac = (floorY() / screenH).coerceIn(0.65f, 0.94f)
        return when (kind) {
            PropKind.CACTUS -> 0.10f to fyFrac
            PropKind.COFFEE_CUP -> 0.21f to fyFrac
            PropKind.YARN_BALL -> 0.42f to fyFrac
            PropKind.FOOD_BOWL -> 0.63f to fyFrac
            PropKind.MONSTERA_PLANT -> 0.88f to fyFrac
            PropKind.DESK_LAMP -> 0.92f to fyFrac
        }
    }

    private fun arrangePropsDefault() {
        val cfg = PatiStore.config.value
        val enabled = props.keys.toList()
        if (enabled.isEmpty()) return
        val fy = floorY()
        val span = screenW * 0.78f
        val start = screenW * 0.11f
        enabled.forEachIndexed { i, kind ->
            val frac = if (enabled.size == 1) 0.5f else i.toFloat() / (enabled.size - 1)
            props[kind]?.let { pe ->
                pe.sim.x = start + span * frac
                pe.sim.y = fy
                pe.sim.vx = 0f; pe.sim.vy = 0f
                pe.sim.wobbleVel = 110f
                pe.syncHitbox(cfg, force = true)
            }
        }
    }

    private fun triggerPet(cat: CatEntity) {
        if (cat.pose == CatPose.GRABBED) return
        cat.petCount++
        cat.petDecay = 5.5f
        cat.squashX = 1.14f; cat.squashY = 0.88f
        cat.spawnParticles(0, 4)
        val shouldPurr = (cat.petCount % 2 == 0)
        if (cat.petCount >= 4) {
            cat.petCount = 0
            cat.pendingNap = true
            cat.pose = CatPose.STRETCH
            cat.stateTimer = 1.4f
        } else {
            cat.pose = CatPose.PETTED
            cat.stateTimer = 2.0f
        }
        val cfg = PatiStore.config.value
        if (cfg.soundEnabled) {
            if (shouldPurr) CatVoiceEngine.playPurr(cfg.soundPack, cfg.soundVolumePct, true)
            else CatVoiceEngine.playMeow(cfg.soundPack, cfg.soundVolumePct, 0.96f + Random.nextFloat() * 0.14f, true)
        }
        requestImmediateVsync()
    }

    private fun stepCat(cat: CatEntity, cfg: PatiConfig, dt: Float) {
        val d = resources.displayMetrics.density
        val spdMul = cfg.speedMultiplier()
        cat.animTime += dt

        val relax = 1f - exp(-dt * 12f)
        cat.squashX += (1f - cat.squashX) * relax
        cat.squashY += (1f - cat.squashY) * relax

        // Gently relax grab tilt back toward vertical when hand pauses
        if (cat.dragging) {
            cat.grabTilt *= exp(-dt * 7f)
        } else {
            cat.grabTilt += (0f - cat.grabTilt) * relax
        }

        cat.blinkTimer -= dt
        if (cat.blinkTimer <= 0f) {
            cat.blinkVal = 1f
            cat.blinkTimer = 2.6f + Random.nextFloat() * 3.4f
        } else {
            cat.blinkVal = max(0f, cat.blinkVal - dt * 6f)
        }

        if (cat.petDecay > 0f) {
            cat.petDecay -= dt
            if (cat.petDecay <= 0f) cat.petCount = 0
        }
        if (cat.propBumpCooldown > 0f) cat.propBumpCooldown -= dt

        val cozyTarget = if (cfg.enableCozySpots && !cat.onCushion && cat.grounded &&
            cat.pose in listOf(CatPose.SLEEP, CatPose.LOAF, CatPose.SIT, CatPose.IDLE, CatPose.PETTED)
        ) 1f else 0f
        cat.spotAlpha += (cozyTarget - cat.spotAlpha) * min(1f, dt * 3.2f)

        val pit = cat.particles.iterator()
        while (pit.hasNext()) {
            val p = pit.next()
            p.age += dt; p.x += p.vx * dt; p.y += p.vy * dt
            if (p.age >= p.maxAge) pit.remove()
        }

        val pawIt = cat.worldPawTrail.iterator()
        while (pawIt.hasNext()) {
            val pr = pawIt.next()
            pr.alpha -= dt * 0.40f
            if (pr.alpha <= 0.02f) pawIt.remove()
        }

        if (cat.pose == CatPose.SLEEP) {
            cat.particleAccum += dt
            if (cat.particleAccum >= 1.5f) {
                cat.particleAccum = 0f
                cat.spawnParticles(1, 1)
            }
        }

        if (cat.idx == 0 && cfg.soundEnabled && cfg.ambientSound) {
            ambientTimer -= dt
            if (ambientTimer <= 0f) {
                ambientTimer = randomAmbientInterval(cfg)
                val speaker = cats.randomOrNull() ?: cat
                if (speaker.pose != CatPose.GRABBED) {
                    CatVoiceEngine.playAmbient(
                        cfg.soundPack, cfg.soundVolumePct,
                        speaker.pose == CatPose.SLEEP || speaker.pose == CatPose.LOAF
                    )
                }
            }
        }

        val fy = floorY()
        if (!cat.grounded && cat.pose != CatPose.GRABBED) {
            cat.vy += 1200f * d * dt
            cat.x = (cat.x + cat.vx * dt).coerceIn(50f, screenW - 50f)
            cat.y += cat.vy * dt
            if (cat.y >= fy) {
                cat.y = fy; cat.vx = 0f; cat.vy = 0f; cat.grounded = true
                cat.squashX = 1.18f; cat.squashY = 0.84f
                cat.pose = CatPose.SIT; cat.stateTimer = 2.4f
                cat.spawnParticles(2, 3)
                cat.syncHitbox(cfg, force = true)
            }
            return
        }

        if (cat.pose == CatPose.GRABBED) return

        cat.stateTimer -= dt
        val moving = cat.pose == CatPose.WALK || cat.pose == CatPose.CHASE
        if (moving) {
            val baseSpd = when {
                cat.pose == CatPose.CHASE -> 108f
                cat.onCushion -> 26f
                else -> 64f
            }
            val moveDx = cat.facing * baseSpd * d * spdMul * dt
            cat.x += moveDx
            cat.animPhase += dt * (if (cat.pose == CatPose.CHASE) 14f else if (cat.onCushion) 7f else 11f) * spdMul

            // World-space paw prints stay rock-solid glued to the screen floor!
            if (!cat.onCushion) {
                cat.pawAccum += abs(moveDx)
                if (cat.pawAccum > 26f * d) {
                    cat.pawAccum = 0f
                    if (cat.worldPawTrail.size > 6) cat.worldPawTrail.removeAt(0)
                    cat.worldPawTrail.add(CatPawPrint(cat.x - cat.facing * 12f * d, cat.y - 2f * d, 0.85f))
                }
            }

            if (cat.onCushion) {
                val minCx = max(64f, screenW * 0.08f)
                val maxCx = min(screenW - 64f, screenW * 0.92f)
                if (cat.x <= minCx) { cat.x = minCx; cat.facing = 1 }
                if (cat.x >= maxCx) { cat.x = maxCx; cat.facing = -1 }
            } else {
                val minX = 64f
                val maxX = screenW - 64f
                if (cat.x <= minX) { cat.x = minX; cat.facing = 1 }
                if (cat.x >= maxX) { cat.x = maxX; cat.facing = -1 }
                interactWithNearbyProps(cat, d)
            }
        }

        if (cfg.behaviorMode == BehaviorMode.TOUCH_FOLLOW && cat.pose == CatPose.WALK && !cat.onCushion) {
            val dx = lastTouchX - cat.x
            if (abs(dx) > 54f * d) cat.facing = if (dx > 0f) 1 else -1
        }

        if (cat.stateTimer <= 0f) {
            if (cat.pose == CatPose.STRETCH && cat.pendingNap) {
                cat.pendingNap = false
                cat.pose = CatPose.SLEEP
                cat.stateTimer = (16f + Random.nextFloat() * 14f) * cfg.durationMultiplier()
                return
            }
            val dec = CatSimLogic.chooseNextPose(
                currentX = cat.x,
                currentFacing = cat.facing,
                screenW = screenW.toFloat(),
                cfg = cfg,
                roll01 = Random.nextFloat(),
                dur01 = Random.nextFloat(),
                dir01 = Random.nextFloat()
            )
            cat.pose = dec.pose
            cat.stateTimer = dec.durationSec
            cat.facing = dec.facing
        }
    }

    private fun interactWithNearbyProps(cat: CatEntity, d: Float) {
        if (cat.propBumpCooldown > 0f) return
        for (pe in props.values) {
            val dx = pe.sim.x - cat.x
            val dy = abs(pe.sim.y - cat.y)
            if (dy > 48f * d || abs(dx) > 42f * d) continue
            when (pe.sim.kind) {
                PropKind.YARN_BALL -> {
                    pe.sim.vx = cat.facing * (185f + Random.nextFloat() * 90f) * d
                    pe.sim.vy = -120f * d
                    cat.spawnParticles(3, 2)
                    cat.propBumpCooldown = 1.6f
                }
                PropKind.FOOD_BOWL -> {
                    if (Random.nextFloat() < 0.35f) {
                        cat.pose = CatPose.NIBBLE
                        cat.stateTimer = 3.2f
                        cat.facing = if (dx >= 0f) 1 else -1
                        cat.propBumpCooldown = 12f
                    }
                }
                else -> {
                    pe.sim.wobbleVel += cat.facing * 85f
                    cat.propBumpCooldown = 2.8f
                }
            }
        }
    }

    private fun stepPairPlay(dt: Float) {
        pairPlayCooldown -= dt
        if (pairPlayCooldown > 0f) return
        val d = resources.displayMetrics.density
        for (i in 0 until cats.size) {
            for (j in i + 1 until cats.size) {
                val a = cats[i]; val b = cats[j]
                if (!a.grounded || !b.grounded || a.onCushion || b.onCushion) continue
                if (a.pose == CatPose.SLEEP || b.pose == CatPose.SLEEP || a.pose == CatPose.GRABBED || b.pose == CatPose.GRABBED) continue
                if (abs(a.x - b.x) < 76f * d) {
                    a.facing = if (b.x > a.x) -1 else 1
                    b.facing = -a.facing
                    a.pose = CatPose.CHASE; a.stateTimer = 2.6f
                    b.pose = CatPose.CHASE; b.stateTimer = 2.6f
                    a.spawnParticles(3, 3)
                    b.spawnParticles(0, 2)
                    pairPlayCooldown = 14f + Random.nextFloat() * 12f
                    return
                }
            }
        }
    }

    private fun stepSeason(season: SeasonTheme, intensity: Int, dt: Float) {
        val d = resources.displayMetrics.density
        val target = CatSimLogic.seasonParticleTarget(intensity)
        while (seasonParticles.size < target) {
            val isSummer = season == SeasonTheme.SUMMER
            seasonParticles.add(
                SeasonFlake(
                    x = Random.nextFloat() * screenW,
                    y = if (isSummer) screenH * (0.45f + Random.nextFloat() * 0.50f) else -Random.nextFloat() * screenH * 0.6f,
                    vx = (Random.nextFloat() - 0.5f) * (if (isSummer) 18f else 28f) * d,
                    vy = (if (isSummer) -6f - Random.nextFloat() * 10f else 24f + Random.nextFloat() * 26f) * d,
                    size = (if (season == SeasonTheme.AUTUMN) 6.5f + Random.nextFloat() * 4.5f else 4.0f + Random.nextFloat() * 3.8f) * d,
                    spin = Random.nextFloat() * 360f,
                    spinVel = (Random.nextFloat() - 0.5f) * 85f,
                    phase = Random.nextFloat() * (PI.toFloat() * 2f),
                    variant = Random.nextInt(4),
                    alpha = 0.55f + Random.nextFloat() * 0.35f
                )
            )
        }
        while (seasonParticles.size > target) seasonParticles.removeAt(seasonParticles.lastIndex)

        for (fl in seasonParticles) {
            fl.phase += dt * 1.4f
            fl.x += (fl.vx + sin(fl.phase) * 18f * d) * dt
            fl.y += fl.vy * dt
            fl.spin += fl.spinVel * dt
            if (season == SeasonTheme.SUMMER) {
                fl.alpha = 0.25f + 0.65f * abs(sin(seasonTime * 1.8f + fl.phase))
                if (fl.y < screenH * 0.15f) fl.y = screenH * 0.96f
            } else if (fl.y > screenH + 20f * d) {
                fl.y = -18f * d
                fl.x = Random.nextFloat() * screenW
            }
            if (fl.x < -20f * d) fl.x = screenW + 18f * d
            if (fl.x > screenW + 20f * d) fl.x = -18f * d
        }
    }

    private fun randomAmbientInterval(cfg: PatiConfig): Float {
        val (lo, hi) = cfg.ambientRangeSec()
        return lo + Random.nextFloat() * max(1f, hi - lo)
    }

    private fun createChannel() {
        val nm = getSystemService(NOTIFICATION_SERVICE) as NotificationManager
        nm.createNotificationChannel(
            NotificationChannel(CH_ID, "PatiDesk Kedi", NotificationManager.IMPORTANCE_LOW).apply {
                description = "Ekran üzerinde yürüyen kedi katmanı"
                setShowBadge(false)
            }
        )
    }

    private fun buildNotification(): Notification {
        val openPi = PendingIntent.getActivity(
            this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE
        )
        val stopPi = PendingIntent.getService(
            this, 1, Intent(this, CatOverlayService::class.java).apply { action = ACTION_STOP }, PendingIntent.FLAG_IMMUTABLE
        )
        val yarnPi = PendingIntent.getService(
            this, 2, Intent(this, CatOverlayService::class.java).apply { action = ACTION_YARN }, PendingIntent.FLAG_IMMUTABLE
        )
        return Notification.Builder(this, CH_ID)
            .setSmallIcon(R.drawable.ic_stat_cat)
            .setContentTitle("PatiDesk aktif")
            .setContentText(
                if (usingA11yLayer) "Kediler ekran üzerinde · Tam Net (%100)"
                else "Kediler ekran üzerinde · Pürüzsüz VSync"
            )
            .setContentIntent(openPi)
            .addAction(Notification.Action.Builder(null, "Yumak At", yarnPi).build())
            .addAction(Notification.Action.Builder(null, "Durdur", stopPi).build())
            .setOngoing(true)
            .build()
    }

    override fun onDestroy() {
        running = false
        PatiStore.setOverlayRunning(false)
        PatiStore.setDiag(OverlayDiag())
        cancelLoops()
        try { unregisterReceiver(screenReceiver) } catch (_: Throwable) {}
        cats.forEach { c ->
            c.pendingTapRunnable?.let { handler.removeCallbacks(it) }
            safeRemove(activeWm, c.hitView)
        }
        cats.clear()
        props.values.forEach { pe ->
            safeRemove(activeWm, pe.hitView)
        }
        props.clear()
        safeRemove(activeWm, sceneView)
        sceneView = null
        sceneLp = null
        activeWm = null
        super.onDestroy()
    }

    override fun onBind(intent: Intent?): IBinder? = null

    /**
     * Single hardware-accelerated Canvas drawing ALL seasonal particles, props,
     * world-space paw trails, and cats in ONE sub-pixel VSync pass — zero jitter!
     */
    private inner class SceneOverlayView(ctx: Context) : View(ctx) {
        override fun onDraw(canvas: Canvas) {
            val cfg = PatiStore.config.value
            val ox = sceneLoc[0].toFloat()
            val oy = sceneLoc[1].toFloat()
            canvas.save()
            canvas.translate(-ox, -oy)

            // 1) Seasonal backdrop drift
            val season = resolvedSeason(cfg)
            if (season != SeasonTheme.OFF) {
                for (fl in seasonParticles) {
                    CatCanvasRenderer.drawSeasonParticle(
                        canvas, fl.x, fl.y, fl.size, season, fl.variant, fl.spin, fl.alpha
                    )
                }
            }

            // 2) Shaded desktop props (rendered beneath cats in single-layer mode only)
            if (!cfg.opaqueBubbleMode) {
                for (pe in props.values) {
                    CatCanvasRenderer.drawProp(
                        canvas, pe.sim.kind, pe.sim.x, pe.sim.y,
                        pe.scalePx(), seasonTime + pe.sim.kind.ordinal, pe.sim.wobbleDeg, pe.sim.spinRad
                    )
                }

                // 3) World-space paw prints glued solidly to screen floor
                for (cat in cats) {
                    if (cat.worldPawTrail.isNotEmpty()) {
                        CatCanvasRenderer.drawWorldPawTrail(canvas, cat.worldPawTrail, cat.scalePx(cfg))
                    }
                }

                // 4) Plush VSync cats (sub-pixel coordinates, zero IPC tearing!)
                for (cat in cats) {
                    val profile = cfg.cats.getOrElse(cat.idx) { cfg.activeCat }
                    CatCanvasRenderer.drawCat(
                        canvas,
                        cat.x,
                        cat.y,
                        CatDrawState(
                            breed = profile.breed,
                            accessory = profile.accessory,
                            pose = cat.pose,
                            facing = cat.facing,
                            time = cat.animTime,
                            animPhase = cat.animPhase,
                            blink = cat.blinkVal,
                            squashX = cat.squashX,
                            squashY = cat.squashY,
                            grabTiltDeg = cat.grabTilt,
                            scale = cat.scalePx(cfg),
                            isGrounded = cat.grounded,
                            showCushion = cat.onCushion && cfg.showCushion,
                            spotAlpha = cat.spotAlpha,
                            spotThemeIdx = cat.idx,
                            showDreamBubble = cfg.enableCozySpots,
                            showShadow = cfg.showShadow,
                            showName = cfg.showName,
                            name = profile.name,
                            particles = cat.particles
                        )
                    )
                }
            }

            canvas.restore()
        }
    }

    /** Direct per-cat window with NO FLAG_NOT_TOUCHABLE — bypasses One UI 0.80 overlay cap. */
    private inner class CatWindowView(ctx: Context, private val cat: CatEntity) : View(ctx) {
        override fun onDraw(canvas: Canvas) {
            val cfg = PatiStore.config.value
            if (!cfg.opaqueBubbleMode) return
            val profile = cfg.cats.getOrElse(cat.idx) { cfg.activeCat }
            CatCanvasRenderer.drawCat(
                canvas,
                width * 0.5f,
                height * 0.80f,
                CatDrawState(
                    breed = profile.breed,
                    accessory = profile.accessory,
                    pose = cat.pose,
                    facing = cat.facing,
                    time = cat.animTime,
                    animPhase = cat.animPhase,
                    blink = cat.blinkVal,
                    squashX = cat.squashX,
                    squashY = cat.squashY,
                    grabTiltDeg = cat.grabTilt,
                    scale = cat.scalePx(cfg),
                    isGrounded = cat.grounded,
                    showCushion = cat.onCushion && cfg.showCushion,
                    spotAlpha = cat.spotAlpha,
                    spotThemeIdx = cat.idx,
                    showDreamBubble = cfg.enableCozySpots,
                    showShadow = cfg.showShadow,
                    showName = cfg.showName,
                    name = profile.name,
                    particles = cat.particles
                )
            )
        }
    }

    /** Direct per-prop window with NO FLAG_NOT_TOUCHABLE — bypasses One UI 0.80 overlay cap. */
    private inner class PropWindowView(ctx: Context, private val pe: PropEntity) : View(ctx) {
        override fun onDraw(canvas: Canvas) {
            val cfg = PatiStore.config.value
            if (!cfg.opaqueBubbleMode) return
            CatCanvasRenderer.drawProp(
                canvas,
                pe.sim.kind,
                width * 0.5f,
                height * 0.86f,
                pe.scalePx(),
                seasonTime + pe.sim.kind.ordinal,
                pe.sim.wobbleDeg,
                pe.sim.spinRad
            )
        }
    }
}
