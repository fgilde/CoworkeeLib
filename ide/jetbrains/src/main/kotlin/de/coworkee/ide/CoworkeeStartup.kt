package de.coworkee.ide

import com.intellij.ide.ui.LafManagerListener
import com.intellij.openapi.components.service
import com.intellij.openapi.project.Project
import com.intellij.openapi.startup.ProjectActivity
import java.nio.file.Path

/** Starts the host for a Coworkee solution; other solutions stay untouched (no host, no tool window). */
class CoworkeeStartup : ProjectActivity {
    override suspend fun execute(project: Project) {
        if (!CoworkeeSolution.isCoworkee(project.basePath?.let { Path.of(it) })) return
        val host = project.service<CoworkeeHost>()
        host.listeners.add { HostMessageHandler.handle(project, it) }
        CliSetup.checkAndStart(project)
        project.messageBus.connect(host).subscribe(LafManagerListener.TOPIC, LafManagerListener {
            host.send(Protocol.theme(IdeTheme.current()))
        })
    }
}
