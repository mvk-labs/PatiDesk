package com.patidesk.app

import android.graphics.Canvas
import android.graphics.Color
import android.graphics.LinearGradient
import android.graphics.Matrix
import android.graphics.Paint
import android.graphics.Path
import android.graphics.PointF
import android.graphics.RadialGradient
import android.graphics.RectF
import android.graphics.Shader
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt
import kotlin.math.sin
import kotlin.math.sqrt

data class CatParticle(
    val kind: Int, // 0=heart, 1=zzz, 2=dust, 3=sparkle, 4=exclamation
    var x: Float,
    var y: Float,
    var vx: Float,
    var vy: Float,
    var age: Float = 0f,
    val maxAge: Float = 1.2f,
    val size: Float = 6f
)

data class CatPawPrint(var dx: Float, val dy: Float, var alpha: Float)

data class CatDrawState(
    val breed: CatBreed,
    val accessory: CatAccessory,
    val pose: CatPose,
    val facing: Int = 1,
    val time: Float = 0f,
    val animPhase: Float = 0f,
    val blink: Float = 0f,
    val lookX: Float = 0f,
    val lookY: Float = 0f,
    val squashX: Float = 1f,
    val squashY: Float = 1f,
    val grabTiltDeg: Float = 0f,
    val scale: Float = 1f,
    val isGrounded: Boolean = true,
    val showCushion: Boolean = false,
    val spotAlpha: Float = 0f,
    val spotThemeIdx: Int = 0,
    val showDreamBubble: Boolean = true,
    val showShadow: Boolean = true,
    val showName: Boolean = false,
    val name: String = "Tarçın",
    val pawTrail: List<CatPawPrint> = emptyList(),
    val particles: List<CatParticle> = emptyList()
)

/**
 * Faithful 1-to-1 Kotlin/Android Canvas port of Windows PatiDesk CatRenderer.cs:
 * Soft, lineless, plush storybook semi-realistic kitten renderer using continuous
 * cardinal-spline & cubic-Bezier silhouettes, 3-stop volumetric fur gradients,
 * clipped watercolor markings, blended limb transitions, glossy 3-stop jewel eyes,
 * curved translucent whiskers, cozy spot vignettes, plush quilted cushion, and
 * all 6 shaded decorative props + seasonal particles.
 */
