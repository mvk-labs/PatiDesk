package com.patidesk.app

import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import android.os.SystemClock
import android.util.Log
import java.util.concurrent.Executors
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.exp
import kotlin.math.max
import kotlin.math.min
import kotlin.math.pow
import kotlin.math.sin
import kotlin.random.Random

/**
 * Zero-asset, zero-idle-overhead PCM cat voice synthesizer ported from PatiDesk Windows.
 * Uses a single daemon executor and releases AudioTrack immediately after each clip.
 */
object CatVoiceEngine {
    const val SAMPLE_RATE = 22050
    private val exec = Executors.newSingleThreadExecutor { r ->
        Thread(r, "PatiDesk.Audio").apply { isDaemon = true }
    }
    @Volatile private var lastPlayMs = 0L
    private var lastVariant = -1

    fun playMeow(pack: CatSoundPack, volumePct: Int, pitchScale: Float = 1f, bypassCooldown: Boolean = false) {
        if (!canPlay(volumePct, if (bypassCooldown) 150L else 280L)) return
        val pcm = synthesizeMeow(pack, volumePct, pitchScale)
        playPcm(pcm)
    }

    fun playPurr(pack: CatSoundPack, volumePct: Int, bypassCooldown: Boolean = false) {
        if (!canPlay(volumePct, if (bypassCooldown) 180L else 480L)) return
        val pcm = synthesizePurr(pack, volumePct)
        playPcm(pcm)
    }

    fun playAmbient(pack: CatSoundPack, volumePct: Int, isResting: Boolean) {
        val softVol = (volumePct * 0.68f).toInt().coerceAtLeast(8)
        if (isResting) playPurr(pack, softVol)
        else if (Random.nextFloat() < 0.28f) playPurr(pack, softVol)
        else playMeow(pack, softVol, 0.95f + Random.nextFloat() * 0.12f)
    }

    /** Pure JVM synthesis (no AudioTrack/SystemClock) so JVM unit tests can inspect waveforms. */
    internal fun synthesizeMeow(pack: CatSoundPack, volumePct: Int, pitchScale: Float = 1f): ShortArray {
        val vol = volumePct.coerceIn(0, 100) / 100f
        val v = pickVariant(pack)
        val p = pitchScale * (0.93f + Random.nextFloat() * 0.14f)
        val dj = 0.90f + Random.nextFloat() * 0.20f
        return when (v) {
            0 -> buildFormantMeow(vol, p, 0.42f * dj, 0.08f)
            1 -> buildMewChirp(vol, p * 1.28f, 0.30f * dj)
            2 -> buildTrillChirp(vol, p * 1.08f, 0.44f * dj)
            3 -> buildFormantMeow(vol, p * 0.78f, 0.48f * dj, 0.12f)
            4 -> buildDoubleMew(vol, p * 1.15f)
            5 -> buildTrillChirp(vol, p * 0.95f, 0.38f * dj)
            6 -> buildVelvetSigh(vol, p * 0.92f, 0.56f * dj)
            7 -> buildMusicalChime(vol, p)
            else -> buildCurious(vol, p * 1.05f, 0.42f * dj)
        }
    }

    internal fun synthesizePurr(pack: CatSoundPack, volumePct: Int): ShortArray {
        val vol = volumePct.coerceIn(0, 100) / 100f
        val p = when (pack) {
            CatSoundPack.KITTEN -> 1.24f
            CatSoundPack.CHONK -> 0.85f
            else -> 0.94f + Random.nextFloat() * 0.14f
        }
        return buildPurr(vol, p)
    }

    private fun pickVariant(pack: CatSoundPack): Int = when (pack) {
        CatSoundPack.KITTEN -> if (Random.nextBoolean()) 1 else 4
        CatSoundPack.CLASSIC -> 0
        CatSoundPack.CHIRP -> if (Random.nextBoolean()) 2 else 5
        CatSoundPack.CHONK -> 3
        CatSoundPack.SLEEPY -> 6
        CatSoundPack.MUSICAL -> 7
        CatSoundPack.CURIOUS -> 8
        CatSoundPack.MIXED -> {
            var n: Int
            do { n = Random.nextInt(9) } while (n == lastVariant)
            lastVariant = n
            n
        }
    }

