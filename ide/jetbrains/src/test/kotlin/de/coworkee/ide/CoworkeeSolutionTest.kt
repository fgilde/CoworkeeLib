package de.coworkee.ide

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.io.File

class CoworkeeSolutionTest {
    @get:Rule
    val temp = TemporaryFolder()

    private fun write(relative: String, text: String) = File(temp.root, relative).apply { parentFile.mkdirs(); writeText(text) }

    @Test
    fun appJsonMarksIt() {
        write(".coworkee/app.json", "{}")
        assertTrue(CoworkeeSolution.isCoworkee(temp.root.toPath()))
    }

    @Test
    fun coworkeeVersionPropsMarksIt() {
        write("Directory.Packages.props", "<Project><PropertyGroup><CoworkeeVersion>0.1.56</CoworkeeVersion></PropertyGroup></Project>")
        assertTrue(CoworkeeSolution.isCoworkee(temp.root.toPath()))
    }

    @Test
    fun coworkeePackagesMarkIt() {
        write("Directory.Packages.props", "<Project><ItemGroup><PackageVersion Include=\"Coworkee.Core\" Version=\"1.0\" /></ItemGroup></Project>")
        assertTrue(CoworkeeSolution.isCoworkee(temp.root.toPath()))
    }

    @Test
    fun propsAboveCounts() {
        write("Directory.Packages.props", "<Project><PropertyGroup><CoworkeeVersion>0.1.56</CoworkeeVersion></PropertyGroup></Project>")
        assertTrue(CoworkeeSolution.isCoworkee(temp.newFolder("apps", "Shop").toPath()))
    }

    @Test
    fun otherSolutionsStaySilent() {
        write("other/Directory.Packages.props", "<Project><ItemGroup><PackageVersion Include=\"MudBlazor\" Version=\"9.0\" /></ItemGroup></Project>")
        assertFalse(CoworkeeSolution.isCoworkee(File(temp.root, "other").toPath()))
        assertFalse(CoworkeeSolution.isCoworkee(temp.newFolder("plain").toPath()))
        assertFalse(CoworkeeSolution.isCoworkee(null))
    }
}
