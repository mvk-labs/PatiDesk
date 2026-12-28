package com.patidesk.app

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlin.math.abs

class PatiDeskUnitTest {

    @Test
    fun windowsParityEnumCounts() {
        assertEquals(7, CatBreed.entries.size)
        assertEquals(7, CatAccessory.entries.size)
        assertEquals(8, CatSoundPack.entries.size)
        assertEquals(6, AppColorTheme.entries.size)
        assertEquals(6, PropKind.entries.size)
        assertEquals(6, SeasonTheme.entries.size)
        assertEquals(3, BehaviorMode.entries.size)
    }

    @Test
    fun configNormalizationAndMultiCatIsolation() {
        val raw = PatiConfig(
            activeCatCount = 9,
            editingCatIdx = -2,
            scalePct = 300,
            speedPct = 10,
            opacityPct = 5,
            restRatioPct = 150,
            durationPreset = 99,
            edgePreferencePct = -10,
            seasonIntensity = 5,
            ambientFreqPreset = -1,
            soundVolumePct = 0
        ).normalized()

        assertEquals(3, raw.activeCatCount)
        assertEquals(0, raw.editingCatIdx)
        assertEquals(180, raw.scalePct)
        assertEquals(50, raw.speedPct)
        assertEquals(55, raw.opacityPct)
        assertEquals(100, raw.restRatioPct)
        assertEquals(3, raw.durationPreset)
        assertEquals(0, raw.edgePreferencePct)
        assertEquals(2, raw.seasonIntensity)
        assertEquals(0, raw.ambientFreqPreset)
        assertEquals(5, raw.soundVolumePct)

        val edited = raw.withCat(1) { it.copy(name = "  Pamuk  ", breed = CatBreed.SIAMESE, accessory = CatAccessory.PINK_FLOWER) }
        assertEquals("Tarçın", edited.cats[0].name)
        assertEquals("Pamuk", edited.cats[1].name)
        assertEquals(CatBreed.SIAMESE, edited.cats[1].breed)
        assertEquals(CatAccessory.PINK_FLOWER, edited.cats[1].accessory)
        assertEquals("Zeytin", edited.cats[2].name)

        val blankName = edited.withCat(2) { it.copy(name = "   ") }
        assertEquals("Zeytin", blankName.cats[2].name)

        var pCfg = PatiConfig()
        PropKind.entries.forEach { k ->
            pCfg = pCfg.withPropEnabled(k, true)
            assertTrue(pCfg.isPropEnabled(k))
            pCfg = pCfg.withPropEnabled(k, false)
            assertFalse(pCfg.isPropEnabled(k))
        }
    }

    @Test
    fun allThemesHaveDistinctBalancedColors() {
        AppColorTheme.entries.forEach { theme ->
            val pal = paletteFor(theme)
            assertTrue("accent should differ from bgWindow for $theme", pal.accent != pal.bgWindow)
            assertTrue("accent2 should differ from accent for $theme", pal.accent2 != pal.accent)
            assertTrue("textMain should differ from bgCard for $theme", pal.textMain != pal.bgCard)
        }
    }

    @Test
    fun seasonResolutionCoversAllMonths() {
        assertEquals(SeasonTheme.WINTER, CatSimLogic.resolveSeason(SeasonTheme.AUTO, 1))
        assertEquals(SeasonTheme.SPRING, CatSimLogic.resolveSeason(SeasonTheme.AUTO, 4))
        assertEquals(SeasonTheme.SUMMER, CatSimLogic.resolveSeason(SeasonTheme.AUTO, 7))
        assertEquals(SeasonTheme.AUTUMN, CatSimLogic.resolveSeason(SeasonTheme.AUTO, 10))
        assertEquals(SeasonTheme.OFF, CatSimLogic.resolveSeason(SeasonTheme.OFF, 12))
        assertEquals(SeasonTheme.SPRING, CatSimLogic.resolveSeason(SeasonTheme.SPRING, 12))
    }

