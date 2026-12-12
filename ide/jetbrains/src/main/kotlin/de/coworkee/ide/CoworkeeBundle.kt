package de.coworkee.ide

import com.intellij.DynamicBundle
import org.jetbrains.annotations.PropertyKey

private const val BUNDLE = "messages.CoworkeeBundle"

/** The plugin's own texts (notifications, actions, the fallback panel) in the eight languages of Coworkee Studio. */
object CoworkeeBundle : DynamicBundle(BUNDLE) {
    fun message(@PropertyKey(resourceBundle = BUNDLE) key: String, vararg params: Any): String = getMessage(key, *params)
}
