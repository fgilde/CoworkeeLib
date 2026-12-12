package de.coworkee.ide

import com.intellij.ui.JBColor
import com.intellij.util.ui.JBUI
import com.intellij.util.ui.UIUtil
import java.awt.Color
import java.util.Locale

/** The colours and UI font of the current Rider theme, for the host's MudBlazor theme. */
object IdeTheme {
    fun current(): ThemeInfo {
        val font = UIUtil.getLabelFont()
        return ThemeInfo(
            dark = !JBColor.isBright(),
            accent = hex(JBUI.CurrentTheme.Focus.focusColor()),
            background = hex(UIUtil.getPanelBackground()),
            foreground = hex(UIUtil.getLabelForeground()),
            font = font.family,
            // Swing sizes are pixels at 72 dpi user space; the host takes points (1 pt = 4/3 px)
            fontSize = Math.round(font.size2D * 0.75 * 10) / 10.0,
        )
    }

    /** Rider's UI language; the host falls back to English when it does not have it. */
    fun language(): String = Locale.getDefault().language

    private fun hex(color: Color) = String.format("#%02x%02x%02x", color.red, color.green, color.blue)
}
