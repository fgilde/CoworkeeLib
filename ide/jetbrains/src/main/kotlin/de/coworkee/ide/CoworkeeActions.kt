package de.coworkee.ide

import com.intellij.openapi.actionSystem.ActionUpdateThread
import com.intellij.openapi.actionSystem.AnActionEvent
import com.intellij.openapi.actionSystem.CommonDataKeys
import com.intellij.openapi.components.service
import com.intellij.openapi.project.DumbAwareAction
import java.nio.file.Path

/** The entries of the "Coworkee" context menu: each shows the tool window at its page; hidden outside Coworkee solutions. */
abstract class CoworkeePageAction : DumbAwareAction() {
    abstract fun page(e: AnActionEvent): String

    override fun getActionUpdateThread(): ActionUpdateThread = ActionUpdateThread.BGT

    override fun update(e: AnActionEvent) {
        e.presentation.isEnabledAndVisible = e.project?.service<CoworkeeHost>()?.isCoworkee == true
    }

    override fun actionPerformed(e: AnActionEvent) {
        val project = e.project ?: return
        CoworkeePages.show(project, page(e))
    }
}

class AddModuleAction : CoworkeePageAction() {
    override fun page(e: AnActionEvent) = "/modules/new"
}

class AddEntityAction : CoworkeePageAction() {
    override fun page(e: AnActionEvent): String {
        val base = e.project?.basePath ?: return "/entities/new"
        val file = e.getData(CommonDataKeys.VIRTUAL_FILE)?.let { it.fileSystem.getNioPath(it) } ?: return "/entities/new"
        val module = ContextTarget.moduleOf(file, Path.of(base), appName(Path.of(base)))
        return if (module == null) "/entities/new" else "/entities/new?module=" + java.net.URLEncoder.encode(module, Charsets.UTF_8)
    }

    /** The app's name: its solution file's (Shop.slnx -> Shop), else the folder's. */
    private fun appName(base: Path): String =
        base.toFile().listFiles { f -> f.name.endsWith(".slnx") || f.name.endsWith(".sln") }?.firstOrNull()?.nameWithoutExtension ?: base.fileName.toString()
}

class TextsAction : CoworkeePageAction() {
    override fun page(e: AnActionEvent) = "/texts"
}

class MigrationsAction : CoworkeePageAction() {
    override fun page(e: AnActionEvent) = "/migrations"
}