object CatCanvasRenderer {
    private val fillP = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.FILL }
    private val strokeP = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.STROKE
        strokeCap = Paint.Cap.ROUND
        strokeJoin = Paint.Join.ROUND
    }
    private val textP = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        isFakeBoldText = true
    }
    private val gradMatrix = Matrix()
    private val tmpRect = RectF()
    private val tmpBounds = RectF()

    private data class BreedPalette(
        val furLight: Int,
        val furMid: Int,
        val furDeep: Int,
        val furRim: Int,
        val belly: Int,
        val stripe: Int,
        val patchDark: Int,
        val earInner: Int,
        val earFluff: Int,
        val nose: Int,
        val eyeTop: Int,
        val eyeMid: Int,
        val eyeBottom: Int,
        val whisker: Int,
        val hasTabbyStripes: Boolean,
        val hasTuxedoBib: Boolean,
        val isCalico: Boolean,
        val isSiamese: Boolean
    )

    private fun argb(a: Int, r: Int, g: Int, b: Int): Int = Color.argb(a.coerceIn(0, 255), r.coerceIn(0, 255), g.coerceIn(0, 255), b.coerceIn(0, 255))
    private fun rgb(r: Int, g: Int, b: Int): Int = Color.argb(255, r, g, b)
    private fun withAlpha(c: Int, a: Int): Int = Color.argb(a.coerceIn(0, 255), Color.red(c), Color.green(c), Color.blue(c))

    private fun brightness(c: Int): Float {
        val r = Color.red(c) / 255f
        val g = Color.green(c) / 255f
        val b = Color.blue(c) / 255f
        return (max(r, max(g, b)) + min(r, min(g, b))) * 0.5f
    }

    private fun lerp(a: Float, b: Float, t: Float): Float = a + (b - a) * t

    private fun lerpColor(a: Int, b: Int, t: Float): Int {
        val k = t.coerceIn(0f, 1f)
        return Color.argb(
            (Color.alpha(a) + (Color.alpha(b) - Color.alpha(a)) * k).roundToInt().coerceIn(0, 255),
            (Color.red(a) + (Color.red(b) - Color.red(a)) * k).roundToInt().coerceIn(0, 255),
            (Color.green(a) + (Color.green(b) - Color.green(a)) * k).roundToInt().coerceIn(0, 255),
            (Color.blue(a) + (Color.blue(b) - Color.blue(a)) * k).roundToInt().coerceIn(0, 255)
        )
    }

    private fun paletteOf(breed: CatBreed): BreedPalette = when (breed) {
        CatBreed.TUXEDO -> BreedPalette(
            rgb(88, 92, 108), rgb(46, 48, 60), rgb(24, 26, 36), rgb(16, 17, 24),
            rgb(252, 250, 248), rgb(30, 32, 42), rgb(20, 22, 30),
            rgb(242, 176, 188), rgb(246, 242, 244), rgb(240, 142, 158),
            rgb(42, 114, 58), rgb(98, 194, 86), rgb(196, 244, 134),
            argb(205, 242, 242, 248),
            hasTabbyStripes = false, hasTuxedoBib = true, isCalico = false, isSiamese = false
        )
        CatBreed.VOID_BLACK -> BreedPalette(
            rgb(92, 92, 118), rgb(44, 44, 62), rgb(22, 22, 34), rgb(14, 14, 22),
            rgb(62, 62, 82), rgb(28, 28, 42), rgb(20, 20, 30),
            rgb(156, 108, 132), rgb(98, 96, 122), rgb(116, 90, 106),
            rgb(164, 98, 12), rgb(236, 178, 36), rgb(255, 238, 126),
            argb(170, 208, 212, 232),
            hasTabbyStripes = false, hasTuxedoBib = false, isCalico = false, isSiamese = false
        )
        CatBreed.SNOW_WHITE -> BreedPalette(
            rgb(255, 255, 253), rgb(242, 239, 244), rgb(206, 204, 218), rgb(164, 160, 180),
            rgb(255, 255, 255), rgb(218, 216, 228), rgb(214, 210, 224),
            rgb(248, 182, 196), rgb(255, 252, 253), rgb(246, 148, 168),
            rgb(30, 96, 178), rgb(78, 166, 242), rgb(172, 228, 255),
            argb(165, 162, 158, 178),
            hasTabbyStripes = false, hasTuxedoBib = false, isCalico = false, isSiamese = false
        )
        CatBreed.CALICO -> BreedPalette(
            rgb(255, 251, 242), rgb(244, 232, 214), rgb(208, 192, 170), rgb(136, 114, 94),
            rgb(255, 253, 248), rgb(232, 128, 56), rgb(74, 54, 46),
            rgb(246, 182, 190), rgb(255, 249, 240), rgb(242, 142, 152),
            rgb(104, 80, 20), rgb(176, 156, 48), rgb(238, 222, 112),
            argb(170, 164, 150, 138),
            hasTabbyStripes = false, hasTuxedoBib = false, isCalico = true, isSiamese = false
        )
        CatBreed.SILVER_TABBY -> BreedPalette(
            rgb(222, 226, 234), rgb(168, 174, 188), rgb(112, 118, 134), rgb(74, 80, 96),
            rgb(248, 248, 252), rgb(76, 82, 98), rgb(62, 68, 82),
            rgb(238, 178, 190), rgb(248, 248, 252), rgb(228, 142, 158),
            rgb(36, 108, 66), rgb(92, 186, 114), rgb(182, 242, 166),
            argb(195, 244, 246, 252),
            hasTabbyStripes = true, hasTuxedoBib = false, isCalico = false, isSiamese = false
        )
        CatBreed.SIAMESE -> BreedPalette(
            rgb(254, 246, 230), rgb(234, 216, 186), rgb(190, 168, 136), rgb(112, 86, 68),
            rgb(255, 249, 238), rgb(94, 68, 54), rgb(76, 54, 44),
            rgb(152, 116, 106), rgb(224, 208, 188), rgb(114, 82, 72),
            rgb(22, 78, 174), rgb(72, 156, 244), rgb(168, 224, 255),
            argb(185, 242, 232, 218),
            hasTabbyStripes = false, hasTuxedoBib = false, isCalico = false, isSiamese = true
        )
        CatBreed.ORANGE_TABBY -> BreedPalette(
            rgb(255, 206, 136), rgb(238, 148, 68), rgb(190, 98, 36), rgb(128, 64, 26),
            rgb(255, 249, 236), rgb(174, 76, 22), rgb(156, 66, 20),
            rgb(248, 178, 176), rgb(255, 245, 228), rgb(242, 128, 134),
            rgb(46, 114, 38), rgb(118, 198, 68), rgb(214, 244, 126),
            argb(205, 255, 249, 238),
            hasTabbyStripes = true, hasTuxedoBib = false, isCalico = false, isSiamese = false
        )
    }

    private data class SpotColors(val light: Int, val mid: Int, val deep: Int, val ribbon: Int)

    private fun spotPalette(idx: Int): SpotColors = when (idx % 3) {
        1 -> SpotColors(rgb(204, 240, 228), rgb(146, 208, 192), rgb(92, 152, 138), rgb(118, 214, 188)) // sky-mint
        2 -> SpotColors(rgb(228, 214, 250), rgb(178, 152, 228), rgb(124, 98, 174), rgb(196, 168, 252)) // lavender-cream
        else -> SpotColors(rgb(255, 226, 212), rgb(242, 176, 156), rgb(192, 120, 102), rgb(255, 162, 152)) // rose-peach
    }

    fun drawCat(c: Canvas, anchorX: Float, anchorY: Float, inp: CatDrawState) {
        fillP.shader = null
        fillP.color = Color.WHITE
        val p = paletteOf(inp.breed)
        val s = inp.scale

        if (inp.pawTrail.isNotEmpty()) {
            drawPawTrail(c, anchorX, anchorY, s, inp.pawTrail)
        }

        // Plush quilted pastel cloud cushion when pinned on open space
        if (inp.showCushion && inp.isGrounded && inp.pose != CatPose.GRABBED) {
            drawMiniFloatingShelf(c, anchorX, anchorY, s, inp.spotThemeIdx)
        }

        // Cozy little spot vignette (skip duplicate cushion when showCushion is already active!)
        if (!inp.showCushion && inp.spotAlpha > 0.02f && inp.isGrounded &&
            inp.pose in listOf(CatPose.SLEEP, CatPose.LOAF, CatPose.SIT, CatPose.IDLE, CatPose.PETTED)
        ) {
            drawCozySpotUnderlay(c, anchorX, anchorY, s, inp)
        }

        // Soft feathered ground contact shadow
        if (inp.showShadow && inp.isGrounded && inp.pose != CatPose.GRABBED) {
            val shW = (if (inp.pose == CatPose.LOAF || inp.pose == CatPose.SLEEP) 66f else 50f) * s
            val shH = 10f * s
            drawSoftEllipse(c, anchorX, anchorY - 0.8f * s, shW * 0.5f, shH * 0.5f, argb(74, 16, 14, 22))
        }

        c.save()
        c.translate(anchorX, anchorY)
        if (inp.pose == CatPose.GRABBED) c.rotate(inp.grabTiltDeg)
        c.scale(inp.facing * inp.squashX, inp.squashY)

        when (inp.pose) {
            CatPose.SLEEP -> drawSleepPose(c, s, p, inp)
            CatPose.LOAF -> drawLoafPose(c, s, p, inp)
            CatPose.SIT, CatPose.PETTED -> drawSitPose(c, s, p, inp)
            CatPose.STRETCH -> drawStretchPose(c, s, p, inp)
            CatPose.GRABBED -> drawGrabbedPose(c, s, p, inp)
            CatPose.CLIMB -> drawClimbPose(c, s, p, inp)
            else -> drawStandingPose(c, s, p, inp)
        }

        c.restore()

        if (inp.showDreamBubble && inp.pose == CatPose.SLEEP && (inp.spotAlpha > 0.25f || inp.showCushion)) {
            drawDreamBubble(c, anchorX, anchorY, s, inp.facing, inp.time, max(inp.spotAlpha, 0.88f), inp.spotThemeIdx)
        }

        if (inp.particles.isNotEmpty()) {
            drawParticles(c, anchorX, anchorY, s, inp.particles)
        }

        if (inp.showName && inp.name.isNotBlank()) {
            val szPx = max(9.5f, 10.6f * min(s, 1.55f))
            textP.textSize = szPx
            textP.textAlign = Paint.Align.CENTER
            val tw = textP.measureText(inp.name)
            val fm = textP.fontMetrics
            val th = fm.descent - fm.ascent
            val bx = anchorX - tw * 0.5f - 6.5f * min(s, 1.3f)
            val bw = tw + 13f * min(s, 1.3f)
            val by = anchorY - 68f * s - th - 4f
            fillP.shader = null
            fillP.color = argb(192, 22, 24, 34)
            tmpRect.set(bx, by, bx + bw, by + th + 4f)
            c.drawRoundRect(tmpRect, 7f, 7f, fillP)
            textP.color = argb(248, 246, 242, 242)
            c.drawText(inp.name, anchorX, by + 2f - fm.ascent, textP)
        }
    }

    private fun useShader(shader: Shader) {
        // Android multiplies Shader alpha by Paint.alpha! Always reset alpha=255 before shader draws.
        fillP.color = Color.WHITE
        fillP.shader = shader
    }

    private fun drawSoftEllipse(c: Canvas, cx: Float, cy: Float, rx: Float, ry: Float, centerCol: Int) {
        if (rx <= 0.5f || ry <= 0.5f) return
        val g = RadialGradient(0f, 0f, 1f, centerCol, withAlpha(centerCol, 0), Shader.TileMode.CLAMP)
        gradMatrix.reset()
        gradMatrix.setScale(rx, ry)
        gradMatrix.postTranslate(cx, cy)
        g.setLocalMatrix(gradMatrix)
        useShader(g)
        tmpRect.set(cx - rx, cy - ry, cx + rx, cy + ry)
        c.drawOval(tmpRect, fillP)
        fillP.shader = null
    }

    private fun drawPlushPath(c: Canvas, path: Path, p: BreedPalette, left: Float, top: Float, right: Float, bottom: Float, subtleRim: Boolean = true) {
        val w = right - left
        useShader(LinearGradient(
            left, top - 1f,
            left + w * 0.16f, bottom + 1f,
            intArrayOf(p.furLight, p.furMid, p.furDeep),
            floatArrayOf(0f, 0.54f, 1f),
            Shader.TileMode.CLAMP
        ))
        c.drawPath(path, fillP)
        fillP.shader = null

        if (subtleRim) {
            val rimCol = if (brightness(p.furMid) < 0.30f) argb(46, 178, 184, 218) else withAlpha(p.furRim, 38)
            strokeP.color = rimCol
            strokeP.strokeWidth = 0.9f
            c.drawPath(path, strokeP)
        }
    }

    private fun addClosedCardinalCurve(path: Path, pts: List<PointF>, tension: Float) {
        path.reset()
        val n = pts.size
        if (n < 3) return
        val k = tension / 3f
        path.moveTo(pts[0].x, pts[0].y)
        for (i in 0 until n) {
            val p0 = pts[(i - 1 + n) % n]
            val p1 = pts[i]
            val p2 = pts[(i + 1) % n]
            val p3 = pts[(i + 2) % n]
            path.cubicTo(
                p1.x + (p2.x - p0.x) * k, p1.y + (p2.y - p0.y) * k,
                p2.x - (p3.x - p1.x) * k, p2.y - (p3.y - p1.y) * k,
                p2.x, p2.y
            )
        }
        path.close()
    }

    private fun addOpenCardinalCurve(path: Path, pts: List<PointF>, tension: Float) {
        path.reset()
        val n = pts.size
        if (n < 2) return
        val k = tension / 3f
        path.moveTo(pts[0].x, pts[0].y)
        for (i in 0 until n - 1) {
            val p0 = pts[max(0, i - 1)]
            val p1 = pts[i]
            val p2 = pts[i + 1]
            val p3 = pts[min(n - 1, i + 2)]
            path.cubicTo(
                p1.x + (p2.x - p0.x) * k, p1.y + (p2.y - p0.y) * k,
                p2.x - (p3.x - p1.x) * k, p2.y - (p3.y - p1.y) * k,
                p2.x, p2.y
            )
        }
    }

    private fun evalBezier(p0: PointF, p1: PointF, p2: PointF, p3: PointF, t: Float): PointF {
        val u = 1f - t
        val tt = t * t
        val uu = u * u
        return PointF(
            uu * u * p0.x + 3f * uu * t * p1.x + 3f * u * tt * p2.x + tt * t * p3.x,
            uu * u * p0.y + 3f * uu * t * p1.y + 3f * u * tt * p2.y + tt * t * p3.y
        )
    }

    private fun drawFluffyTail(
        c: Canvas, s: Float, p: BreedPalette,
        x0: Float, y0: Float, phase: Float,
        lift: Float = 1f, curl: Float = 1f, baseThick: Float = 8.4f
    ) {
        val sway = sin(phase) * 6.8f * s
        val sway2 = cos(phase * 0.85f) * 4.5f * s
        drawBezierPlume(
            c, s, p,
            PointF(x0, y0),
            PointF(x0 - 11f * s, y0 - 5f * s * lift + sway * 0.25f),
            PointF(x0 - 19f * s + sway2 * 0.4f, y0 - 19f * s * lift),
            PointF(x0 - 11f * s * curl + sway, y0 - 30.5f * s * lift),
            baseThick,
            drawTipAccent = true
        )
    }

    private fun drawBezierPlume(
        c: Canvas, s: Float, p: BreedPalette,
        p0: PointF, p1: PointF, p2: PointF, p3: PointF,
        baseThick: Float, drawTipAccent: Boolean
    ) {
        val n = 16
        val centers = Array(n + 1) { i -> evalBezier(p0, p1, p2, p3, i / n.toFloat()) }
        val leftPts = Array(n + 1) { PointF() }
        val rightPts = Array(n + 1) { PointF() }

        for (i in 0..n) {
            val t = i / n.toFloat()
            val a = centers[max(0, i - 1)]
            val b = centers[min(n, i + 1)]
            val dx = b.x - a.x
            val dy = b.y - a.y
            val len = max(0.01f, sqrt(dx * dx + dy * dy))
            val nx = -dy / len
            val ny = dx / len
            var halfW = (baseThick * (0.50f + 0.54f * sin(t * PI.toFloat() * 0.88f)) + (1f - t) * 1.0f) * 0.5f * s
            if (i == n) halfW *= 0.96f
            leftPts[i] = PointF(centers[i].x + nx * halfW, centers[i].y + ny * halfW)
            rightPts[i] = PointF(centers[i].x - nx * halfW, centers[i].y - ny * halfW)
        }

        val tipDx = centers[n].x - centers[n - 1].x
        val tipDy = centers[n].y - centers[n - 1].y
        val tipLen = max(0.01f, sqrt(tipDx * tipDx + tipDy * tipDy))
        val tipApex = PointF(centers[n].x + (tipDx / tipLen) * 1.6f * s, centers[n].y + (tipDy / tipLen) * 1.6f * s)

        val outline = ArrayList<PointF>(n * 2 + 3)
        outline.addAll(leftPts)
        outline.add(tipApex)
        for (i in n downTo 0) outline.add(rightPts[i])

        val path = Path()
        addClosedCardinalCurve(path, outline, 0.35f)
        path.computeBounds(tmpBounds, true)
        if (tmpBounds.width() < 1f || tmpBounds.height() < 1f) return

        val tailLight = when {
            p.isSiamese -> rgb(124, 96, 80)
            p.isCalico -> rgb(248, 158, 84)
            else -> p.furLight
        }
        val tailMid = when {
            p.isSiamese -> p.patchDark
            p.isCalico -> p.stripe
            else -> p.furMid
        }
        val tailDeep = when {
            p.isSiamese -> rgb(52, 36, 28)
            p.isCalico -> rgb(166, 74, 24)
            else -> p.furDeep
        }

        useShader(LinearGradient(
            tmpBounds.left, tmpBounds.top,
            tmpBounds.right, tmpBounds.bottom,
            intArrayOf(tailLight, tailMid, tailDeep),
            floatArrayOf(0f, 0.50f, 1f),
            Shader.TileMode.CLAMP
        ))
        c.drawPath(path, fillP)
        fillP.shader = null

        c.save()
        c.clipPath(path)
        if (p.hasTabbyStripes) {
            strokeP.color = withAlpha(p.stripe, 108)
            strokeP.strokeWidth = 3.6f * s
            for (k in 1..4) {
                val idx = (k * (n / 5.2f)).toInt().coerceIn(1, n - 1)
                c.drawLine(leftPts[idx].x, leftPts[idx].y, rightPts[idx].x, rightPts[idx].y, strokeP)
            }
        } else if (drawTipAccent && p.hasTuxedoBib) {
            drawSoftEllipse(c, centers[n].x, centers[n].y, 6.2f * s, 6.2f * s, withAlpha(p.belly, 242))
        }
        val hiPath = Path()
        addOpenCardinalCurve(hiPath, listOf(leftPts[2], leftPts[n / 2], leftPts[n - 2]), 0.35f)
        strokeP.color = withAlpha(tailLight, 62)
        strokeP.strokeWidth = 2.1f * s
        c.drawPath(hiPath, strokeP)
        c.restore()

        val rimCol = if (brightness(tailMid) < 0.30f) argb(42, 178, 184, 218) else withAlpha(p.furRim, 32)
        strokeP.color = rimCol
        strokeP.strokeWidth = 0.85f
        c.drawPath(path, strokeP)
    }

    private fun drawSoftLeg(
        c: Canvas, s: Float, p: BreedPalette,
        hipX: Float, hipY: Float, footX: Float, footY: Float,
        isBack: Boolean, topW: Float = 9.8f, botW: Float = 6.8f, blendHip: Boolean = true
    ) {
        val dx = footX - hipX
        val dy = footY - hipY
        val len = max(1f, sqrt(dx * dx + dy * dy))
        val nx = -dy / len
        val ny = dx / len
        val midX = (hipX + footX) * 0.5f - nx * 0.8f * s
        val midY = (hipY + footY) * 0.5f - ny * 0.8f * s
        val midW = (topW + botW) * 0.52f

        val pts = listOf(
            PointF(hipX + nx * topW * 0.52f * s, hipY + ny * topW * 0.52f * s),
            PointF(midX + nx * midW * 0.5f * s, midY + ny * midW * 0.5f * s),
            PointF(footX + nx * botW * 0.5f * s, footY + ny * botW * 0.5f * s),
            PointF(footX - nx * botW * 0.5f * s, footY - ny * botW * 0.5f * s),
            PointF(midX - nx * midW * 0.5f * s, midY - ny * midW * 0.5f * s),
            PointF(hipX - nx * topW * 0.52f * s, hipY - ny * topW * 0.52f * s)
        )
        val path = Path()
        addClosedCardinalCurve(path, pts, 0.35f)

        val colTop = when {
            p.isSiamese -> rgb(156, 128, 104)
            isBack -> p.furDeep
            else -> p.furMid
        }
        val colBot = when {
            p.isSiamese -> p.patchDark
            isBack -> lerpColor(p.furDeep, p.furMid, 0.28f)
            else -> p.furLight
        }
        useShader(LinearGradient(hipX, hipY, footX, footY, colTop, colBot, Shader.TileMode.CLAMP))
        c.drawPath(path, fillP)
        fillP.shader = null

        if (blendHip) {
            drawSoftEllipse(c, hipX, hipY, topW * 0.72f * s, topW * 0.68f * s, withAlpha(colTop, if (isBack) 200 else 185))
        }

        val pawCol = if (p.isSiamese) p.patchDark else p.belly
        useShader(LinearGradient(
            footX, footY - 3.6f * s,
            footX, footY + 3.4f * s,
            lerpColor(pawCol, Color.WHITE, 0.14f),
            lerpColor(pawCol, p.furRim, 0.14f),
            Shader.TileMode.CLAMP
        ))
        tmpRect.set(footX - 4.7f * s, footY - 2.9f * s, footX + 5.1f * s, footY + 3.0f * s)
        c.drawOval(tmpRect, fillP)
        fillP.shader = null

        strokeP.color = withAlpha(p.furRim, 46)
        strokeP.strokeWidth = 0.9f * s
        tmpRect.set(footX + 0.6f * s, footY + 0.2f * s, footX + 2.6f * s, footY + 2.8f * s)
        c.drawArc(tmpRect, -40f, 120f, false, strokeP)
        tmpRect.set(footX + 2.5f * s, footY, footX + 4.5f * s, footY + 2.6f * s)
        c.drawArc(tmpRect, -40f, 120f, false, strokeP)
    }

    private fun drawStandingPose(c: Canvas, s: Float, p: BreedPalette, inp: CatDrawState) {
        val panicking = inp.pose == CatPose.PANIC
        val moving = inp.pose in listOf(CatPose.WALK, CatPose.CHASE, CatPose.PANIC)
        val bob = if (moving) abs(sin(inp.animPhase)) * (if (panicking) -3.4f else -2.4f) * s else sin(inp.time * 2.4f) * 0.85f * s
        val legAmp = when {
            panicking -> 12.5f * s
            inp.pose == CatPose.CHASE -> 11f * s
            inp.pose == CatPose.WALK -> 7.4f * s
            else -> 0f
        }
        val liftAmp = when {
            panicking -> 6.0f * s
            inp.pose == CatPose.CHASE -> 5.2f * s
            inp.pose == CatPose.WALK -> 3.5f * s
            else -> 0f
        }
        val airSpread = if (inp.pose == CatPose.JUMP || inp.pose == CatPose.FALL) 8.2f * s else 0f
        val stride = sin(inp.animPhase)

        val tailLift = if (panicking) 1.28f else if (inp.pose == CatPose.CHASE) 0.58f else 1.0f
        val tailFreq = if (panicking) 14f else if (inp.pose == CatPose.CHASE) 8.5f else if (moving) 5.0f else 2.3f
        drawFluffyTail(c, s, p, -16f * s, -20.5f * s + bob, inp.time * tailFreq, tailLift, if (panicking) 0.65f else 1.0f, if (panicking) 10.6f else 8.4f)

        val l1Lift = if (moving) max(0f, cos(inp.animPhase)) * liftAmp else 0f
        val l2Lift = if (moving) max(0f, -cos(inp.animPhase)) * liftAmp else 0f

        drawSoftLeg(c, s, p, -11.5f * s, -15f * s + bob, -13f * s - stride * legAmp - airSpread, -2.5f * s - l2Lift, isBack = true)
        drawSoftLeg(c, s, p, 9.5f * s, -15f * s + bob, 10.5f * s + stride * legAmp + airSpread * 0.55f, -2.5f * s - l1Lift, isBack = true)

        val bodyY = -29f * s + bob
        val torso = Path()
        addClosedCardinalCurve(
            torso, listOf(
                PointF(-19.5f * s, bodyY + 10.5f * s),
                PointF(-15.5f * s, bodyY + 1.5f * s),
                PointF(-2.0f * s, bodyY + 0.5f * s),
                PointF(14.0f * s, bodyY + 1.8f * s),
                PointF(19.5f * s, bodyY + 11.2f * s),
                PointF(12.5f * s, bodyY + 20.0f * s),
                PointF(-2.5f * s, bodyY + 21.0f * s),
                PointF(-15.0f * s, bodyY + 18.8f * s)
            ), 0.48f
        )
        drawPlushPath(c, torso, p, -20f * s, bodyY, 20f * s, bodyY + 21f * s)
        drawBodyMarkings(c, s, p, torso, -20f * s, bodyY, 40f * s, 21f * s)

        c.save()
        c.clipPath(torso)
        drawSoftEllipse(c, 0f, bodyY + 19f * s, 14f * s, 6f * s, withAlpha(p.belly, if (p.isSiamese) 75 else 190))
        if (!p.isSiamese || p.hasTuxedoBib) {
            drawSoftEllipse(c, 14f * s, bodyY + 11.5f * s, 9.5f * s, 8.2f * s, withAlpha(p.belly, 205))
        }
        c.restore()

        drawSoftLeg(c, s, p, -10.5f * s, -15.5f * s + bob, -9.5f * s + stride * legAmp - airSpread * 0.35f, -2.5f * s - l1Lift, isBack = false)
        drawSoftLeg(c, s, p, 11.5f * s, -15.5f * s + bob, 11.5f * s - stride * legAmp + airSpread, -2.5f * s - l2Lift, isBack = false)

        val headDip = if (inp.pose == CatPose.NIBBLE) 8.5f * s + sin(inp.time * 14f) * 2.0f * s else 0f
        val headTilt = when {
            inp.pose == CatPose.NIBBLE -> 17f
            panicking -> -8f
            inp.pose == CatPose.CHASE -> 6f
            else -> sin(inp.time * 1.6f) * 2.0f
        }
        drawNeckAccessory(c, s, inp.accessory, 11.5f * s, bodyY + 5f * s + headDip * 0.35f)
        drawHead(c, s, p, 14f * s, bodyY - 4.5f * s + headDip, headTilt, inp, forceSurprised = panicking)
    }

    private fun drawSitPose(c: Canvas, s: Float, p: BreedPalette, inp: CatDrawState) {
        val breath = sin(inp.time * 2.2f) * 0.85f * s
        val bounce = if (inp.pose == CatPose.PETTED) abs(sin(inp.time * 7.5f)) * -2.2f * s else 0f

        drawFluffyTail(c, s, p, -10f * s, -8f * s, inp.time * (if (inp.pose == CatPose.PETTED) 6.0f else 2.1f), 0.72f, 0.38f, baseThick = 9.0f)

        val by = -32.5f * s + breath + bounce
        val body = Path().apply {
            moveTo(-12f * s, by + 6f * s)
            cubicTo(-18.5f * s, by + 20f * s, -15.5f * s, -2f * s, 0f, -1.5f * s)
            cubicTo(15.5f * s, -2f * s, 16.5f * s, by + 20f * s, 11f * s, by + 6f * s)
            cubicTo(6f * s, by - 1f * s, -6f * s, by - 1f * s, -12f * s, by + 6f * s)
            close()
        }
        drawPlushPath(c, body, p, -17f * s, by, 16f * s, by + 32f * s)
        drawBodyMarkings(c, s, p, body, -17f * s, by, 33f * s, 32f * s)

        c.save()
        c.clipPath(body)
        drawSoftEllipse(c, 5.2f * s, by + 13.5f * s, 10.5f * s, 11.5f * s, withAlpha(p.belly, if (p.isSiamese) 95 else 235))
        c.restore()

        drawSoftLeg(c, s, p, 1.5f * s, -14.5f * s + bounce, 2.2f * s, -2.5f * s, isBack = false, topW = 8.6f, botW = 6.4f)
        drawSoftLeg(c, s, p, 9.5f * s, -14.5f * s + bounce, 10.2f * s, -2.5f * s, isBack = false, topW = 8.6f, botW = 6.4f)

        val headTilt = if (inp.pose == CatPose.PETTED) sin(inp.time * 6f) * 5f else sin(inp.time * 1.1f) * 2.2f
        drawNeckAccessory(c, s, inp.accessory, 4.2f * s, by + 5.2f * s)
        drawHead(c, s, p, 4.2f * s, by - 6.0f * s, headTilt, inp)
    }

    private fun drawLoafPose(c: Canvas, s: Float, p: BreedPalette, inp: CatDrawState) {
        val breath = sin(inp.time * 1.6f) * 0.95f * s
        drawFluffyTail(c, s, p, -24.5f * s, -7.8f * s, inp.time * 1.4f, 0.36f, 1.25f, baseThick = 7.8f)

        val pawCol = if (p.isSiamese) p.patchDark else p.belly
        useShader(LinearGradient(14f * s, -9f * s, 14f * s, -1f * s, p.furMid, p.furDeep, Shader.TileMode.CLAMP))
        tmpRect.set(12.5f * s, -8.5f * s, 32f * s, -0.9f * s)
        c.drawOval(tmpRect, fillP)
        fillP.shader = null
        fillP.color = pawCol
        tmpRect.set(22.8f * s, -8.0f * s, 32.2f * s, -1.2f * s)
        c.drawOval(tmpRect, fillP)
        strokeP.color = withAlpha(p.furRim, 46)
        strokeP.strokeWidth = 0.9f * s
        tmpRect.set(28.0f * s, -5.6f * s, 30.2f * s, -2.8f * s)
        c.drawArc(tmpRect, -40f, 120f, false, strokeP)

        val body = Path().apply {
            addOval(-27f * s, -21f * s + breath, 23f * s, -1f * s + breath, Path.Direction.CW)
        }
        drawPlushPath(c, body, p, -27f * s, -21f * s + breath, 23f * s, -1f * s + breath)
        drawBodyMarkings(c, s, p, body, -27f * s, -21f * s + breath, 50f * s, 20f * s)

        c.save()
        c.clipPath(body)
        drawSoftEllipse(c, 1f * s, -3.5f * s, 19f * s, 5.2f * s, withAlpha(p.belly, if (p.isSiamese) 70 else 195))
        c.restore()

        drawNeckAccessory(c, s, inp.accessory, 14.5f * s, -12.5f * s + breath * 0.5f)
        drawHead(c, s, p, 16.5f * s, -21.5f * s + breath, 3.0f, inp)
    }

    private fun drawSleepPose(c: Canvas, s: Float, p: BreedPalette, inp: CatDrawState) {
        val breath = sin(inp.time * 1.35f) * 1.15f * s
        val ball = Path().apply {
            addOval(-25f * s, -23f * s + breath, 25f * s, -1f * s + breath, Path.Direction.CW)
        }
        drawPlushPath(c, ball, p, -25f * s, -23f * s + breath, 25f * s, -1f * s + breath)
        drawBodyMarkings(c, s, p, ball, -25f * s, -23f * s + breath, 50f * s, 22f * s)

        drawBezierPlume(
            c, s, p,
            PointF(-21f * s, -8.5f * s),
            PointF(-15f * s, -1.5f * s),
            PointF(5f * s, -1.2f * s),
            PointF(14.5f * s, -7.2f * s),
            baseThick = 7.4f, drawTipAccent = true
        )

        drawHead(c, s, p, 12f * s, -15.5f * s + breath * 0.65f, 10.5f, inp, forceClosedEyes = true)
    }

    private fun drawStretchPose(c: Canvas, s: Float, p: BreedPalette, inp: CatDrawState) {
        val wave = sin(inp.time * 3f) * 1.1f * s
        drawFluffyTail(c, s, p, -14.5f * s, -24.5f * s, inp.time * 3f, 1.12f)
        drawSoftLeg(c, s, p, -14.5f * s, -22f * s, -14.5f * s, -2.5f * s, isBack = true)
        drawSoftLeg(c, s, p, -10.5f * s, -22f * s, -10.5f * s, -2.5f * s, isBack = false)
        drawSoftLeg(c, s, p, 8f * s, -11f * s, 21f * s, -2.5f * s, isBack = true, topW = 8.6f, botW = 6.2f)

        val body = Path().apply {
            moveTo(-19f * s, -24f * s)
            cubicTo(-11f * s, -36f * s, 4f * s, -20f * s, 17f * s, -12f * s + wave)
            cubicTo(17f * s, -3f * s, -8f * s, -12f * s, -19f * s, -24f * s)
            close()
        }
        drawPlushPath(c, body, p, -19f * s, -36f * s, 17f * s, -4f * s)
        drawBodyMarkings(c, s, p, body, -19f * s, -36f * s, 36f * s, 32f * s)

        drawSoftLeg(c, s, p, 10f * s, -10f * s, 26f * s, -2.5f * s, isBack = false)
        drawHead(c, s, p, 14.5f * s, -18.5f * s + wave, 14f, inp, forceClosedEyes = true)
    }

    private fun drawGrabbedPose(c: Canvas, s: Float, p: BreedPalette, inp: CatDrawState) {
        val wiggle = sin(inp.time * 11f) * 3.0f * s
        drawBezierPlume(
            c, s, p,
            PointF(-7f * s, -14f * s),
            PointF(-16f * s, -4f * s),
            PointF(-14f * s + wiggle * 0.5f, 8f * s),
            PointF(-6f * s + wiggle, 14f * s),
            baseThick = 8.2f, drawTipAccent = true
        )
        drawSoftLeg(c, s, p, -5.5f * s, -14f * s, -7.2f * s + wiggle * 0.45f, 6.5f * s, isBack = true, topW = 8.8f, botW = 6.2f)
        drawSoftLeg(c, s, p, 6.0f * s, -14f * s, 4.8f * s - wiggle * 0.45f, 8.0f * s, isBack = false, topW = 8.8f, botW = 6.2f)

        val torso = Path()
        addClosedCardinalCurve(
            torso, listOf(
                PointF(-10.5f * s, -34f * s),
                PointF(0f, -36.5f * s),
                PointF(10.5f * s, -33.5f * s),
                PointF(14.0f * s, -18f * s),
                PointF(8.5f * s, -7.5f * s),
                PointF(0f, -6.5f * s),
                PointF(-9.5f * s, -8.5f * s),
                PointF(-13.5f * s, -19f * s)
            ), 0.45f
        )
        drawPlushPath(c, torso, p, -14f * s, -37f * s, 14f * s, -6f * s)
        drawBodyMarkings(c, s, p, torso, -14f * s, -37f * s, 28f * s, 31f * s)

        c.save()
        c.clipPath(torso)
        drawSoftEllipse(c, 2.0f * s, -19.5f * s, 8.8f * s, 11.2f * s, withAlpha(p.belly, if (p.isSiamese) 80 else 225))
        c.restore()

        drawSoftLeg(c, s, p, -6.5f * s, -29f * s, -4.5f * s + wiggle * 0.2f, -15f * s, isBack = false, topW = 7.4f, botW = 5.8f)
        drawSoftLeg(c, s, p, 7.5f * s, -29f * s, 7.2f * s - wiggle * 0.2f, -14f * s, isBack = false, topW = 7.4f, botW = 5.8f)

        drawNeckAccessory(c, s, inp.accessory, 1.0f * s, -32f * s)
        drawHead(c, s, p, 1.0f * s, -42.5f * s, sin(inp.time * 7f) * 3.5f, inp, forceSurprised = true)
    }

    private fun drawClimbPose(c: Canvas, s: Float, p: BreedPalette, inp: CatDrawState) {
        val scramble = sin(inp.time * 16f) * 4f * s
        drawBezierPlume(
            c, s, p,
            PointF(-8f * s, -12f * s),
            PointF(-15f * s, -4f * s),
            PointF(-12f * s, 8f * s),
            PointF(-4f * s, 13f * s),
            baseThick = 8.0f, drawTipAccent = true
        )
        drawSoftLeg(c, s, p, -8f * s, -12f * s, -11.5f * s, -2f * s + scramble, isBack = false)
        drawSoftLeg(c, s, p, 8f * s, -12f * s, 11.5f * s, -2f * s - scramble, isBack = false)

        val torso = Path().apply {
            addOval(-13f * s, -37f * s, 13f * s, -7f * s, Path.Direction.CW)
        }
        drawPlushPath(c, torso, p, -13f * s, -37f * s, 13f * s, -7f * s)
        drawBodyMarkings(c, s, p, torso, -13f * s, -37f * s, 26f * s, 30f * s)

        drawSoftLeg(c, s, p, -8f * s, -31f * s, -12f * s, -42f * s - scramble, isBack = false, topW = 7.4f, botW = 5.6f)
        drawSoftLeg(c, s, p, 8f * s, -31f * s, 12f * s, -42f * s + scramble, isBack = false, topW = 7.4f, botW = 5.6f)
        drawHead(c, s, p, 0f, -42.5f * s, -8f, inp)
    }

    private fun drawBodyMarkings(c: Canvas, s: Float, p: BreedPalette, clip: Path, bx: Float, by: Float, bw: Float, bh: Float) {
        c.save()
        c.clipPath(clip)
        if (p.isCalico) {
            drawSoftEllipse(c, bx + bw * 0.25f, by + bh * 0.28f, bw * 0.27f, bh * 0.36f, withAlpha(p.stripe, 228))
            drawSoftEllipse(c, bx + bw * 0.56f, by + bh * 0.24f, bw * 0.24f, bh * 0.30f, withAlpha(p.patchDark, 220))
        } else if (p.hasTuxedoBib) {
            drawSoftEllipse(c, bx + bw * 0.72f, by + bh * 0.68f, bw * 0.28f, bh * 0.36f, withAlpha(p.belly, 245))
        } else if (p.hasTabbyStripes) {
            strokeP.color = withAlpha(p.stripe, 98)
            strokeP.strokeWidth = 4.0f * s
            for (i in 0..2) {
                val sx = bx + bw * (0.24f + i * 0.17f)
                val sp = Path().apply {
                    moveTo(sx, by - 1f * s)
                    cubicTo(sx - 1.5f * s, by + bh * 0.22f, sx + 1.5f * s, by + bh * 0.38f, sx + 0.5f * s, by + bh * 0.48f)
                }
                c.drawPath(sp, strokeP)
            }
        }
        c.restore()
    }

    private fun drawHead(
        c: Canvas, s: Float, p: BreedPalette,
        cx: Float, cy: Float, tiltDeg: Float, inp: CatDrawState,
        forceClosedEyes: Boolean = false, forceSleepy: Boolean = false, forceSurprised: Boolean = false
    ) {
        c.save()
        c.translate(cx, cy)
        c.rotate(tiltDeg)

        val earOuter = if (p.isSiamese) p.patchDark else p.furMid
        drawSoftEar(c, s, earOuter, p.earInner, p.earFluff, -12.8f * s, -3.5f * s, -15.2f * s, -21.8f * s, -1.6f * s, -12.8f * s)
        drawSoftEar(c, s, earOuter, p.earInner, p.earFluff, 2.2f * s, -12.8f * s, 13.8f * s, -21.8f * s, 14.2f * s, -3.8f * s)

        val head = Path()
        addClosedCardinalCurve(
            head, listOf(
                PointF(-15.8f * s, -2.5f * s),
                PointF(-12.2f * s, -12.2f * s),
                PointF(0.5f * s, -14.8f * s),
                PointF(12.2f * s, -11.5f * s),
                PointF(16.6f * s, -1.5f * s),
                PointF(15.6f * s, 7.6f * s),
                PointF(3.5f * s, 11.8f * s),
                PointF(-10.2f * s, 9.8f * s),
                PointF(-16.8f * s, 4.5f * s)
            ), 0.44f
        )
        drawPlushPath(c, head, p, -17f * s, -15f * s, 17f * s, 12f * s)

        c.save()
        c.clipPath(head)
        when {
            p.isSiamese -> {
                drawSoftEllipse(c, 3.8f * s, 1.8f * s, 14.5f * s, 12.2f * s, withAlpha(p.patchDark, 228))
            }
            p.isCalico -> {
                drawSoftEllipse(c, -9.5f * s, -9.5f * s, 12.5f * s, 10.5f * s, withAlpha(p.stripe, 228))
                drawSoftEllipse(c, 11.5f * s, -8.5f * s, 11.2f * s, 9.6f * s, withAlpha(p.patchDark, 222))
                drawSoftEllipse(c, 4.0f * s, 6.2f * s, 11.0f * s, 7.4f * s, withAlpha(p.belly, 200))
            }
            p.hasTuxedoBib -> {
                drawSoftEllipse(c, 3.8f * s, 6.5f * s, 10.5f * s, 7.6f * s, withAlpha(p.belly, 245))
                drawSoftEllipse(c, 3.8f * s, 1.0f * s, 4.2f * s, 5.5f * s, withAlpha(p.belly, 215))
            }
            else -> {
                drawSoftEllipse(c, 3.8f * s, 5.8f * s, 12.0f * s, 8.2f * s, withAlpha(p.belly, if (brightness(p.furMid) < 0.28f) 42 else 215))
            }
        }
        drawSoftEllipse(c, -1.5f * s, -10.5f * s, 10.5f * s, 5.2f * s, withAlpha(p.furLight, if (brightness(p.furMid) < 0.28f) 52 else 70))

        if (p.hasTabbyStripes) {
            strokeP.color = withAlpha(p.stripe, 115)
            strokeP.strokeWidth = 2.1f * s
            c.drawLine(-1.2f * s, -13.6f * s, -0.4f * s, -8.2f * s, strokeP)
            c.drawLine(2.6f * s, -14.2f * s, 2.6f * s, -7.6f * s, strokeP)
            c.drawLine(6.4f * s, -13.6f * s, 5.6f * s, -8.4f * s, strokeP)
            strokeP.color = withAlpha(p.stripe, 68)
            strokeP.strokeWidth = 1.5f * s
            c.drawLine(-13.5f * s, 0.2f * s, -9.2f * s, 1.2f * s, strokeP)
            c.drawLine(-13.0f * s, 3.4f * s, -9.4f * s, 3.6f * s, strokeP)
        }
        c.restore()

        val blushA = if (inp.pose == CatPose.PETTED) 120 else 38
        drawSoftEllipse(c, -5.6f * s, 3.2f * s, 4.4f * s, 2.5f * s, argb(blushA, 255, 130, 152))
        drawSoftEllipse(c, 11.8f * s, 3.2f * s, 4.4f * s, 2.5f * s, argb(blushA, 255, 130, 152))

        val happy = inp.pose == CatPose.PETTED
        val closed = forceClosedEyes || inp.blink > 0.72f
        val lx = inp.lookX * 1.25f * s
        val ly = inp.lookY * 0.8f * s
        val exL = -1.6f * s
        val exR = 8.8f * s
        val ey = -1.6f * s

        strokeP.color = withAlpha(p.furRim, 220)
        strokeP.strokeWidth = 1.8f * s
        when {
            happy -> {
                tmpRect.set(exL - 3.6f * s, ey - 1.5f * s, exL + 3.6f * s, ey + 4.0f * s)
                c.drawArc(tmpRect, 198f, 144f, false, strokeP)
                tmpRect.set(exR - 3.6f * s, ey - 1.5f * s, exR + 3.6f * s, ey + 4.0f * s)
                c.drawArc(tmpRect, 198f, 144f, false, strokeP)
            }
            closed || forceSleepy -> {
                tmpRect.set(exL - 3.4f * s, ey - 0.3f * s, exL + 3.4f * s, ey + 4.0f * s)
                c.drawArc(tmpRect, 18f, 144f, false, strokeP)
                tmpRect.set(exR - 3.4f * s, ey - 0.3f * s, exR + 3.4f * s, ey + 4.0f * s)
                c.drawArc(tmpRect, 18f, 144f, false, strokeP)
            }
            else -> {
                val bigPupil = forceSurprised || inp.pose == CatPose.CHASE || inp.pose == CatPose.NIBBLE
                drawGlassEye(c, s, p, exL, ey, lx, ly, bigPupil)
                drawGlassEye(c, s, p, exR, ey, lx, ly, bigPupil)
            }
        }

        // Twin plush whisker pads beneath nose
        val padCol = when {
            p.isSiamese -> lerpColor(p.patchDark, p.belly, 0.22f)
            brightness(p.furMid) < 0.28f -> rgb(72, 72, 92)
            else -> p.belly
        }
        drawSoftEllipse(c, 1.8f * s, 5.0f * s, 4.2f * s, 2.7f * s, withAlpha(padCol, 165))
        drawSoftEllipse(c, 6.2f * s, 5.0f * s, 4.2f * s, 2.7f * s, withAlpha(padCol, 165))

        // Sculpted glossy heart/triangle nose
        val nosePath = Path()
        addClosedCardinalCurve(
            nosePath, listOf(
                PointF(1.7f * s, 2.2f * s),
                PointF(4.0f * s, 1.6f * s),
                PointF(6.3f * s, 2.2f * s),
                PointF(4.0f * s, 4.6f * s)
            ), 0.55f
        )
        useShader(LinearGradient(
            4f * s, 1.5f * s, 4f * s, 4.8f * s,
            lerpColor(p.nose, Color.WHITE, 0.28f),
            lerpColor(p.nose, p.furRim, 0.22f),
            Shader.TileMode.CLAMP
        ))
        c.drawPath(nosePath, fillP)
        fillP.shader = null
        fillP.color = argb(190, 255, 255, 255)
        tmpRect.set(2.9f * s, 2.1f * s, 4.4f * s, 3.0f * s)
        c.drawOval(tmpRect, fillP)

        // Delicate ':3' smile
        strokeP.color = withAlpha(p.furRim, 158)
        strokeP.strokeWidth = 1.05f * s
        tmpRect.set(1.0f * s, 3.6f * s, 4.0f * s, 5.9f * s)
        c.drawArc(tmpRect, 10f, 160f, false, strokeP)
        tmpRect.set(4.0f * s, 3.6f * s, 7.0f * s, 5.9f * s)
        c.drawArc(tmpRect, 10f, 160f, false, strokeP)

        // 3 fine gently-drooping curved translucent whiskers per side
        strokeP.color = p.whisker
        strokeP.strokeWidth = 0.78f * s
        val wp = Path()
        fun whisker(x0: Float, y0: Float, x1: Float, y1: Float, x2: Float, y2: Float, x3: Float, y3: Float) {
            wp.reset(); wp.moveTo(x0 * s, y0 * s); wp.cubicTo(x1 * s, y1 * s, x2 * s, y2 * s, x3 * s, y3 * s)
            c.drawPath(wp, strokeP)
        }
        whisker(9.5f, 3.0f, 14.5f, 2.2f, 17.5f, 2.4f, 21.0f, 1.8f)
        whisker(9.8f, 4.4f, 14.5f, 4.5f, 18.0f, 5.2f, 21.2f, 6.4f)
        whisker(9.2f, 5.6f, 13.8f, 6.4f, 16.8f, 7.6f, 19.2f, 9.2f)
        whisker(-2.5f, 3.1f, -7.5f, 2.4f, -10.8f, 2.6f, -14.2f, 2.0f)
        whisker(-2.8f, 4.5f, -7.5f, 4.7f, -11.2f, 5.4f, -14.5f, 6.6f)
        whisker(-2.2f, 5.7f, -6.8f, 6.6f, -10.0f, 7.8f, -12.5f, 9.3f)

        drawHeadAccessory(c, s, inp.accessory, exL, exR, ey)
        c.restore()
    }

    private fun drawSoftEar(
        c: Canvas, s: Float, outer: Int, inner: Int, fluff: Int,
        x0: Float, y0: Float, xt: Float, yt: Float, x1: Float, y1: Float
    ) {
        val path = Path()
        addOpenCardinalCurve(
            path, listOf(
                PointF(x0, y0),
                PointF(lerp(x0, xt, 0.45f) - 1.2f * s, lerp(y0, yt, 0.50f) - 1.2f * s),
                PointF(xt, yt),
                PointF(lerp(xt, x1, 0.55f) + 1.0f * s, lerp(yt, y1, 0.50f) - 1.0f * s),
                PointF(x1, y1)
            ), 0.35f
        )
        path.close()
        useShader(LinearGradient(
            xt, yt, (x0 + x1) * 0.5f, (y0 + y1) * 0.5f,
            lerpColor(outer, Color.WHITE, 0.16f), outer, Shader.TileMode.CLAMP
        ))
        c.drawPath(path, fillP)
        fillP.shader = null

        val cx = (x0 + xt + x1) / 3f
        val cy = (y0 + yt + y1) / 3f
        val t0 = PointF(lerp(x0, cx, 0.30f), lerp(y0, cy, 0.24f))
        val t1 = PointF(lerp(xt, cx, 0.28f), lerp(yt, cy, 0.28f))
        val t2 = PointF(lerp(x1, cx, 0.30f), lerp(y1, cy, 0.24f))
        val innerPath = Path()
        addClosedCardinalCurve(innerPath, listOf(t0, t1, t2), 0.38f)
        useShader(LinearGradient(
            t1.x, t1.y, (t0.x + t2.x) * 0.5f, (t0.y + t2.y) * 0.5f,
            inner, lerpColor(inner, fluff, 0.58f), Shader.TileMode.CLAMP
        ))
        c.drawPath(innerPath, fillP)
        fillP.shader = null

        strokeP.color = withAlpha(fluff, 185)
        strokeP.strokeWidth = 1.0f * s
        c.drawLine(cx - 1.6f * s, cy + 2.4f * s, cx + 0.6f * s, cy - 0.6f * s, strokeP)
        c.drawLine(cx + 0.4f * s, cy + 2.8f * s, cx + 2.0f * s, cy + 0.2f * s, strokeP)
    }

    private fun drawGlassEye(c: Canvas, s: Float, p: BreedPalette, ex: Float, ey: Float, lx: Float, ly: Float, bigPupil: Boolean) {
        val er = if (bigPupil) 4.15f * s else 3.85f * s
        drawSoftEllipse(c, ex, ey - 0.3f * s, er * 1.18f, er * 1.10f, withAlpha(p.furRim, 26))

        val eyePath = Path().apply {
            addOval(ex - er, ey - er * 1.02f, ex + er, ey + er * 1.02f, Path.Direction.CW)
        }
        useShader(LinearGradient(
            ex, ey - er, ex, ey + er,
            intArrayOf(p.eyeTop, p.eyeMid, p.eyeBottom),
            floatArrayOf(0f, 0.52f, 1f),
            Shader.TileMode.CLAMP
        ))
        c.drawPath(eyePath, fillP)
        fillP.shader = null

        c.save()
        c.clipPath(eyePath)
        val pw = if (bigPupil) er * 1.24f else er * 0.88f
        val ph = if (bigPupil) er * 1.28f else er * 1.22f
        fillP.color = rgb(22, 18, 28)
        tmpRect.set(ex - pw * 0.5f + lx * 0.45f, ey - ph * 0.5f + ly * 0.35f, ex + pw * 0.5f + lx * 0.45f, ey + ph * 0.5f + ly * 0.35f)
        c.drawOval(tmpRect, fillP)
        drawSoftEllipse(c, ex, ey - er * 0.55f, er * 0.88f, er * 0.52f, argb(52, 255, 255, 255))
        c.restore()

        strokeP.color = withAlpha(p.furRim, 200)
        strokeP.strokeWidth = 1.45f * s
        tmpRect.set(ex - er * 1.04f, ey - er * 1.04f, ex + er * 1.04f, ey + er * 0.81f)
        c.drawArc(tmpRect, 196f, 148f, false, strokeP)

        // Crisp dual glass catchlight sparkles
        fillP.color = argb(248, 255, 255, 255)
        tmpRect.set(ex - er * 0.54f + lx * 0.22f, ey - er * 0.62f, ex - er * 0.54f + lx * 0.22f + 2.45f * s, ey - er * 0.62f + 2.15f * s)
        c.drawOval(tmpRect, fillP)
        fillP.color = argb(195, 255, 255, 255)
        tmpRect.set(ex + er * 0.22f + lx * 0.22f, ey + er * 0.24f, ex + er * 0.22f + lx * 0.22f + 1.15f * s, ey + er * 0.24f + 1.15f * s)
        c.drawOval(tmpRect, fillP)
    }

    private fun drawNeckAccessory(c: Canvas, s: Float, acc: CatAccessory, x: Float, y: Float) {
        when (acc) {
            CatAccessory.RED_BOW -> {
                useShader(LinearGradient(x - 8f * s, y - 4f * s, x + 8f * s, y + 4f * s, rgb(242, 82, 88), rgb(192, 42, 52), Shader.TileMode.CLAMP))
                val bow = Path().apply {
                    moveTo(x - 7.5f * s, y - 3.6f * s); lineTo(x, y); lineTo(x - 7.5f * s, y + 3.6f * s); close()
                    moveTo(x + 7.5f * s, y - 3.6f * s); lineTo(x, y); lineTo(x + 7.5f * s, y + 3.6f * s); close()
                }
                c.drawPath(bow, fillP)
                fillP.shader = null
                fillP.color = rgb(252, 108, 114)
                tmpRect.set(x - 2.6f * s, y - 2.6f * s, x + 2.6f * s, y + 2.6f * s)
                c.drawOval(tmpRect, fillP)
            }
            CatAccessory.GOLD_BELL -> {
                strokeP.color = rgb(216, 56, 66)
                strokeP.strokeWidth = 3.3f * s
                c.drawLine(x - 11f * s, y - 1f * s, x + 7f * s, y + 1f * s, strokeP)
                useShader(LinearGradient(x + 1f * s, y, x + 8f * s, y + 8f * s, rgb(255, 236, 128), rgb(212, 148, 30), Shader.TileMode.CLAMP))
                tmpRect.set(x + 1f * s, y + 0.5f * s, x + 8.2f * s, y + 7.7f * s)
                c.drawOval(tmpRect, fillP)
                fillP.shader = null
                fillP.color = rgb(118, 72, 16)
                tmpRect.set(x + 3.7f * s, y + 4.4f * s, x + 5.6f * s, y + 6.3f * s)
                c.drawOval(tmpRect, fillP)
                fillP.color = argb(220, 255, 255, 255)
                tmpRect.set(x + 2.4f * s, y + 1.6f * s, x + 4.1f * s, y + 2.7f * s)
                c.drawOval(tmpRect, fillP)
            }
            CatAccessory.BLUE_BANDANA -> {
                useShader(LinearGradient(x, y - 1f * s, x, y + 10f * s, rgb(98, 178, 250), rgb(44, 112, 198), Shader.TileMode.CLAMP))
                val bd = Path().apply {
                    moveTo(x - 10.5f * s, y - 1f * s); lineTo(x + 10.5f * s, y - 1f * s); lineTo(x + 3f * s, y + 10f * s); close()
                }
                c.drawPath(bd, fillP)
                fillP.shader = null
            }
            else -> {}
        }
    }

    private fun drawHeadAccessory(c: Canvas, s: Float, acc: CatAccessory, exL: Float, exR: Float, ey: Float) {
        when (acc) {
            CatAccessory.TINY_GLASSES -> {
                fillP.shader = null
                fillP.color = argb(26, 220, 240, 255)
                c.drawCircle(exL, ey, 4.7f * s, fillP)
                c.drawCircle(exR, ey, 4.7f * s, fillP)
                strokeP.color = argb(215, 196, 152, 86)
                strokeP.strokeWidth = 1.05f * s
                c.drawCircle(exL, ey, 4.7f * s, strokeP)
                c.drawCircle(exR, ey, 4.7f * s, strokeP)
                c.drawLine(exL + 4.7f * s, ey - 0.5f * s, exR - 4.7f * s, ey - 0.5f * s, strokeP)
            }
            CatAccessory.PARTY_HAT -> {
                val hat = Path().apply {
                    moveTo(-8f * s, -12f * s); lineTo(5f * s, -11f * s); lineTo(-2f * s, -29f * s); close()
                }
                useShader(LinearGradient(-2f * s, -29f * s, -8f * s, -12f * s, rgb(255, 144, 190), rgb(228, 76, 134), Shader.TileMode.CLAMP))
                c.drawPath(hat, fillP)
                fillP.shader = null
                c.save()
                c.clipPath(hat)
                strokeP.color = argb(145, 255, 232, 134)
                strokeP.strokeWidth = 2.0f * s
                c.drawLine(-8f * s, -18f * s, 6f * s, -14f * s, strokeP)
                c.restore()
                useShader(LinearGradient(-5f * s, -32f * s, 1.2f * s, -25.8f * s, rgb(255, 244, 148), rgb(242, 186, 52), Shader.TileMode.CLAMP))
                tmpRect.set(-5f * s, -32f * s, 1.2f * s, -25.8f * s)
                c.drawOval(tmpRect, fillP)
                fillP.shader = null
            }
            CatAccessory.PINK_FLOWER -> {
                val fx = -10.5f * s
                val fy = -12.5f * s
                useShader(LinearGradient(fx - 6f * s, fy - 6f * s, fx + 6f * s, fy + 6f * s, rgb(255, 178, 212), rgb(242, 114, 168), Shader.TileMode.CLAMP))
                for (i in 0 until 5) {
                    val a = i * (PI.toFloat() * 2f / 5f)
                    val px = fx + cos(a) * 3.5f * s
                    val py = fy + sin(a) * 3.5f * s
                    tmpRect.set(px - 2.7f * s, py - 2.7f * s, px + 2.7f * s, py + 2.7f * s)
                    c.drawOval(tmpRect, fillP)
                }
                fillP.shader = null
                fillP.color = rgb(255, 228, 96)
                tmpRect.set(fx - 2.2f * s, fy - 2.2f * s, fx + 2.2f * s, fy + 2.2f * s)
                c.drawOval(tmpRect, fillP)
            }
            else -> {}
        }
    }

    private fun drawParticles(c: Canvas, ax: Float, ay: Float, s: Float, list: List<CatParticle>) {
        for (pt in list) {
            val t = (pt.age / pt.maxAge).coerceIn(0f, 1f)
            val al = sin(min(1f, t * 4f) * PI.toFloat() * 0.5f) * (1f - t)
            if (al <= 0.01f) continue
            val px = ax + pt.x * s
            val py = ay + pt.y * s
            when (pt.kind) {
                0 -> {
                    val sz = pt.size * s * (0.8f + t * 0.4f)
                    fillP.shader = null
                    fillP.color = argb((al * 240).toInt(), 255, 102, 146)
                    tmpRect.set(px - sz, py - sz * 0.5f, px + sz * 0.1f, py + sz * 0.6f)
                    c.drawOval(tmpRect, fillP)
                    tmpRect.set(px - sz * 0.1f, py - sz * 0.5f, px + sz, py + sz * 0.6f)
                    c.drawOval(tmpRect, fillP)
                    val tri = Path().apply {
                        moveTo(px - sz * 0.98f, py + sz * 0.15f)
                        lineTo(px + sz * 0.98f, py + sz * 0.15f)
                        lineTo(px, py + sz * 1.25f); close()
                    }
                    c.drawPath(tri, fillP)
                }
                1 -> {
                    textP.textSize = max(9f, pt.size * s * (0.85f + t * 0.35f))
                    textP.textAlign = Paint.Align.CENTER
                    textP.color = argb((al * 215).toInt(), 214, 232, 255)
                    c.drawText("z", px, py, textP)
                }
                2 -> {
                    val sz = pt.size * s * (1f + t * 1.2f)
                    drawSoftEllipse(c, px, py, sz, sz * 0.65f, argb((al * 120).toInt(), 238, 240, 248))
                }
                4 -> {
                    val sz = pt.size * s * (0.9f + (1f - t) * 0.25f)
                    fillP.shader = null
                    fillP.color = argb((al * 248).toInt(), 255, 86, 94)
                    tmpRect.set(px - sz * 0.28f, py - sz * 1.15f, px + sz * 0.28f, py - sz * 0.05f)
                    c.drawRoundRect(tmpRect, sz * 0.28f, sz * 0.28f, fillP)
                    c.drawCircle(px, py + sz * 0.42f, sz * 0.28f, fillP)
                }
                else -> {
                    val sz = pt.size * s
                    drawSoftEllipse(c, px, py, sz, sz, argb((al * 235).toInt(), 255, 236, 132))
                }
            }
        }
    }

    fun drawWorldPawTrail(c: Canvas, trail: List<CatPawPrint>, s: Float) {
        if (trail.isEmpty()) return
        fillP.shader = null
        for (pr in trail) {
            if (pr.alpha <= 0.02f) continue
            val a = (pr.alpha * 115f).toInt().coerceIn(0, 130)
            val px = pr.dx
            val py = pr.dy
            fillP.color = argb(a, 240, 224, 232)
            tmpRect.set(px - 2.6f * s, py - 1.5f * s, px + 2.6f * s, py + 1.5f * s)
            c.drawOval(tmpRect, fillP)
            c.drawCircle(px - 2.4f * s, py - 2.5f * s, 0.9f * s, fillP)
            c.drawCircle(px, py - 3.1f * s, 0.9f * s, fillP)
            c.drawCircle(px + 2.4f * s, py - 2.5f * s, 0.9f * s, fillP)
        }
    }

    private fun drawPawTrail(c: Canvas, ax: Float, ay: Float, s: Float, trail: List<CatPawPrint>) {
        fillP.shader = null
        for (pr in trail) {
            if (pr.alpha <= 0.02f) continue
            val a = (pr.alpha * 115f).toInt().coerceIn(0, 130)
            val px = ax + pr.dx
            val py = ay + pr.dy
            fillP.color = argb(a, 240, 224, 232)
            tmpRect.set(px - 2.6f * s, py - 1.5f * s, px + 2.6f * s, py + 1.5f * s)
            c.drawOval(tmpRect, fillP)
            c.drawCircle(px - 2.4f * s, py - 2.5f * s, 0.9f * s, fillP)
            c.drawCircle(px, py - 3.1f * s, 0.9f * s, fillP)
            c.drawCircle(px + 2.4f * s, py - 2.5f * s, 0.9f * s, fillP)
        }
    }

    private fun drawMiniFloatingShelf(c: Canvas, ax: Float, ay: Float, s: Float, themeIdx: Int) {
        val sp = spotPalette(themeIdx)
        val w = 120f * s
        val h = 16.5f * s
        val topY = ay - 5.5f * s

        drawSoftEllipse(c, ax, ay + 12.5f * s, w * 0.44f, 4.8f * s, argb(56, 12, 10, 20))

        useShader(LinearGradient(ax, topY, ax, topY + h + 2.2f * s, withAlpha(sp.light, 245), withAlpha(sp.deep, 238), Shader.TileMode.CLAMP))
        tmpRect.set(ax - w * 0.5f, topY + 2.2f * s, ax + w * 0.5f, topY + h + 2.2f * s)
        c.drawRoundRect(tmpRect, 8.2f * s, 8.2f * s, fillP)

        useShader(LinearGradient(ax, topY, ax, topY + h * 0.66f, argb(242, 255, 252, 248), withAlpha(sp.light, 145), Shader.TileMode.CLAMP))
        tmpRect.set(ax - w * 0.45f, topY, ax + w * 0.45f, topY + h * 0.66f)
        c.drawRoundRect(tmpRect, 6.2f * s, 6.2f * s, fillP)
        fillP.shader = null

        strokeP.color = withAlpha(sp.deep, 92)
        strokeP.strokeWidth = 1.0f * s
        tmpRect.set(ax - w * 0.36f, topY + 3.2f * s, ax + w * 0.36f, topY + 11.2f * s)
        c.drawArc(tmpRect, 10f, 160f, false, strokeP)

        strokeP.color = argb(135, 255, 252, 248)
        c.drawLine(ax - w * 0.34f, topY + 1.8f * s, ax + w * 0.34f, topY + 1.8f * s, strokeP)

        fillP.color = withAlpha(sp.ribbon, 228)
        tmpRect.set(ax - w * 0.28f - 1.8f * s, topY + h * 0.50f - 1.6f * s, ax - w * 0.28f + 1.8f * s, topY + h * 0.50f + 1.6f * s)
        c.drawOval(tmpRect, fillP)
        tmpRect.set(ax + w * 0.28f - 1.8f * s, topY + h * 0.50f - 1.6f * s, ax + w * 0.28f + 1.8f * s, topY + h * 0.50f + 1.6f * s)
        c.drawOval(tmpRect, fillP)
    }

    private fun drawCozySpotUnderlay(c: Canvas, ax: Float, ay: Float, s: Float, inp: CatDrawState) {
        val al = inp.spotAlpha.coerceIn(0f, 1f)
        val a = (al * 238f).toInt()
        val sp = spotPalette(inp.spotThemeIdx)

        if (inp.pose == CatPose.SLEEP || inp.pose == CatPose.LOAF) {
            useShader(LinearGradient(ax, ay - 8.5f * s, ax, ay + 3.5f * s, withAlpha(sp.light, a), withAlpha(sp.deep, a), Shader.TileMode.CLAMP))
            tmpRect.set(ax - 35f * s, ay - 8.5f * s, ax + 35f * s, ay + 3.5f * s)
            c.drawRoundRect(tmpRect, 6f * s, 6f * s, fillP)
            fillP.shader = null
            strokeP.color = argb((al * 120).toInt(), 255, 252, 248)
            strokeP.strokeWidth = 1.1f * s
            c.drawLine(ax - 24f * s, ay - 6.8f * s, ax + 24f * s, ay - 6.8f * s, strokeP)
            fillP.color = withAlpha(sp.ribbon, (al * 225).toInt())
            tmpRect.set(ax - 37f * s, ay - 5.5f * s, ax - 21f * s, ay + 3.0f * s)
            c.drawRoundRect(tmpRect, 3.5f * s, 3.5f * s, fillP)
        } else {
            useShader(LinearGradient(ax - 32f * s, ay - 4.5f * s, ax + 32f * s, ay + 3.5f * s, withAlpha(sp.light, (al * 195).toInt()), withAlpha(sp.mid, (al * 195).toInt()), Shader.TileMode.CLAMP))
            tmpRect.set(ax - 32f * s, ay - 4.5f * s, ax + 32f * s, ay + 3.5f * s)
            c.drawOval(tmpRect, fillP)
            fillP.shader = null
            strokeP.color = argb((al * 115).toInt(), 255, 255, 255)
            strokeP.strokeWidth = 0.9f * s
            tmpRect.set(ax - 25f * s, ay - 3.0f * s, ax + 25f * s, ay + 2.0f * s)
            c.drawOval(tmpRect, strokeP)
        }

        val sideOff = (if (inp.pose == CatPose.SLEEP || inp.pose == CatPose.LOAF) 45f else 36f) * s
        val sideX = ax - inp.facing * sideOff
        val sway = sin(inp.time * 2.1f + inp.spotThemeIdx) * 1.4f * s
        fillP.shader = null
        when (inp.spotThemeIdx % 3) {
            0 -> {
                fillP.color = argb(a, 255, 248, 242)
                tmpRect.set(sideX - 5.5f * s, ay - 2.2f * s, sideX + 5.5f * s, ay + 0.8f * s)
                c.drawOval(tmpRect, fillP)
                fillP.color = withAlpha(sp.mid, a)
                tmpRect.set(sideX - 4.2f * s, ay - 9.2f * s, sideX + 4.2f * s, ay - 1.6f * s)
                c.drawRoundRect(tmpRect, 2.4f * s, 2.4f * s, fillP)
                val ph = (inp.time * 0.7f) % 1f
                strokeP.color = argb((al * sin(ph * PI.toFloat()) * 120).toInt(), 255, 252, 248)
                strokeP.strokeWidth = 1.1f * s
                c.drawLine(sideX, ay - 11f * s - ph * 6f * s, sideX + sin(inp.time * 2.8f) * 1.6f * s, ay - 15f * s - ph * 6f * s, strokeP)
            }
            1 -> {
                strokeP.color = argb(a, 96, 178, 126)
                strokeP.strokeWidth = 1.5f * s
                val spPath = Path().apply {
                    moveTo(sideX, ay - 1f * s)
                    cubicTo(sideX + sway * 0.4f, ay - 7f * s, sideX + sway, ay - 12f * s, sideX + sway * 1.2f, ay - 15f * s)
                }
                c.drawPath(spPath, strokeP)
                fillP.color = argb(a, 122, 204, 144)
                tmpRect.set(sideX - 4.8f * s + sway * 0.4f, ay - 7.5f * s, sideX + sway * 0.4f, ay - 4.9f * s)
                c.drawOval(tmpRect, fillP)
                val fx = sideX + sway * 1.2f
                val fy = ay - 16f * s
                fillP.color = argb(a, 255, 252, 246)
                for (i in 0 until 5) {
                    val ang = i * PI.toFloat() * 2f / 5f
                    c.drawCircle(fx + cos(ang) * 2.6f * s, fy + sin(ang) * 2.6f * s, 1.9f * s, fillP)
                }
                fillP.color = argb(a, 255, 218, 92)
                c.drawCircle(fx, fy, 1.7f * s, fillP)
            }
            else -> {
                strokeP.color = withAlpha(sp.ribbon, (al * 185).toInt())
                strokeP.strokeWidth = 1.3f * s
                val th = Path().apply {
                    moveTo(sideX - 8f * s, ay - 1.8f * s)
                    cubicTo(sideX - 2f * s, ay - 6f * s, sideX + 4f * s, ay - 0.5f * s, sideX + 9f * s, ay - 2.6f * s)
                }
                c.drawPath(th, strokeP)
                fillP.color = withAlpha(sp.mid, a)
                tmpRect.set(sideX - 5.2f * s, ay - 10.2f * s, sideX + 5.2f * s, ay - 0.6f * s)
                c.drawOval(tmpRect, fillP)
                fillP.color = argb((al * 130).toInt(), 255, 250, 255)
                tmpRect.set(sideX - 3.0f * s, ay - 8.2f * s, sideX + 0.2f * s, ay - 6.0f * s)
                c.drawOval(tmpRect, fillP)
            }
        }
    }

    private fun drawDreamBubble(c: Canvas, ax: Float, ay: Float, s: Float, facing: Int, time: Float, alpha: Float, themeIdx: Int) {
        val bob = sin(time * 2.2f) * 2.2f * s
        val bx = ax + facing * 30f * s
        val by = ay - 46f * s + bob
        val a = (alpha * 208f).toInt().coerceIn(0, 255)
        val sp = spotPalette(themeIdx)

        fillP.shader = null
        fillP.color = argb(a, 250, 248, 255)
        tmpRect.set(bx - 14f * s, by - 9f * s, bx + 14f * s, by + 8f * s)
        c.drawOval(tmpRect, fillP)
        c.drawCircle(bx - 3.5f * s, by - 6f * s, 6.2f * s, fillP)
        c.drawCircle(bx + 4.5f * s, by - 6.5f * s, 6.2f * s, fillP)
        c.drawCircle(ax + facing * 19.2f * s, ay - 30.8f * s + bob * 0.5f, 2.2f * s, fillP)
        c.drawCircle(ax + facing * 24.9f * s, ay - 35.1f * s + bob * 0.7f, 2.9f * s, fillP)

        fillP.color = withAlpha(sp.ribbon, a)
        tmpRect.set(bx - 5.5f * s, by - 3.5f * s, bx + 4.0f * s, by + 2.7f * s)
        c.drawOval(tmpRect, fillP)
        val tail = Path().apply {
            moveTo(bx + 3.2f * s, by - 0.4f * s)
            lineTo(bx + 7.2f * s, by - 3.2f * s)
            lineTo(bx + 7.2f * s, by + 2.4f * s); close()
        }
        c.drawPath(tail, fillP)
        fillP.color = argb(a, 255, 255, 255)
        c.drawCircle(bx - 2.4f * s, by - 0.8f * s, 0.8f * s, fillP)
    }

    fun drawProp(c: Canvas, kind: PropKind, anchorX: Float, anchorY: Float, s: Float, time: Float, wobbleDeg: Float = 0f, spinRad: Float = 0f) {
        c.save()
        c.translate(anchorX, anchorY)
        if (abs(wobbleDeg) > 0.01f) c.rotate(wobbleDeg)

        drawSoftEllipse(c, 0f, -1f * s, 19f * s, 4.5f * s, argb(68, 14, 14, 20))

        when (kind) {
            PropKind.CACTUS -> {
                useShader(LinearGradient(-12f * s, -15f * s, 12f * s, 0f, rgb(234, 146, 104), rgb(170, 84, 52), Shader.TileMode.CLAMP))
                val pot = Path().apply {
                    moveTo(-11f * s, -15f * s); lineTo(11f * s, -15f * s); lineTo(8.5f * s, -1f * s); lineTo(-8.5f * s, -1f * s); close()
                }
                c.drawPath(pot, fillP)
                useShader(LinearGradient(-13f * s, -19.5f * s, 13f * s, -14f * s, rgb(242, 162, 122), rgb(186, 96, 62), Shader.TileMode.CLAMP))
                tmpRect.set(-13f * s, -19.5f * s, 13f * s, -14f * s)
                c.drawRoundRect(tmpRect, 2.6f * s, 2.6f * s, fillP)
                useShader(LinearGradient(-8f * s, -39f * s, 8f * s, -17f * s, rgb(128, 214, 142), rgb(52, 130, 74), Shader.TileMode.CLAMP))
                tmpRect.set(-7.5f * s, -39f * s, 7.5f * s, -17f * s)
                c.drawRoundRect(tmpRect, 7.5f * s, 7.5f * s, fillP)
                tmpRect.set(5.2f * s, -31f * s, 13f * s, -21.8f * s)
                c.drawRoundRect(tmpRect, 3.8f * s, 3.8f * s, fillP)
                fillP.shader = null
                strokeP.color = argb(72, 38, 92, 52)
                strokeP.strokeWidth = 1.1f * s
                c.drawLine(-2.5f * s, -36f * s, -2.5f * s, -20f * s, strokeP)
                c.drawLine(2.5f * s, -36f * s, 2.5f * s, -20f * s, strokeP)
                fillP.color = argb(190, 240, 250, 216)
                c.drawCircle(-2.5f * s, -30.8f * s, 0.7f * s, fillP)
                c.drawCircle(2.5f * s, -25.8f * s, 0.7f * s, fillP)
                c.drawCircle(9.4f * s, -26.8f * s, 0.65f * s, fillP)
                useShader(LinearGradient(-5f * s, -45f * s, 5f * s, -38f * s, rgb(255, 168, 206), rgb(240, 106, 162), Shader.TileMode.CLAMP))
                tmpRect.set(-4.8f * s, -44.5f * s, 4.8f * s, -37.3f * s)
                c.drawOval(tmpRect, fillP)
                fillP.shader = null
                fillP.color = rgb(255, 228, 102)
                tmpRect.set(-2.2f * s, -42.5f * s, 2.2f * s, -38.5f * s)
                c.drawOval(tmpRect, fillP)
            }
            PropKind.COFFEE_CUP -> {
                for (i in 0..1) {
                    val ph = (time * 0.85f + i * 0.5f) % 1f
                    val sx = (-3f + i * 6f + sin(time * 2.5f + i * 2f) * 2.5f) * s
                    val sy = (-24f - ph * 18f) * s
                    strokeP.color = argb((sin(ph * PI.toFloat()) * 145).toInt(), 245, 248, 255)
                    strokeP.strokeWidth = 1.8f * s
                    tmpRect.set(sx - 2.5f * s, sy, sx + 2.5f * s, sy + 8f * s)
                    c.drawArc(tmpRect, 90f, 180f, false, strokeP)
                }
                useShader(LinearGradient(-15f * s, -3f * s, 15f * s, 0f, rgb(248, 244, 238), rgb(204, 196, 186), Shader.TileMode.CLAMP))
                tmpRect.set(-14.5f * s, -3.5f * s, 14.5f * s, 1.0f * s)
                c.drawOval(tmpRect, fillP)
                fillP.shader = null
                strokeP.color = rgb(238, 232, 224)
                strokeP.strokeWidth = 3.3f * s
                tmpRect.set(5.5f * s, -17.5f * s, 15.0f * s, -7.5f * s)
                c.drawArc(tmpRect, -90f, 180f, false, strokeP)
                useShader(LinearGradient(-11f * s, -20.5f * s, 10f * s, -1.5f * s, rgb(255, 253, 248), rgb(212, 204, 194), Shader.TileMode.CLAMP))
                tmpRect.set(-11f * s, -20.5f * s, 10f * s, -1.5f * s)
                c.drawRoundRect(tmpRect, 5.5f * s, 5.5f * s, fillP)
                fillP.shader = null
                fillP.color = argb(145, 255, 255, 255)
                tmpRect.set(-7.8f * s, -15.5f * s, -4.6f * s, -6.5f * s)
                c.drawOval(tmpRect, fillP)
                fillP.color = rgb(118, 74, 46)
                tmpRect.set(-8.5f * s, -22.2f * s, 7.5f * s, -17.4f * s)
                c.drawOval(tmpRect, fillP)
            }
            PropKind.YARN_BALL -> {
                c.translate(0f, -14f * s)
                c.rotate(spinRad * (180f / PI.toFloat()))
                val ball = Path().apply { addCircle(0f, 0f, 13.5f * s, Path.Direction.CW) }
                useShader(RadialGradient(-4f * s, -4f * s, 19f * s, rgb(255, 152, 178), rgb(196, 58, 88), Shader.TileMode.CLAMP))
                c.drawPath(ball, fillP)
                fillP.shader = null
                c.save()
                c.clipPath(ball)
                strokeP.color = argb(165, 255, 206, 220)
                strokeP.strokeWidth = 1.85f * s
                tmpRect.set(-15f * s, -8f * s, 15f * s, 8f * s)
                c.drawArc(tmpRect, 0f, 180f, false, strokeP)
                tmpRect.set(-10f * s, -15f * s, 10f * s, 15f * s)
                c.drawArc(tmpRect, -60f, 180f, false, strokeP)
                c.drawLine(-12f * s, -4f * s, 12f * s, 6f * s, strokeP)
                c.restore()
            }
            PropKind.FOOD_BOWL -> {
                useShader(LinearGradient(-12f * s, -17f * s, 12f * s, -10f * s, rgb(164, 108, 66), rgb(98, 58, 32), Shader.TileMode.CLAMP))
                tmpRect.set(-12f * s, -16f * s, 12f * s, -7f * s)
                c.drawOval(tmpRect, fillP)
                fillP.shader = null
                fillP.color = rgb(128, 78, 44)
                tmpRect.set(-8.5f * s, -15.5f * s, -4.3f * s, -12.5f * s); c.drawOval(tmpRect, fillP)
                tmpRect.set(-1.5f * s, -16.8f * s, 2.9f * s, -13.7f * s); c.drawOval(tmpRect, fillP)
                tmpRect.set(4.5f * s, -14.8f * s, 8.7f * s, -11.8f * s); c.drawOval(tmpRect, fillP)
                useShader(LinearGradient(-16f * s, -11f * s, 16f * s, -1f * s, rgb(136, 218, 242), rgb(68, 152, 188), Shader.TileMode.CLAMP))
                val bowl = Path().apply {
                    moveTo(-16f * s, -11f * s); lineTo(16f * s, -11f * s); lineTo(13f * s, -1f * s); lineTo(-13f * s, -1f * s); close()
                }
                c.drawPath(bowl, fillP)
                fillP.shader = null
                fillP.color = argb(110, 255, 255, 255)
                c.drawRect(-11f * s, -9.5f * s, -6.5f * s, -3.3f * s, fillP)
            }
            PropKind.MONSTERA_PLANT -> {
                val sw = sin(time * 1.4f) * 1.6f * s
                strokeP.color = rgb(52, 118, 70)
                strokeP.strokeWidth = 2.2f * s
                val stem = Path()
                stem.moveTo(-2f * s, -12f * s); stem.cubicTo(-5f * s, -18f * s, -7f * s + sw, -21f * s, -9.5f * s + sw, -23.5f * s); c.drawPath(stem, strokeP)
                stem.reset(); stem.moveTo(0f, -12f * s); stem.cubicTo(0.5f * s, -20f * s, 2f * s + sw, -25f * s, 3f * s + sw, -29.5f * s); c.drawPath(stem, strokeP)
                stem.reset(); stem.moveTo(2f * s, -12f * s); stem.cubicTo(6f * s, -17f * s, 8.5f * s - sw, -19.5f * s, 10f * s - sw, -21.5f * s); c.drawPath(stem, strokeP)

                useShader(LinearGradient(-10f * s, -14f * s, 10f * s, -1f * s, rgb(246, 238, 224), rgb(202, 190, 172), Shader.TileMode.CLAMP))
                val pot = Path().apply {
                    moveTo(-10f * s, -14f * s); lineTo(10f * s, -14f * s); lineTo(8f * s, -1f * s); lineTo(-8f * s, -1f * s); close()
                }
                c.drawPath(pot, fillP)
                fillP.shader = null
                fillP.color = rgb(104, 72, 50)
                tmpRect.set(-8.5f * s, -16f * s, 8.5f * s, -11.5f * s)
                c.drawOval(tmpRect, fillP)

                drawMonsteraLeaf(c, -10.5f * s + sw, -26.5f * s, 7.6f * s, -28f)
                drawMonsteraLeaf(c, 3.2f * s + sw, -32.0f * s, 8.8f * s, 8f)
                drawMonsteraLeaf(c, 11.2f * s - sw, -23.0f * s, 6.8f * s, 32f)
            }
            PropKind.DESK_LAMP -> {
                drawSoftEllipse(c, 0f, -24f * s, 38f * s, 34f * s, argb(110, 255, 218, 122))
                fillP.shader = null
                fillP.color = rgb(68, 70, 84)
                tmpRect.set(-11f * s, -5f * s, 11f * s, 0.5f * s)
                c.drawOval(tmpRect, fillP)
                c.drawRect(-1.9f * s, -26f * s, 1.9f * s, -4f * s, fillP)
                fillP.color = rgb(228, 186, 98)
                tmpRect.set(-3.5f * s, -23.5f * s, 3.5f * s, -20.5f * s)
                c.drawOval(tmpRect, fillP)
                useShader(LinearGradient(-14f * s, -38f * s, 14f * s, -22f * s, rgb(255, 244, 186), rgb(238, 192, 98), Shader.TileMode.CLAMP))
                val shade = Path().apply {
                    moveTo(-14f * s, -22f * s); lineTo(14f * s, -22f * s); lineTo(8.5f * s, -38f * s); lineTo(-8.5f * s, -38f * s); close()
                }
                c.drawPath(shade, fillP)
                fillP.shader = null
                fillP.color = rgb(255, 250, 214)
                tmpRect.set(-8.5f * s, -39.5f * s, 8.5f * s, -36.1f * s)
                c.drawOval(tmpRect, fillP)
            }
        }
        c.restore()
    }

    private fun drawMonsteraLeaf(c: Canvas, cx: Float, cy: Float, r: Float, rotDeg: Float) {
        c.save()
        c.translate(cx, cy)
        c.rotate(rotDeg)
        val leaf = Path()
        addClosedCardinalCurve(
            leaf, listOf(
                PointF(0f, r * 0.95f),
                PointF(-r * 0.95f, r * 0.30f),
                PointF(-r * 0.50f, r * 0.14f),
                PointF(-r * 1.00f, -r * 0.22f),
                PointF(-r * 0.45f, -r * 0.85f),
                PointF(0f, -r * 1.05f),
                PointF(r * 0.45f, -r * 0.85f),
                PointF(r * 1.00f, -r * 0.22f),
                PointF(r * 0.50f, r * 0.14f),
                PointF(r * 0.95f, r * 0.30f)
            ), 0.32f
        )
        useShader(LinearGradient(-r, -r, r, r, rgb(108, 206, 126), rgb(44, 126, 70), Shader.TileMode.CLAMP))
        c.drawPath(leaf, fillP)
        fillP.shader = null
        strokeP.color = argb(105, 194, 242, 186)
        strokeP.strokeWidth = max(0.8f, r * 0.10f)
        c.drawLine(0f, r * 0.72f, 0f, -r * 0.65f, strokeP)
        c.restore()
    }

    fun drawSeasonParticle(c: Canvas, x: Float, y: Float, size: Float, season: SeasonTheme, variant: Int, spin: Float, alpha: Float) {
        val a = (alpha * 255f).toInt().coerceIn(0, 255)
        if (a <= 4) return
        c.save()
        c.translate(x, y)
        c.rotate(spin)
        fillP.shader = null
        when (season) {
            SeasonTheme.WINTER -> {
                fillP.color = argb((a * 0.90f).toInt(), 242, 248, 255)
                c.drawCircle(0f, 0f, size * 0.52f, fillP)
                if (size > 5f) {
                    strokeP.color = argb((a * 0.68f).toInt(), 220, 236, 255)
                    strokeP.strokeWidth = 1.0f
                    c.drawLine(-size * 0.8f, 0f, size * 0.8f, 0f, strokeP)
                    c.drawLine(0f, -size * 0.8f, 0f, size * 0.8f, strokeP)
                }
            }
            SeasonTheme.SPRING -> {
                val col = when (variant % 3) {
                    1 -> argb(a, 255, 210, 226)
                    2 -> argb(a, 255, 180, 208)
                    else -> argb(a, 255, 228, 238)
                }
                fillP.color = col
                tmpRect.set(-size * 0.75f, -size * 0.42f, size * 0.75f, size * 0.42f)
                c.drawOval(tmpRect, fillP)
            }
            SeasonTheme.SUMMER -> {
                val glow = argb((a * 0.75f).toInt(), 255, 236, 122)
                drawSoftEllipse(c, 0f, 0f, size * 1.4f, size * 1.4f, glow)
                fillP.color = argb(a, 255, 252, 202)
                c.drawCircle(0f, 0f, size * 0.36f, fillP)
            }
            SeasonTheme.AUTUMN -> {
                val col = when (variant % 4) {
                    1 -> argb(a, 216, 86, 52)
                    2 -> argb(a, 240, 178, 56)
                    3 -> argb(a, 186, 98, 44)
                    else -> argb(a, 236, 128, 48)
                }
                fillP.color = col
                val leaf = Path().apply {
                    moveTo(-size * 0.85f, 0f)
                    cubicTo(-size * 0.25f, -size * 0.65f, size * 0.35f, -size * 0.55f, size * 0.90f, 0f)
                    cubicTo(size * 0.35f, size * 0.55f, -size * 0.25f, size * 0.65f, -size * 0.85f, 0f)
                    close()
                }
                c.drawPath(leaf, fillP)
            }
            else -> {}
        }
        c.restore()
    }
}
