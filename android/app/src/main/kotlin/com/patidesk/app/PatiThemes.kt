package com.patidesk.app

import androidx.compose.ui.graphics.Color

data class PatiPalette(
    val bgWindow: Color,
    val bgHeader: Color,
    val bgCard: Color,
    val bgControl: Color,
    val border: Color,
    val accent: Color,
    val accentText: Color,
    val accent2: Color,
    val textMain: Color,
    val textMuted: Color
)

fun paletteFor(theme: AppColorTheme): PatiPalette = when (theme) {
    AppColorTheme.SAKURA -> PatiPalette(
        bgWindow = Color(0xFF1D1A1D),
        bgHeader = Color(0xFF161316),
        bgCard = Color(0xFF282428),
        bgControl = Color(0xFF342F34),
        border = Color(0xFF544B54),
        accent = Color(0xFFF792B8),
        accentText = Color(0xFF1E1016),
        accent2 = Color(0xFFECC889),
        textMain = Color(0xFFF5F2F4),
        textMuted = Color(0xFFBAB2B8)
    )
    AppColorTheme.OCEAN -> PatiPalette(
        bgWindow = Color(0xFF151B21),
        bgHeader = Color(0xFF0F1419),
        bgCard = Color(0xFF1E2730),
        bgControl = Color(0xFF28333E),
        border = Color(0xFF425260),
        accent = Color(0xFF5CD4CA),
        accentText = Color(0xFF0C1A1A),
        accent2 = Color(0xFFF0BA72),
        textMain = Color(0xFFF0F4F6),
        textMuted = Color(0xFFAAB6C0)
    )
    AppColorTheme.FOREST -> PatiPalette(
        bgWindow = Color(0xFF171C19),
        bgHeader = Color(0xFF111513),
        bgCard = Color(0xFF212824),
        bgControl = Color(0xFF2B342F),
        border = Color(0xFF46524A),
        accent = Color(0xFF7FD19C),
        accentText = Color(0xFF0E1A12),
        accent2 = Color(0xFFE8BF73),
        textMain = Color(0xFFF1F5F2),
        textMuted = Color(0xFFAEB8B2)
    )
    AppColorTheme.SKY -> PatiPalette(
        bgWindow = Color(0xFF181B21),
        bgHeader = Color(0xFF121419),
        bgCard = Color(0xFF22262F),
        bgControl = Color(0xFF2C323E),
        border = Color(0xFF485060),
        accent = Color(0xFF6AB8FF),
        accentText = Color(0xFF0E1622),
        accent2 = Color(0xFFF2B872),
        textMain = Color(0xFFF2F4F8),
        textMuted = Color(0xFFAEB5C2)
    )
    AppColorTheme.AMBER -> PatiPalette(
        bgWindow = Color(0xFF1A1C21),
        bgHeader = Color(0xFF14161B),
        bgCard = Color(0xFF24272F),
        bgControl = Color(0xFF2F333D),
        border = Color(0xFF4C5260),
        accent = Color(0xFFF0A854),
        accentText = Color(0xFF1A140C),
        accent2 = Color(0xFF79B89B),
        textMain = Color(0xFFF2F3F5),
        textMuted = Color(0xFFB0B5C0)
    )
    AppColorTheme.LAVENDER -> PatiPalette(
        bgWindow = Color(0xFF1A1B22),
        bgHeader = Color(0xFF14151B),
        bgCard = Color(0xFF252732),
        bgControl = Color(0xFF303340),
        border = Color(0xFF4E5264),
        accent = Color(0xFFB794F6),
        accentText = Color(0xFF14121C),
        accent2 = Color(0xFF77D4B6),
        textMain = Color(0xFFF2F4F7),
        textMuted = Color(0xFFB0B6C2)
    )
}
