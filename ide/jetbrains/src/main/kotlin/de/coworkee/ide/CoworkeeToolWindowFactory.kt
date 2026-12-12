package de.coworkee.ide

import com.intellij.ide.BrowserUtil
import com.intellij.openapi.Disposable
import com.intellij.openapi.application.ApplicationManager
import org.cef.browser.CefBrowser
import org.cef.browser.CefFrame
import org.cef.handler.CefLifeSpanHandlerAdapter
import org.cef.handler.CefRequestHandlerAdapter
import org.cef.network.CefRequest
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
            host.hasEnded -> note(CoworkeeBundle.message("host.stopped"), host.lastErrors.joinToString("\n"), restart = true)
            url != null -> show(url)
            else -> note(CoworkeeBundle.message("starting"), null, restart = false)
        }
    }

    private fun show(url: String) {
        if (shown == url) return
        shown = url
        host.pageShown = false
        if (!JBCefApp.isSupported()) {
            note(CoworkeeBundle.message("jcef.missing"), null, restart = false)
            return
        }
        val view = browser ?: JBCefBrowser().also {
            browser = it
            Disposer.register(this, it)
            guard(it)
        }
        val page = host.pendingPage
        host.pendingPage = null
        view.loadURL(if (page == null) url else Protocol.pageUrl(url, page))
        host.pageShown = true
        replace(view.component)
    }

    /** Links away from the host open in the system browser, the page's "Restart" restarts the host; nothing else loads here. */
    private fun guard(view: JBCefBrowser) {
        view.jbCefClient.addRequestHandler(object : CefRequestHandlerAdapter() {
            override fun onBeforeBrowse(browser: CefBrowser?, frame: CefFrame?, request: CefRequest?, userGesture: Boolean, isRedirect: Boolean): Boolean {
                val target = request?.url ?: return false
                val url = host.url
                return when {
                    target.startsWith("coworkee-ide://restart") -> {
                        ApplicationManager.getApplication().invokeLater { CliSetup.checkAndStart(project) }
                        true
                    }
                    Protocol.sameOrigin(target, url) || target.startsWith("devtools:") || target.startsWith("about:") -> false
                    else -> {
                        // nothing loads while no host runs; links away from a running host open in the browser
                        if (url != null && (target.startsWith("http://") || target.startsWith("https://"))) BrowserUtil.browse(target)
                        true
                    }
                }
            }
        }, view.cefBrowser)
        view.jbCefClient.addLifeSpanHandler(object : CefLifeSpanHandlerAdapter() {
            override fun onBeforePopup(browser: CefBrowser?, frame: CefFrame?, targetUrl: String?, targetFrameName: String?): Boolean {
                targetUrl?.let { BrowserUtil.browse(it) }
                return true
            }
        }, view.cefBrowser)
    }

    private fun note(text: String, details: String?, restart: Boolean) {
        shown = null
        host.pageShown = false
        val box = JPanel().apply {
            layout = BoxLayout(this, BoxLayout.Y_AXIS)
            border = JBUI.Borders.empty(16)
        }
        box.add(JBLabel(text))
        if (!details.isNullOrBlank()) {
            box.add(JBScrollPane(JTextArea(details).apply { isEditable = false; lineWrap = true }).apply { border = JBUI.Borders.emptyTop(8) })
        }
        val actions = JPanel(FlowLayout(FlowLayout.LEFT, 0, 8))
        if (restart) actions.add(JButton(CoworkeeBundle.message("restart")).apply { addActionListener { CliSetup.checkAndStart(project) } })
        host.url?.let { url -> actions.add(JButton(CoworkeeBundle.message("open.in.browser")).apply { addActionListener { BrowserUtil.browse(url) } }) }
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
