package de.coworkee.ide

import com.intellij.execution.RunContentExecutor
import com.intellij.execution.configurations.GeneralCommandLine
import com.intellij.execution.process.OSProcessHandler
import com.intellij.execution.process.ProcessEvent
import com.intellij.execution.process.ProcessListener
import com.intellij.execution.util.ExecUtil
import com.intellij.ide.BrowserUtil
import com.intellij.notification.NotificationType
import com.intellij.openapi.application.ApplicationManager
import com.intellij.openapi.components.service
import com.intellij.openapi.project.Project
import java.nio.charset.StandardCharsets

/**
 * Before the host starts: is the .NET SDK there, is the CLI there and new enough. If not, a notification offers to install or update
 * it (the output runs in a Run tab), checks again and starts the host.
 */
object CliSetup {
    private const val ID = "cli"

    /** Checks on a pooled thread, then starts the host or notifies. */
    fun checkAndStart(project: Project) {
        val host = project.service<CoworkeeHost>()
        val base = project.basePath ?: return
        host.reset()
        ApplicationManager.getApplication().executeOnPooledThread {
            val dotnet = run(listOf("dotnet", "--version"), base)
            val cli = if (dotnet == null) null else run(listOf(CliLocator.current(), "--version"), base)
            val output = cli?.second ?: ""
            val state = CliCheck.evaluate(dotnet != null, cli?.first, output)
            ApplicationManager.getApplication().invokeLater({ react(project, state, CliCheck.parseVersion(output)?.joinToString(".")) }, project.disposed)
        }
    }

    private fun react(project: Project, state: CliState, version: String?) {
        val host = project.service<CoworkeeHost>()
        when (state) {
            CliState.OK -> {
                CoworkeeNotifications.close(project, ID)
                // starting a process is a slow operation: not on the EDT
                ApplicationManager.getApplication().executeOnPooledThread { host.start() }
            }
            CliState.NO_SDK -> fail(project, CoworkeeBundle.message("no.sdk"), CoworkeeBundle.message("download.sdk")) { BrowserUtil.browse(CliCheck.SDK_DOWNLOAD) }
            CliState.TOO_OLD -> fail(project, CoworkeeBundle.message("cli.tooOld", version ?: "?", CliCheck.MINIMUM), CoworkeeBundle.message("update")) { fix(project, state) }
            CliState.MISSING -> fail(project, CoworkeeBundle.message("cli.missing"), CoworkeeBundle.message("install")) { fix(project, state) }
        }
    }

    private fun fail(project: Project, text: String, label: String, action: () -> Unit) {
        project.service<CoworkeeHost>().fail(text)
        CoworkeeNotifications.show(project, ID, text, NotificationType.WARNING, label to action)
    }

    private fun fix(project: Project, state: CliState) {
        val base = project.basePath ?: return
        CoworkeeNotifications.show(project, ID, CoworkeeBundle.message("installing"), NotificationType.INFORMATION)
        val command = GeneralCommandLine(listOf("dotnet") + CliCheck.dotnetArgs(state)).withWorkDirectory(base)
            .withEnvironment("DOTNET_NOLOGO", "1").withCharset(StandardCharsets.UTF_8)
        val handler = try {
            OSProcessHandler(command)
        } catch (e: Exception) {
            CoworkeeNotifications.show(project, ID, CoworkeeBundle.message("install.failed") + "\n" + e.message, NotificationType.ERROR)
            return
        }
        handler.addProcessListener(object : ProcessListener {
            override fun processTerminated(event: ProcessEvent) {
                ApplicationManager.getApplication().invokeLater({
                    if (event.exitCode == 0) {
                        CoworkeeNotifications.show(project, ID, CoworkeeBundle.message("ready"), NotificationType.INFORMATION)
                        checkAndStart(project)
                    } else {
                        val label = CoworkeeBundle.message(if (state == CliState.TOO_OLD) "update" else "install")
                        CoworkeeNotifications.show(project, ID, CoworkeeBundle.message("install.failed"), NotificationType.ERROR, label to { fix(project, state) })
                    }
                }, project.disposed)
            }
        })
        RunContentExecutor(project, handler).withTitle("Coworkee CLI").withActivateToolWindow(true).run()
    }

    /** Exit code and output, null when the program could not start. */
    private fun run(command: List<String>, base: String): Pair<Int, String>? = try {
        val output = ExecUtil.execAndGetOutput(
            GeneralCommandLine(command).withWorkDirectory(base).withEnvironment("DOTNET_NOLOGO", "1").withCharset(StandardCharsets.UTF_8), 60_000,
        )
        if (output.isTimeout) null else output.exitCode to (output.stdout + "\n" + output.stderr)
    } catch (e: Exception) {
        null
    }
}
