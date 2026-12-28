package com.patidesk.app

import android.content.Context
import android.os.Build
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

data class OverlayDiag(
    val running: Boolean = false,
    val actualLayerType: Int = 0,
    val bubbleMode: Boolean = false,
    val catNotTouchable: Boolean = true,
    val viewAlpha: Float = 1f,
    val lpAlpha: Float = 1f,
    val maxObscuring: Float = 1f,
    val lastError: String = ""
)

enum class CatBreed(val label: String) {
    ORANGE_TABBY("Turuncu Tekir"),
    TUXEDO("Smokin"),
    VOID_BLACK("Siyah Kedi"),
    SNOW_WHITE("Kar Beyaz"),
    CALICO("Kaliko"),
    SILVER_TABBY("Gri Tekir"),
    SIAMESE("Siyam")
}

enum class CatAccessory(val label: String) {
    NONE("Yok"),
    RED_BOW("Papyon"),
    GOLD_BELL("Tasma"),
    BLUE_BANDANA("Fular"),
    PARTY_HAT("Şapka"),
    TINY_GLASSES("Gözlük"),
    PINK_FLOWER("Çiçek")
}

enum class BehaviorMode(val label: String) {
    AUTONOMOUS("Doğal Gezinti"),
    TOUCH_FOLLOW("Dokunma Takip"),
    COZY_SLEEP("Sakin / Uyku")
}

enum class PropKind(val label: String) {
    CACTUS("Kaktüs"),
    COFFEE_CUP("Kahve Fincanı"),
    YARN_BALL("Yün Yumağı"),
    FOOD_BOWL("Mama Kabı"),
    MONSTERA_PLANT("Monstera"),
    DESK_LAMP("Gece Lambası")
}

enum class SeasonTheme(val label: String, val shortLabel: String) {
    OFF("Kapalı (Efekt Yok)", "Kapalı"),
    AUTO("Otomatik", "Otomatik"),
    WINTER("Kış — Kar", "Kış"),
    SPRING("İlkbahar — Çiçek", "İlkbahar"),
    SUMMER("Yaz — Ateş Böceği", "Yaz"),
    AUTUMN("Sonbahar — Yaprak", "Sonbahar")
}

enum class CatSoundPack(val label: String) {
    MIXED("Karışık"),
    KITTEN("Minik Yavru"),
    CLASSIC("Klasik"),
    CHIRP("Mırıl / Trill"),
    CHONK("Kalın & Sakin"),
    SLEEPY("Uykulu Kadife"),
    MUSICAL("Melodik Lo-Fi"),
    CURIOUS("Meraklı Mır?")
}

enum class AppColorTheme(val label: String) {
    LAVENDER("Lavanta & Nane"),
    SAKURA("Sakura & Altın"),
    OCEAN("Okyanus & Kehribar"),
    FOREST("Orman & Bal"),
    SKY("Gökyüzü & Şeftali"),
    AMBER("Kehribar & Adaçayı")
}

enum class CatPose {
    IDLE, SIT, WALK, LOAF, SLEEP, STRETCH, PETTED, GRABBED,
    JUMP, FALL, CHASE, NIBBLE, PANIC, CLIMB
}

data class CatProfile(
    val name: String,
    val breed: CatBreed,
    val accessory: CatAccessory
)

