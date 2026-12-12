import org.jetbrains.intellij.platform.gradle.IntelliJPlatformType

plugins {
    id("java")
    id("org.jetbrains.kotlin.jvm") version "2.0.21"
    id("org.jetbrains.intellij.platform") version "2.3.0"
}

group = "de.coworkee"
version = providers.gradleProperty("pluginVersion").get()

repositories {
    mavenCentral()
    intellijPlatform {
        defaultRepositories()
    }
}

dependencies {
    intellijPlatform {
        rider("2024.3.6", useInstaller = false)
    }
    testImplementation("junit:junit:4.13.2")
}

kotlin {
    jvmToolchain(21)
}

intellijPlatform {
    pluginConfiguration {
        id.set("de.coworkee.ide")
        name.set("Coworkee")
        version.set(project.version.toString())
        ideaVersion {
            sinceBuild.set("243")
            untilBuild.set(provider { null })
        }
    }
    buildSearchableOptions.set(false)
    pluginVerification {
        ides {
            ide(IntelliJPlatformType.Rider, "2024.3.6")
            recommended()
        }
    }
    publishing {
        token.set(System.getenv("JETBRAINS_MARKETPLACE_TOKEN") ?: "")
    }
}

// the sandbox Rider of runIde: a local install when RIDER_LOCAL points at one (faster than the download, newest Rider)
val riderLocal = providers.environmentVariable("RIDER_LOCAL")
if (riderLocal.isPresent) {
    val runLocal by intellijPlatformTesting.runIde.registering {
        localPath.set(file(riderLocal.get()))
        task {
            // a sandbox without first-run dialogs; RIDER_OPEN opens a solution right away
            jvmArgs("-Didea.trust.all.projects=true", "-Djb.consents.confirmation.enabled=false", "-Djb.privacy.policy.text=<!--999.999-->")
            providers.environmentVariable("RIDER_OPEN").orNull?.let { args(it) }
        }
    }
}
