package de.coworkee.ide

import com.intellij.ide.BrowserUtil
import com.intellij.openapi.Disposable
import com.intellij.openapi.components.service
import com.intellij.openapi.project.DumbAware
import com.intellij.openapi.project.Project
import com.intellij.openapi.util.Disposer
import com.intellij.openapi.wm.ToolWindow
import com.intellij.openapi.wm.ToolWindowFactory
import com.intellij.ui.components.JBLabel
import com.intellij.ui.components.JBScrollPane
import com.intellij.ui.content.ContentFactory
import com.intellij.ui.jcef.JBCefApp
import com.intellij.ui.jcef.JBCefBrowser
import com.intellij.util.ui.JBUI
import java.awt.BorderLayout
import java.awt.FlowLayout
import java.nio.file.Path
import javax.swing.BoxLayout
import javax.swing.JButton
import javax.swing.JPanel
import javax.swing.JTextArea

/** The "Coworkee" tool window, only in Coworkee solutions. */
class CoworkeeToolWindowFactory : ToolWindowFactory, DumbAware {
    override fun shouldBeAvailable(project: Project): Boolean = CoworkeeSolution.isCoworkee(project.basePath?.let { Path.of(it) })

    override fun createToolWindowContent(project: Project, toolWindow: ToolWindow) {
        val panel = CoworkeePanel(project)
        val content = ContentFactory.getInstance().createContent(panel, "", false)
        content.setDisposer(panel)
        toolWindow.contentManager.addContent(content)
    }
}

/** The host's page in JCEF, or a panel that says why not (starting, host ended, JCEF off): never blank. */
private class CoworkeePanel(private val project: Project) : JPanel(BorderLayout()), Disposable {
    private val host = project.service<CoworkeeHost>()
    private var browser: JBCefBrowser? = null
    private var shown: String? = null
    private val listener: (HostMessage?) -> Unit = { refresh() }

    init {
        host.listeners.add(listener)
        refresh()
    }

    private fun refresh() {
        val url = host.url
        when {
            host.hasEnded -> note("Coworkee stopped. Restart it, or look at its last messages below.", host.lastErrors.joinToString("\n"), restart = true)
            url != null -> show(url)
            else -> note("Starting Coworkee…", null, restart = false)
        }
    }

    private fun show(url: String) {
        if (shown == url) return
        shown = url
        if (!JBCefApp.isSupported()) {
            note("The embedded browser (JCEF) is not available in this IDE. Open Coworkee in the browser instead.", null, restart = false)
            return
        }
        val view = browser ?: JBCefBrowser().also {
            browser = it
            Disposer.register(this, it)
        }
        view.loadURL(url)
        replace(view.component)
    }

    private fun note(text: String, details: String?, restart: Boolean) {
        shown = null
        val box = JPanel().apply {
            layout = BoxLayout(this, BoxLayout.Y_AXIS)
            border = JBUI.Borders.empty(16)
        }
        box.add(JBLabel(text))
        if (!details.isNullOrBlank()) {
            box.add(JBScrollPane(JTextArea(details).apply { isEditable = false; lineWrap = true }).apply { border = JBUI.Borders.emptyTop(8) })
        }
        val actions = JPanel(FlowLayout(FlowLayout.LEFT, 0, 8))
        if (restart) actions.add(JButton("Restart").apply { addActionListener { host.start(); refresh() } })
        host.url?.let { url -> actions.add(JButton("Open in browser").apply { addActionListener { BrowserUtil.browse(url) } }) }
        box.add(actions)
        replace(box)
    }

    private fun replace(component: java.awt.Component) {
        removeAll()
        add(component, BorderLayout.CENTER)
        revalidate()
        repaint()
    }

    override fun dispose() {
        host.listeners.remove(listener)
    }
}