data class PatiConfig(
    val cats: List<CatProfile> = defaultCats(),
    val activeCatCount: Int = 1,
    val editingCatIdx: Int = 0,
    val scalePct: Int = 105,
    val speedPct: Int = 100,
    val opacityPct: Int = 100,
    val behaviorMode: BehaviorMode = BehaviorMode.AUTONOMOUS,
    val catsPlayTogether: Boolean = true,
    val restRatioPct: Int = 60,
    val durationPreset: Int = 2, // 0=Kısa, 1=Normal, 2=Uzun, 3=Çok Uzun
    val edgePreferencePct: Int = 75,
    val showCushion: Boolean = true,
    val enableCozySpots: Boolean = true,
    val showShadow: Boolean = true,
    val showName: Boolean = false,
    val season: SeasonTheme = SeasonTheme.AUTO,
    val seasonIntensity: Int = 0, // 0=Hafif, 1=Normal, 2=Yoğun (tablet battery-friendly default)
    val enableCactus: Boolean = true,
    val enableCoffee: Boolean = true,
    val enableYarn: Boolean = true,
    val enableFoodBowl: Boolean = false,
    val enablePlant: Boolean = false,
    val enableDeskLamp: Boolean = false,
    val propGravity: Boolean = false,
    val lockProps: Boolean = false,
    val soundEnabled: Boolean = true,
    val ambientSound: Boolean = true,
    val ambientFreqPreset: Int = 1, // 0=Sık (15-35s), 1=Normal (35-90s), 2=Seyrek (90-180s)
    val soundVolumePct: Int = 55,
    val soundPack: CatSoundPack = CatSoundPack.MIXED,
    val theme: AppColorTheme = AppColorTheme.LAVENDER,
    val batterySaverFps: Boolean = true,
    val opaqueBubbleMode: Boolean = Build.VERSION.SDK_INT >= 31,
    val overlayRunning: Boolean = false
) {
    val activeCat: CatProfile
        get() = cats.getOrElse(editingCatIdx.coerceIn(0, 2)) { defaultCats()[0] }

    fun speedMultiplier(): Float = (speedPct / 100f).coerceIn(0.5f, 2.0f)

    fun durationMultiplier(): Float = when (durationPreset) {
        0 -> 0.6f
        1 -> 1.0f
        3 -> 3.0f
        else -> 1.8f
    }

    fun ambientRangeSec(): Pair<Float, Float> = when (ambientFreqPreset) {
        0 -> 15f to 35f
        2 -> 90f to 180f
        else -> 35f to 90f
    }

    fun isPropEnabled(kind: PropKind): Boolean = when (kind) {
        PropKind.CACTUS -> enableCactus
        PropKind.COFFEE_CUP -> enableCoffee
        PropKind.YARN_BALL -> enableYarn
        PropKind.FOOD_BOWL -> enableFoodBowl
        PropKind.MONSTERA_PLANT -> enablePlant
        PropKind.DESK_LAMP -> enableDeskLamp
    }

    fun withPropEnabled(kind: PropKind, enabled: Boolean): PatiConfig = when (kind) {
        PropKind.CACTUS -> copy(enableCactus = enabled)
        PropKind.COFFEE_CUP -> copy(enableCoffee = enabled)
        PropKind.YARN_BALL -> copy(enableYarn = enabled)
        PropKind.FOOD_BOWL -> copy(enableFoodBowl = enabled)
        PropKind.MONSTERA_PLANT -> copy(enablePlant = enabled)
        PropKind.DESK_LAMP -> copy(enableDeskLamp = enabled)
    }

    fun withCat(index: Int, transform: (CatProfile) -> CatProfile): PatiConfig {
        val list = normalizedCats().toMutableList()
        val i = index.coerceIn(0, 2)
        list[i] = transform(list[i]).let {
            it.copy(name = it.name.trim().ifBlank { defaultCats()[i].name }.take(18))
        }
        return copy(cats = list)
    }

    fun normalizedCats(): List<CatProfile> {
        val defs = defaultCats()
        return (0..2).map { i ->
            val src = cats.getOrNull(i) ?: defs[i]
            src.copy(name = src.name.ifBlank { defs[i].name }.take(18))
        }
    }

    fun normalized(): PatiConfig = copy(
        cats = normalizedCats(),
        activeCatCount = activeCatCount.coerceIn(1, 3),
        editingCatIdx = editingCatIdx.coerceIn(0, 2),
        scalePct = scalePct.coerceIn(55, 180),
        speedPct = speedPct.coerceIn(50, 200),
        opacityPct = opacityPct.coerceIn(55, 100),
        restRatioPct = restRatioPct.coerceIn(0, 100),
        durationPreset = durationPreset.coerceIn(0, 3),
        edgePreferencePct = edgePreferencePct.coerceIn(0, 100),
        seasonIntensity = seasonIntensity.coerceIn(0, 2),
        ambientFreqPreset = ambientFreqPreset.coerceIn(0, 2),
        soundVolumePct = soundVolumePct.coerceIn(5, 100)
    )

    companion object {
        fun defaultCats(): List<CatProfile> = listOf(
            CatProfile("Tarçın", CatBreed.ORANGE_TABBY, CatAccessory.GOLD_BELL),
            CatProfile("Bulut", CatBreed.SNOW_WHITE, CatAccessory.BLUE_BANDANA),
            CatProfile("Zeytin", CatBreed.TUXEDO, CatAccessory.RED_BOW)
        )

        val randomNames = listOf(
            "Tarçın", "Bulut", "Zeytin", "Pati", "Loki", "Mochi", "Mırmır",
            "Pamuk", "Gofret", "Biscuit", "Luna", "Şeker", "Duman", "Fındık", "Mia", "Sütlaç"
        )

        fun durationLabel(preset: Int): String = when (preset) {
            0 -> "Kısa"
            1 -> "Normal"
            3 -> "Çok Uzun"
            else -> "Uzun"
        }

        fun intensityLabel(level: Int): String = when (level) {
            0 -> "Hafif"
            2 -> "Yoğun"
            else -> "Normal"
        }

        fun ambientFreqLabel(preset: Int): String = when (preset) {
            0 -> "Sık"
            2 -> "Seyrek"
            else -> "Normal"
        }
    }
}

