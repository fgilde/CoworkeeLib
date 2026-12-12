package de.coworkee.ide

import com.intellij.execution.configurations.GeneralCommandLine
import com.intellij.execution.process.OSProcessHandler
import com.intellij.execution.process.ProcessEvent
import com.intellij.execution.process.ProcessListener
import com.intellij.execution.process.ProcessOutputType
import com.intellij.openapi.Disposable
import com.intellij.openapi.application.ApplicationManager
import com.intellij.openapi.components.Service
import com.intellij.openapi.diagnostic.thisLogger
import com.intellij.openapi.project.Project
import com.intellij.openapi.util.Key
import java.nio.charset.StandardCharsets
import java.util.concurrent.CopyOnWriteArrayList

/** One `coworkee ide` per open Coworkee solution: started with the solution folder, Rider's pid and theme, ended by closing its stdin. */
@Service(Service.Level.PROJECT)
class CoworkeeHost(private val project: Project) : Disposable {
    @Volatile
    var url: String? = null
        private set

    @Volatile
    private var handler: OSProcessHandler? = null
    private val errors = ArrayDeque<String>()
    private val output = StringBuilder()

    /** Host messages (url, open, notify, ...) and `null` when the host ended; called on the EDT. */
    val listeners: MutableList<(HostMessage?) -> Unit> = CopyOnWriteArrayList()

    val isRunning: Boolean get() = handler?.isProcessTerminated == false

    /** The host ended or could not start (not: not started yet). */
    @Volatile
    var hasEnded = false
        private set

    /** Whether the project is a Coworkee solution (read once). */
    val isCoworkee: Boolean by lazy { CoworkeeSolution.isCoworkee(project.basePath?.let { java.nio.file.Path.of(it) }) }

    /** The app's Coworkee version and the newest one, as the host reported them (status bar). */
    @Volatile
    var appVersion: String? = null
        private set

    @Volatile
    var latestVersion: String? = null
        private set

    /** The tool window shows the host's page (navigate through the host), else the next load opens [pendingPage]. */
    @Volatile
    var pageShown = false

    @Volatile
    var pendingPage: String? = null

    /** Shows an app page (`/texts`): through the host when the page is up, else the tool window's next load opens it. */
    fun open(path: String) {
        if (pageShown && isRunning) send(Protocol.navigate(path)) else pendingPage = path
    }

    /** The last 50 lines of the host's stderr (or why it could not start). */
    val lastErrors: List<String> get() = synchronized(errors) { errors.toList() }

    /** Synchronized: two quick restarts on pooled threads would both pass [stop] and leave the first host running. */
    @Synchronized
    fun start() {
        stop()
        synchronized(errors) { errors.clear() }
        url = null
        hasEnded = false
        val base = project.basePath ?: return
        val cli = CliLocator.current()
        val theme = IdeTheme.current()
        val command = GeneralCommandLine(
            cli, "ide", "--solution", base, "--parent", ProcessHandle.current().pid().toString(),
            "--theme", if (theme.dark) "dark" else "light", "--accent", theme.accent, "--background", theme.background,
            "--foreground", theme.foreground, "--font", theme.font, "--font-size", theme.fontSize.toString(), "--lang", IdeTheme.language(),
        ).withWorkDirectory(base).withCharset(StandardCharsets.UTF_8)
        val started = try {
            OSProcessHandler(command)
        } catch (e: Exception) {
            error("$cli: ${e.message}")
            error(CoworkeeBundle.message("cli.missing"))
            notify(null)
            return
        }
        started.addProcessListener(object : ProcessListener {
            override fun onTextAvailable(event: ProcessEvent, outputType: Key<*>) {
                // a host that was replaced meanwhile says nothing more (its url would overwrite the current one)
                if (handler !== started) return
                when {
                    outputType == ProcessOutputType.STDOUT -> lines(event.text)
                    ProcessOutputType.isStderr(outputType) -> event.text.lines().filter { it.isNotBlank() }.forEach(::error)
                }
            }

            override fun processTerminated(event: ProcessEvent) {
                if (handler === started) notify(null)
            }
        })
        handler = started
        started.startNotify()
    }

    /** Sends one protocol line (theme, navigate); ignored while no host runs. */
    fun send(line: String) {
        val input = handler?.processInput ?: return
        try {
            input.write((line + "\n").toByteArray(StandardCharsets.UTF_8))
            input.flush()
        } catch (e: Exception) {
            thisLogger().debug("coworkee ide: send failed", e)
        }
    }

    /**
     * Closes the host's stdin (it ends itself) and returns at once (dispose and fail run on the EDT); a host still there after 3 seconds
     * is killed with its children (`coworkee run`, the app host).
     */
    @Synchronized
    fun stop() {
        val running = handler ?: return
        handler = null
        try {
            running.processInput?.close()
        } catch (e: Exception) {
            thisLogger().debug("coworkee ide: close failed", e)
        }
        ApplicationManager.getApplication().executeOnPooledThread {
            if (!running.waitFor(3000)) {
                running.process.toHandle().descendants().forEach { it.destroyForcibly() }
                running.destroyProcess()
            }
        }
    }

    override fun dispose() {
        stop()
        CoworkeeNotifications.forget(project)
    }

    /** Not started (the CLI check failed): the tool window shows the reason. */
    fun fail(reason: String) {
        stop()
        synchronized(errors) { errors.clear() }
        error(reason)
        notify(null)
    }

    /** Before a new check: the tool window says "Starting" again. */
    fun reset() {
        hasEnded = false
        notifyListeners(HostMessage.Unknown(""))
    }

    private fun lines(text: String) {
        val complete = synchronized(output) {
            output.append(text)
            val end = output.lastIndexOf("\n")
            if (end < 0) return
            val chunk = output.substring(0, end)
            output.delete(0, end + 1)
            chunk
        }
        for (line in complete.lines().map { it.trim() }.filter { it.isNotEmpty() }) {
            val message = Protocol.parse(line)
            if (message is HostMessage.Url) url = message.url
            if (message is HostMessage.Version) {
                appVersion = message.version
                latestVersion = message.latest
            }
            notify(message)
        }
    }

    private fun error(line: String) = synchronized(errors) {
        errors.addLast(line)
        while (errors.size > 50) errors.removeFirst()
    }

    private fun notify(message: HostMessage?) {
        if (message == null) hasEnded = true
        notifyListeners(message)
    }

    private fun notifyListeners(message: HostMessage?) =
        ApplicationManager.getApplication().invokeLater({ listeners.forEach { it(message) } }, project.disposed)
}
