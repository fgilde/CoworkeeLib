package de.coworkee.ide

import com.intellij.openapi.fileEditor.OpenFileDescriptor
import com.intellij.openapi.project.Project
import com.intellij.openapi.vfs.LocalFileSystem
import com.intellij.openapi.vfs.VfsUtil
import java.nio.file.Path

/** What the host asks of Rider (on the EDT): open a file, notify, refresh changed files, show the version. */
object HostMessageHandler {
    fun handle(project: Project, message: HostMessage?) {
        when (message) {
            is HostMessage.Open -> {
                val file = LocalFileSystem.getInstance().refreshAndFindFileByNioFile(Path.of(message.path)) ?: return
                OpenFileDescriptor(project, file, ((message.line ?: 1) - 1).coerceAtLeast(0), 0).navigate(true)
            }
            is HostMessage.Notify -> CoworkeeNotifications.show(project, "notify", message.text, CoworkeeNotifications.type(message.level))
            // Rider reloads changed projects and the solution file itself once the VFS knows them
            is HostMessage.ReloadSolution -> {
                val files = message.files.mapNotNull { LocalFileSystem.getInstance().refreshAndFindFileByNioFile(Path.of(it)) }
                if (files.isNotEmpty()) VfsUtil.markDirtyAndRefresh(true, false, false, *files.toTypedArray())
            }
            is HostMessage.Version -> CoworkeeStatusBarWidgetFactory.update(project)
            else -> {}
        }
    }
}