object PatiStore {
    private const val PREF = "patidesk_prefs"
    private val _config = MutableStateFlow(PatiConfig())
    val config: StateFlow<PatiConfig> = _config.asStateFlow()
    private val _diag = MutableStateFlow(OverlayDiag())
    val diag: StateFlow<OverlayDiag> = _diag.asStateFlow()

    fun setDiag(d: OverlayDiag) {
        _diag.value = d
    }

    @Volatile private var loaded = false

    fun load(ctx: Context): PatiConfig {
        if (loaded) return _config.value
        val sp = ctx.getSharedPreferences(PREF, Context.MODE_PRIVATE)
        val defs = PatiConfig.defaultCats()

        // Migrate v1 single-cat preferences cleanly into slot 0 if v2 keys are absent.
        val hasV2 = sp.contains("cat0_name")
        val cats = (0..2).map { i ->
            if (!hasV2 && i == 0) {
                CatProfile(
                    name = (sp.getString("catName", defs[0].name) ?: defs[0].name).ifBlank { defs[0].name },
                    breed = CatBreed.entries.getOrElse(sp.getInt("breed", defs[0].breed.ordinal)) { defs[0].breed },
                    accessory = CatAccessory.entries.getOrElse(sp.getInt("accessory", defs[0].accessory.ordinal)) { defs[0].accessory }
                )
            } else {
                CatProfile(
                    name = (sp.getString("cat${i}_name", defs[i].name) ?: defs[i].name).ifBlank { defs[i].name },
                    breed = CatBreed.entries.getOrElse(sp.getInt("cat${i}_breed", defs[i].breed.ordinal)) { defs[i].breed },
                    accessory = CatAccessory.entries.getOrElse(sp.getInt("cat${i}_acc", defs[i].accessory.ordinal)) { defs[i].accessory }
                )
            }
        }

        val forceSolidV3 = !sp.getBoolean("solid_opacity_v3", false)
        if (forceSolidV3) {
            sp.edit().putBoolean("solid_opacity_v3", true).putInt("opacityPct", 100).apply()
        }

        val c = PatiConfig(
            cats = cats,
            activeCatCount = sp.getInt("activeCatCount", 1),
            editingCatIdx = sp.getInt("editingCatIdx", 0),
            scalePct = sp.getInt("scalePct", 105),
            speedPct = sp.getInt("speedPct", 100),
            opacityPct = if (forceSolidV3) 100 else sp.getInt("opacityPct", 100),
            behaviorMode = BehaviorMode.entries.getOrElse(sp.getInt("behaviorMode", 0)) { BehaviorMode.AUTONOMOUS },
            catsPlayTogether = sp.getBoolean("catsPlayTogether", true),
            restRatioPct = sp.getInt("restRatioPct", 60),
            durationPreset = sp.getInt("durationPreset", 2),
            edgePreferencePct = sp.getInt("edgePreferencePct", 75),
            showCushion = sp.getBoolean("showCushion", true),
            enableCozySpots = sp.getBoolean("enableCozySpots", true),
            showShadow = sp.getBoolean("showShadow", true),
            showName = sp.getBoolean("showName", false),
            season = SeasonTheme.entries.getOrElse(sp.getInt("season", SeasonTheme.AUTO.ordinal)) { SeasonTheme.AUTO },
            seasonIntensity = sp.getInt("seasonIntensity", 0),
            enableCactus = sp.getBoolean("enableCactus", true),
            enableCoffee = sp.getBoolean("enableCoffee", true),
            enableYarn = sp.getBoolean("enableYarn", true),
            enableFoodBowl = sp.getBoolean("enableFoodBowl", false),
            enablePlant = sp.getBoolean("enablePlant", false),
            enableDeskLamp = sp.getBoolean("enableDeskLamp", false),
            propGravity = sp.getBoolean("propGravity", false),
            lockProps = sp.getBoolean("lockProps", false),
            soundEnabled = sp.getBoolean("soundEnabled", true),
            ambientSound = sp.getBoolean("ambientSound", true),
            ambientFreqPreset = sp.getInt("ambientFreqPreset", 1),
            soundVolumePct = sp.getInt("soundVolumePct", 55),
            soundPack = CatSoundPack.entries.getOrElse(sp.getInt("soundPack", 0)) { CatSoundPack.MIXED },
            theme = AppColorTheme.entries.getOrElse(sp.getInt("theme", 0)) { AppColorTheme.LAVENDER },
            batterySaverFps = sp.getBoolean("batterySaverFps", true),
            opaqueBubbleMode = sp.getBoolean("opaqueBubbleMode", Build.VERSION.SDK_INT >= 31),
            overlayRunning = false
        ).normalized()
        _config.value = c
        loaded = true
        return c
    }

