package com.patidesk.app

import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min

data class PoseDecision(
    val pose: CatPose,
    val durationSec: Float,
    val facing: Int
)

data class PropSimState(
    val kind: PropKind,
    var x: Float,
    var y: Float,
    var vx: Float = 0f,
    var vy: Float = 0f,
    var wobbleDeg: Float = 0f,
    var wobbleVel: Float = 0f,
    var spinRad: Float = 0f,
    var dragging: Boolean = false
)

/**
 * Pure Kotlin simulation & battery-scheduling logic shared by CatOverlayService
 * and JVM unit tests (CatSimUnitTest). Zero Android runtime dependencies.
 */
object CatSimLogic {

    fun resolveSeason(theme: SeasonTheme, monthOneBased: Int): SeasonTheme {
        if (theme != SeasonTheme.AUTO) return theme
        return when (monthOneBased) {
            3, 4, 5 -> SeasonTheme.SPRING
            6, 7, 8 -> SeasonTheme.SUMMER
            9, 10, 11 -> SeasonTheme.AUTUMN
            else -> SeasonTheme.WINTER
        }
    }

    fun seasonParticleTarget(intensity: Int): Int = when (intensity.coerceIn(0, 2)) {
        0 -> 9
        2 -> 28
        else -> 18
    }

    fun chooseNextPose(
        currentX: Float,
        currentFacing: Int,
        screenW: Float,
        cfg: PatiConfig,
        roll01: Float,
        dur01: Float,
        dir01: Float
    ): PoseDecision {
        val dm = cfg.durationMultiplier()
        val f = if (currentFacing >= 0) 1 else -1

        if (cfg.behaviorMode == BehaviorMode.COZY_SLEEP) {
            return if (roll01 < 0.72f) {
                PoseDecision(CatPose.SLEEP, (18f + dur01 * 18f) * dm, f)
            } else {
                PoseDecision(CatPose.LOAF, (12f + dur01 * 12f) * dm, f)
            }
        }

        val restFrac = cfg.restRatioPct.coerceIn(0, 100) / 100f
        val sleepP = restFrac * 0.54f
        val loafP = restFrac * 0.46f
        val activeF = 1f - restFrac
        val walkP = activeF * 0.62f
        val sitP = activeF * 0.26f

        return when {
            roll01 < sleepP -> PoseDecision(CatPose.SLEEP, (14f + dur01 * 14f) * dm, f)
            roll01 < sleepP + loafP -> PoseDecision(CatPose.LOAF, (10f + dur01 * 10f) * dm, f)
            roll01 < sleepP + loafP + walkP -> {
                val inMid = screenW > 1f && currentX > screenW * 0.26f && currentX < screenW * 0.74f
                val edgeProb = cfg.edgePreferencePct.coerceIn(0, 100) / 100f
                val nextFacing = if (inMid && dir01 < edgeProb) {
                    if (currentX < screenW * 0.5f) -1 else 1
                } else if (dir01 > 0.55f) -f else f
                PoseDecision(CatPose.WALK, (4f + dur01 * 5f) * dm, nextFacing)
            }
            roll01 < sleepP + loafP + walkP + sitP -> PoseDecision(CatPose.SIT, (4f + dur01 * 5f) * dm, f)
            else -> PoseDecision(CatPose.STRETCH, 1.8f, f)
        }
    }

    /**
     * Advances decorative prop wobble, spin, wall bounce, and optional gravity.
     * Returns true if the prop visually moved or animated significantly this tick.
     */
    fun stepPropPhysics(
        p: PropSimState,
        dt: Float,
        floorY: Float,
        minX: Float,
        maxX: Float,
        gravityOn: Boolean,
        density: Float
    ): Boolean {
        val d = max(0.75f, density)
        if (p.dragging) return true

        val prevX = p.x
        val prevY = p.y
        val prevW = p.wobbleDeg
        val prevSpin = p.spinRad

        // Damped spring wobble (cactus/coffee/lamp react softly when bumped!)
        if (abs(p.wobbleDeg) > 0.05f || abs(p.wobbleVel) > 0.05f) {
            val spring = -110f * p.wobbleDeg - 7.5f * p.wobbleVel
            p.wobbleVel += spring * dt
            p.wobbleDeg += p.wobbleVel * dt
            if (abs(p.wobbleDeg) < 0.08f && abs(p.wobbleVel) < 0.25f) {
                p.wobbleDeg = 0f
                p.wobbleVel = 0f
            }
        }

        val isYarn = p.kind == PropKind.YARN_BALL
        val moving = abs(p.vx) > 2f || abs(p.vy) > 2f
        val airborne = p.y < floorY - 0.01f

        if (isYarn && (moving || airborne)) {
            p.vy += 980f * d * dt
            p.x += p.vx * dt
            p.y += p.vy * dt
            p.spinRad += (p.vx / (14f * d)) * dt
            if (p.x < minX) { p.x = minX; p.vx = abs(p.vx) * 0.72f }
            if (p.x > maxX) { p.x = maxX; p.vx = -abs(p.vx) * 0.72f }
            if (p.y >= floorY) {
                p.y = floorY
                if (abs(p.vy) > 95f * d) {
                    p.vy = -abs(p.vy) * 0.56f
                    p.vx *= 0.88f
                } else {
                    p.vy = 0f
                    p.vx *= max(0f, 1f - dt * 1.9f)
                    if (abs(p.vx) < 6f * d) p.vx = 0f
                }
            }
        } else if (gravityOn && airborne) {
            p.vy += 1100f * d * dt
            p.x = (p.x + p.vx * dt).coerceIn(minX, maxX)
            p.y += p.vy * dt
            if (p.y >= floorY) {
                p.y = floorY
                p.vy = 0f
                p.vx = 0f
                p.wobbleVel += 65f
            }
        } else {
            p.x = p.x.coerceIn(minX, maxX)
            p.y = min(p.y, floorY)
        }

        return abs(p.x - prevX) > 0.2f || abs(p.y - prevY) > 0.2f ||
            abs(p.wobbleDeg - prevW) > 0.1f || abs(p.spinRad - prevSpin) > 0.01f
    }

    /**
     * Battery-aware frame cadence selector:
     * - 0L: screen off (complete pause, 0% CPU)
     * - 16L (~60 FPS): walking, chasing, jumping, dragging, particles, bouncing props
     * - 48L (~21 FPS): gentle coffee steam / monstera sway / seasonal flakes only
     * - 95L (~10.5 FPS): peaceful resting cat(s)
     */
    fun computeFrameDelayMs(
        screenOn: Boolean,
        anyCatBusy: Boolean,
        anyPropActive: Boolean,
        seasonActive: Boolean,
        batterySaverFps: Boolean
    ): Long {
        if (!screenOn) return 0L
        if (anyCatBusy || anyPropActive) return 16L
        if (seasonActive) return if (batterySaverFps) 48L else 33L
        return if (batterySaverFps) 95L else 33L
    }
}
