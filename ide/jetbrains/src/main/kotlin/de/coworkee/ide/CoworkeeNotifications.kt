package de.coworkee.ide

import com.intellij.notification.Notification
import com.intellij.notification.NotificationAction
import com.intellij.notification.NotificationGroupManager
import com.intellij.notification.NotificationType
import com.intellij.openapi.project.Project

/** Balloons of the "Coworkee" notification group; one per [id] (showing an id again replaces its balloon). */
object CoworkeeNotifications {
    private val shown = mutableMapOf<Pair<Project, String>, Notification>()

    fun show(project: Project, id: String, text: String, type: NotificationType, vararg actions: Pair<String, () -> Unit>) = synchronized(shown) {
        shown.remove(project to id)?.expire()
        val notification = NotificationGroupManager.getInstance().getNotificationGroup("Coworkee").createNotification(text, type)
        for ((label, run) in actions) notification.addAction(NotificationAction.createSimpleExpiring(label) { run() })
        shown[project to id] = notification
        notification.notify(project)
    }

    fun close(project: Project, id: String) = synchronized(shown) { shown.remove(project to id)?.expire() }

    /** The project closes: its balloons go and the map keeps no closed project. */
    fun forget(project: Project) = synchronized(shown) {
        shown.keys.filter { it.first == project }.forEach { shown.remove(it)?.expire() }
    }

    /** A host message's level (info, warning, error) as a notification type. */
    fun type(level: String): NotificationType = when (level) {
        "error" -> NotificationType.ERROR
        "warning" -> NotificationType.WARNING
        else -> NotificationType.INFORMATION
    }
}