    fun update(ctx: Context, transform: (PatiConfig) -> PatiConfig) {
        val next = transform(_config.value).normalized()
        _config.value = next
        val ed = ctx.getSharedPreferences(PREF, Context.MODE_PRIVATE).edit()
        next.cats.forEachIndexed { i, cat ->
            ed.putString("cat${i}_name", cat.name)
            ed.putInt("cat${i}_breed", cat.breed.ordinal)
            ed.putInt("cat${i}_acc", cat.accessory.ordinal)
        }
        ed.putInt("activeCatCount", next.activeCatCount)
            .putInt("editingCatIdx", next.editingCatIdx)
            .putInt("scalePct", next.scalePct)
            .putInt("speedPct", next.speedPct)
            .putInt("opacityPct", next.opacityPct)
            .putInt("behaviorMode", next.behaviorMode.ordinal)
            .putBoolean("catsPlayTogether", next.catsPlayTogether)
            .putInt("restRatioPct", next.restRatioPct)
            .putInt("durationPreset", next.durationPreset)
            .putInt("edgePreferencePct", next.edgePreferencePct)
            .putBoolean("showCushion", next.showCushion)
            .putBoolean("enableCozySpots", next.enableCozySpots)
            .putBoolean("showShadow", next.showShadow)
            .putBoolean("showName", next.showName)
            .putInt("season", next.season.ordinal)
            .putInt("seasonIntensity", next.seasonIntensity)
            .putBoolean("enableCactus", next.enableCactus)
            .putBoolean("enableCoffee", next.enableCoffee)
            .putBoolean("enableYarn", next.enableYarn)
            .putBoolean("enableFoodBowl", next.enableFoodBowl)
            .putBoolean("enablePlant", next.enablePlant)
            .putBoolean("enableDeskLamp", next.enableDeskLamp)
            .putBoolean("propGravity", next.propGravity)
            .putBoolean("lockProps", next.lockProps)
            .putBoolean("soundEnabled", next.soundEnabled)
            .putBoolean("ambientSound", next.ambientSound)
            .putInt("ambientFreqPreset", next.ambientFreqPreset)
            .putInt("soundVolumePct", next.soundVolumePct)
            .putInt("soundPack", next.soundPack.ordinal)
            .putInt("theme", next.theme.ordinal)
            .putBoolean("batterySaverFps", next.batterySaverFps)
            .putBoolean("opaqueBubbleMode", next.opaqueBubbleMode)
            .apply()
    }

    fun setOverlayRunning(running: Boolean) {
        _config.value = _config.value.copy(overlayRunning = running)
    }

    fun saveCushionSpot(ctx: Context, catIdx: Int, normX: Float, normY: Float, pinned: Boolean) {
        ctx.getSharedPreferences(PREF, Context.MODE_PRIVATE).edit()
            .putFloat("cushion${catIdx}_x", normX.coerceIn(0.06f, 0.94f))
            .putFloat("cushion${catIdx}_y", normY.coerceIn(0.12f, 0.92f))
            .putBoolean("cushion${catIdx}_on", pinned)
            .apply()
    }

    fun loadCushionSpot(ctx: Context, catIdx: Int): Triple<Float, Float, Boolean> {
        val sp = ctx.getSharedPreferences(PREF, Context.MODE_PRIVATE)
        return Triple(
            sp.getFloat("cushion${catIdx}_x", 0.5f).coerceIn(0.06f, 0.94f),
            sp.getFloat("cushion${catIdx}_y", 0.72f).coerceIn(0.12f, 0.92f),
            sp.getBoolean("cushion${catIdx}_on", false)
        )
    }

    fun savePropSpot(ctx: Context, kind: PropKind, normX: Float, normY: Float) {
        ctx.getSharedPreferences(PREF, Context.MODE_PRIVATE).edit()
            .putFloat("prop_${kind.name}_x", normX.coerceIn(0.05f, 0.95f))
            .putFloat("prop_${kind.name}_y", normY.coerceIn(0.10f, 0.94f))
            .apply()
    }

    fun loadPropSpot(ctx: Context, kind: PropKind): Pair<Float, Float>? {
        val sp = ctx.getSharedPreferences(PREF, Context.MODE_PRIVATE)
        if (!sp.contains("prop_${kind.name}_x")) return null
        return sp.getFloat("prop_${kind.name}_x", 0.5f).coerceIn(0.05f, 0.95f) to
            sp.getFloat("prop_${kind.name}_y", 0.90f).coerceIn(0.10f, 0.94f)
    }

    fun clearPropSpots(ctx: Context) {
        val ed = ctx.getSharedPreferences(PREF, Context.MODE_PRIVATE).edit()
        PropKind.entries.forEach {
            ed.remove("prop_${it.name}_x").remove("prop_${it.name}_y")
        }
        ed.apply()
    }
}