    private fun canPlay(vol: Int, cooldownMs: Long): Boolean {
        if (vol <= 0) return false
        val now = SystemClock.elapsedRealtime()
        if (now - lastPlayMs < cooldownMs) return false
        lastPlayMs = now
        return true
    }

    private fun playPcm(pcm: ShortArray) {
        if (pcm.isEmpty()) return
        exec.execute {
            var track: AudioTrack? = null
            try {
                val byteLen = pcm.size * 2
                val minBuf = AudioTrack.getMinBufferSize(
                    SAMPLE_RATE,
                    AudioFormat.CHANNEL_OUT_MONO,
                    AudioFormat.ENCODING_PCM_16BIT
                ).coerceAtLeast(4096)
                val bufSize = max(byteLen, minBuf)
                // Use USAGE_MEDIA (STREAM_MUSIC) instead of USAGE_ASSISTANCE_SONIFICATION (STREAM_SYSTEM),
                // because tablets often mute Touch/System sounds while Media volume is enabled!
                track = AudioTrack.Builder()
                    .setAudioAttributes(
                        AudioAttributes.Builder()
                            .setUsage(AudioAttributes.USAGE_MEDIA)
                            .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC)
                            .build()
                    )
                    .setAudioFormat(
                        AudioFormat.Builder()
                            .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                            .setSampleRate(SAMPLE_RATE)
                            .setChannelMask(AudioFormat.CHANNEL_OUT_MONO)
                            .build()
                    )
                    .setTransferMode(AudioTrack.MODE_STATIC)
                    .setBufferSizeInBytes(bufSize)
                    .build()

                // In MODE_STATIC, state right after build() is STATE_NO_STATIC_DATA (2) until write() runs!
                // Only STATE_UNINITIALIZED (0) indicates a creation failure.
                if (track.state == AudioTrack.STATE_UNINITIALIZED) {
                    Log.w("PatiDesk.Audio", "AudioTrack failed to initialize (state=${track.state})")
                    return@execute
                }
                track.setVolume(1.0f)
                val written = track.write(pcm, 0, pcm.size, AudioTrack.WRITE_BLOCKING)
                if (written <= 0) {
                    Log.w("PatiDesk.Audio", "AudioTrack write returned $written")
                    return@execute
                }
                track.play()
                Log.i("PatiDesk.Audio", "Playing ${pcm.size} samples (written=$written, state=${track.state})")
                Thread.sleep(((pcm.size * 1000L) / SAMPLE_RATE) + 60L)
                track.stop()
            } catch (t: Throwable) {
                Log.w("PatiDesk.Audio", "Audio playback failed", t)
            } finally {
                try { track?.release() } catch (_: Throwable) {}
            }
        }
    }

    private fun normalize(buf: DoubleArray, vol: Float, targetPeak: Float): ShortArray {
        var maxA = 0.0
        for (v in buf) {
            val a = abs(v)
            if (a > maxA) maxA = a
        }
        val lead = (SAMPLE_RATE * 50) / 1000
        val out = ShortArray(lead + buf.size)
        if (maxA > 1e-6 && vol > 0f) {
            val gain = ((targetPeak * vol).coerceIn(0f, 0.90f) * 32767.0) / maxA
            for (i in buf.indices) {
                out[lead + i] = (buf[i] * gain)
                    .coerceIn(Short.MIN_VALUE.toDouble(), Short.MAX_VALUE.toDouble())
                    .toInt().toShort()
            }
        }
        return out
    }

    private fun buildFormantMeow(vol: Float, pitch: Float, durSec: Float, breathy: Float): ShortArray {
        val n = (SAMPLE_RATE * durSec).toInt()
        val buf = DoubleArray(n)
        var phase = 0.0; var vibP = 0.0; var noise = 0.0
        for (i in 0 until n) {
            val t = i.toDouble() / n
            val env = sin(t.pow(0.58) * PI) * (1.0 - 0.10 * t)
            vibP += 2.0 * PI * 6.5 / SAMPLE_RATE
            val base = 490.0 + sin(t.pow(0.78) * PI) * 320.0 - t * 150.0
            phase += 2.0 * PI * ((base + sin(vibP) * 14.0 * sin(t * PI)) * pitch) / SAMPLE_RATE
            val op = sin(t * PI)
            val voice = sin(phase) * (0.58 - 0.10 * op) + sin(phase * 2.0) * (0.24 + 0.16 * op) + sin(phase * 3.0) * (0.08 + 0.12 * op * op)
            noise = noise * 0.80 + (Random.nextDouble() * 2.0 - 1.0) * 0.20
            buf[i] = (voice + noise * breathy) * env
        }
        return normalize(buf, vol, 0.82f)
    }

    private fun buildMewChirp(vol: Float, pitch: Float, durSec: Float): ShortArray {
        val n = (SAMPLE_RATE * durSec).toInt()
        val buf = DoubleArray(n)
        var phase = 0.0
        for (i in 0 until n) {
            val t = i.toDouble() / n
            val env = sin(t.pow(0.52) * PI)
            phase += 2.0 * PI * ((650.0 + sin(t * PI * 0.85) * 430.0) * pitch) / SAMPLE_RATE
            buf[i] = (sin(phase) * 0.72 + sin(phase * 2.0) * 0.22 + sin(phase * 3.0) * 0.06) * env
        }
        return normalize(buf, vol, 0.80f)
    }

    private fun buildTrillChirp(vol: Float, pitch: Float, durSec: Float): ShortArray {
        val n = (SAMPLE_RATE * durSec).toInt()
        val buf = DoubleArray(n)
        var phase = 0.0; var tp = 0.0
        for (i in 0 until n) {
            val t = i.toDouble() / n
            val env = sin(t.pow(0.60) * PI)
            tp += 2.0 * PI * 27.0 / SAMPLE_RATE
            val mod = 1.0 + 0.14 * sin(tp) * (1.0 - 0.50 * t)
            phase += 2.0 * PI * ((420.0 + t.pow(0.88) * 350.0) * mod * pitch) / SAMPLE_RATE
            buf[i] = (sin(phase) * 0.64 + sin(phase * 2.0) * 0.26 + sin(phase * 3.0) * 0.10) * (0.70 + 0.30 * sin(tp)) * env
        }
        return normalize(buf, vol, 0.82f)
    }

    private fun buildDoubleMew(vol: Float, pitch: Float): ShortArray {
        val n = (SAMPLE_RATE * 0.48f).toInt()
        val buf = DoubleArray(n)
        var phase = 0.0
        for (i in 0 until n) {
            val t = i.toDouble() / n
            var env = 0.0; var f = 600.0
            if (t < 0.38) {
                val u = t / 0.38; env = sin(u * PI) * 0.90; f = (560.0 + u * 270.0) * pitch
            } else if (t > 0.46) {
                val u = (t - 0.46) / 0.54; env = sin(u.pow(0.68) * PI); f = (640.0 + sin(u * PI) * 340.0 - u * 110.0) * pitch
            }
            phase += 2.0 * PI * f / SAMPLE_RATE
            buf[i] = (sin(phase) * 0.68 + sin(phase * 2.0) * 0.22 + sin(phase * 3.0) * 0.10) * env
        }
        return normalize(buf, vol, 0.82f)
    }

    private fun buildVelvetSigh(vol: Float, pitch: Float, durSec: Float): ShortArray {
        val n = (SAMPLE_RATE * durSec).toInt()
        val buf = DoubleArray(n)
        var phase = 0.0; var noise = 0.0
        for (i in 0 until n) {
            val t = i.toDouble() / n
            val env = sin(t.pow(0.48) * PI) * (1.0 - 0.18 * t)
            val f = (420.0 + 170.0 * sin(t * PI * 0.72) - 185.0 * t * t) * pitch
            phase += 2.0 * PI * f / SAMPLE_RATE
            noise = noise * 0.88 + (Random.nextDouble() * 2.0 - 1.0) * 0.12
            buf[i] = (sin(phase) * 0.74 + sin(phase * 2.0) * 0.18 * (1.0 - 0.5 * t) + noise * 0.16) * env
        }
        return normalize(buf, vol, 0.76f)
    }

    private fun buildMusicalChime(vol: Float, pitch: Float): ShortArray {
        val n = (SAMPLE_RATE * 0.56f).toInt()
        val buf = DoubleArray(n)
        var p1 = 0.0; var p2 = 0.0; var p3 = 0.0
        for (i in 0 until n) {
            val sec = i.toDouble() / SAMPLE_RATE
            var s = 0.0
            p1 += 2.0 * PI * (523.25 * pitch) / SAMPLE_RATE
            s += (sin(p1) * 0.75 + sin(p1 * 2.0) * 0.18) * exp(-sec * 6.5) * min(1.0, sec / 0.012)
            if (sec >= 0.11) {
                val u = sec - 0.11
                p2 += 2.0 * PI * (659.25 * pitch) / SAMPLE_RATE
                s += (sin(p2) * 0.72 + sin(p2 * 2.0) * 0.18) * exp(-u * 6.0) * min(1.0, u / 0.012)
            }
            if (sec >= 0.22) {
                val u = sec - 0.22
                p3 += 2.0 * PI * (783.99 * pitch) / SAMPLE_RATE
                s += (sin(p3) * 0.70 + sin(p3 * 2.0) * 0.16) * exp(-u * 5.2) * min(1.0, u / 0.014)
            }
            buf[i] = s
        }
        return normalize(buf, vol, 0.72f)
    }

    private fun buildCurious(vol: Float, pitch: Float, durSec: Float): ShortArray {
        val n = (SAMPLE_RATE * durSec).toInt()
        val buf = DoubleArray(n)
        var phase = 0.0; var tp = 0.0
        for (i in 0 until n) {
            val t = i.toDouble() / n
            val env = sin(t.pow(0.56) * PI)
            tp += 2.0 * PI * 24.0 / SAMPLE_RATE
            val trill = if (t < 0.45) (1.0 + 0.11 * sin(tp) * (1.0 - t / 0.45)) else 1.0
            phase += 2.0 * PI * ((370.0 + t.pow(1.35) * 460.0) * trill * pitch) / SAMPLE_RATE
            buf[i] = (sin(phase) * 0.66 + sin(phase * 2.0) * 0.24 + sin(phase * 3.0) * 0.08) * env
        }
        return normalize(buf, vol, 0.80f)
    }

    private fun buildPurr(vol: Float, pitch: Float): ShortArray {
        val n = (SAMPLE_RATE * 0.95f).toInt()
        val buf = DoubleArray(n)
        var phase = 0.0; var noise = 0.0
        for (i in 0 until n) {
            val t = i.toDouble() / n
            val breath = sin(t * PI).pow(0.72)
            val rumble = 0.38 + 0.62 * (0.5 + 0.5 * sin(2.0 * PI * 24.5 * (i.toDouble() / SAMPLE_RATE))).pow(0.85)
            phase += 2.0 * PI * ((118.0 + sin(t * 6.0) * 10.0) * pitch) / SAMPLE_RATE
            noise = noise * 0.82 + (Random.nextDouble() * 2.0 - 1.0) * 0.18
            buf[i] = (sin(phase) * 0.52 + sin(phase * 2.0) * 0.38 + sin(phase * 3.0) * 0.18 + noise * 0.28) * rumble * breath
        }
        return normalize(buf, vol, 0.72f)
    }
}