    @Test
    fun simulatedPoseDistributionAndEdgeSteering() {
        val fullRest = PatiConfig(restRatioPct = 100)
        for (i in 0 until 200) {
            val roll = i / 200f
            val d = CatSimLogic.chooseNextPose(500f, 1, 1000f, fullRest, roll, 0.5f, 0.5f)
            assertTrue("rest=100 should only sleep/loaf, got ${d.pose}", d.pose == CatPose.SLEEP || d.pose == CatPose.LOAF)
        }

        val fullActive = PatiConfig(restRatioPct = 0, edgePreferencePct = 100)
        var walkCount = 0
        for (i in 0 until 200) {
            val roll = i / 200f
            val d = CatSimLogic.chooseNextPose(350f, 1, 1000f, fullActive, roll, 0.5f, 0.1f)
            assertTrue("rest=0 must not sleep/loaf, got ${d.pose}", d.pose != CatPose.SLEEP && d.pose != CatPose.LOAF)
            if (d.pose == CatPose.WALK) {
                walkCount++
                assertEquals("Cat on left half must steer left toward edge", -1, d.facing)
            }
        }
        assertTrue("Expected significant walking ratio", walkCount > 100)

        val rightSteer = CatSimLogic.chooseNextPose(650f, -1, 1000f, fullActive, 0.1f, 0.5f, 0.1f)
        assertEquals("Cat on right half must steer right toward edge", 1, rightSteer.facing)

        val cozy = PatiConfig(restRatioPct = 0, behaviorMode = BehaviorMode.COZY_SLEEP)
        val cd = CatSimLogic.chooseNextPose(500f, 1, 1000f, cozy, 0.2f, 0.5f, 0.5f)
        assertTrue(cd.pose == CatPose.SLEEP || cd.pose == CatPose.LOAF)
    }

    @Test
    fun simulatedPropPhysicsGravityAndYarnBounce() {
        // Static decorative prop stays put when gravity is OFF
        val cactus = PropSimState(PropKind.CACTUS, x = 200f, y = 250f)
        CatSimLogic.stepPropPhysics(cactus, 0.016f, floorY = 700f, minX = 40f, maxX = 960f, gravityOn = false, density = 1f)
        assertEquals(250f, cactus.y, 0.01f)

        // Drops to floor and triggers wobble when gravity is ON
        repeat(200) {
            CatSimLogic.stepPropPhysics(cactus, 0.016f, floorY = 700f, minX = 40f, maxX = 960f, gravityOn = true, density = 1f)
        }
        assertEquals(700f, cactus.y, 0.5f)

        // Yarn ball bounces, spins, clamps to walls, and settles peacefully
        val yarn = PropSimState(PropKind.YARN_BALL, x = 500f, y = 200f, vx = 420f, vy = -150f)
        var bouncedWall = false
        repeat(800) {
            CatSimLogic.stepPropPhysics(yarn, 0.016f, floorY = 700f, minX = 40f, maxX = 960f, gravityOn = false, density = 1f)
            if (yarn.x >= 959f || yarn.x <= 41f) bouncedWall = true
        }
        assertTrue("Yarn ball should hit side boundary during throw", bouncedWall)
        assertTrue("Yarn ball should spin while rolling", abs(yarn.spinRad) > 0.5f)
        assertEquals(700f, yarn.y, 0.5f)
        assertEquals(0f, yarn.vy, 1.0f)
        assertTrue("Yarn should settle slowly to rest", abs(yarn.vx) < 20f)
    }

    @Test
    fun batteryFrameCadenceIsOptimal() {
        assertEquals(0L, CatSimLogic.computeFrameDelayMs(screenOn = false, anyCatBusy = true, anyPropActive = true, seasonActive = true, batterySaverFps = true))
        assertEquals(95L, CatSimLogic.computeFrameDelayMs(screenOn = true, anyCatBusy = false, anyPropActive = false, seasonActive = false, batterySaverFps = true))
        assertEquals(48L, CatSimLogic.computeFrameDelayMs(screenOn = true, anyCatBusy = false, anyPropActive = false, seasonActive = true, batterySaverFps = true))
        assertEquals(16L, CatSimLogic.computeFrameDelayMs(screenOn = true, anyCatBusy = true, anyPropActive = false, seasonActive = false, batterySaverFps = true))
        assertEquals(33L, CatSimLogic.computeFrameDelayMs(screenOn = true, anyCatBusy = false, anyPropActive = false, seasonActive = false, batterySaverFps = false))
    }

    @Test
    fun allEightSoundPacksProduceAudibleNonClippingPcm() {
        val expectedLead = (CatVoiceEngine.SAMPLE_RATE * 50) / 1000
        CatSoundPack.entries.forEach { pack ->
            val pcm = CatVoiceEngine.synthesizeMeow(pack, volumePct = 55)
            assertTrue("PCM for $pack too short", pcm.size > expectedLead + 3000)
            var peak = 0
            for (s in pcm) {
                val a = abs(s.toInt())
                if (a > peak) peak = a
            }
            assertTrue("PCM for $pack should be audible (peak=$peak)", peak > 2500)
            assertTrue("PCM for $pack must not clip (peak=$peak)", peak < 32767)
        }
        val purr = CatVoiceEngine.synthesizePurr(CatSoundPack.MIXED, volumePct = 55)
        var purrPeak = 0
        for (s in purr) {
            val a = abs(s.toInt())
            if (a > purrPeak) purrPeak = a
        }
        assertTrue("Purr should be audible (peak=$purrPeak)", purrPeak > 2000)
        assertTrue("Purr must not clip (peak=$purrPeak)", purrPeak < 32767)
    }
}
