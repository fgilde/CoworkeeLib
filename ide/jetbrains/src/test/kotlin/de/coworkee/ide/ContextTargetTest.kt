package de.coworkee.ide

import org.junit.Assert.assertEquals
import org.junit.Test
import java.nio.file.Path

class ContextTargetTest {
    private val root = Path.of("apps", "Shop").toAbsolutePath()

    private fun module(relative: String) = ContextTarget.moduleOf(Path.of(relative), root, "Shop")

    @Test
    fun theModuleComesFromTheSelectedPath() {
        assertEquals("Sales", module("src/Shop.Sales/Domain/Order.cs"))
        assertEquals("Sales", module("src/Shop.Contracts/Sales/OrderDto.cs"))
        assertEquals(null, module("src/Shop.Web.Client/Program.cs"))
        assertEquals(null, module("README.md"))
    }

    @Test
    fun projectsFoldersAndLibraries() {
        assertEquals("Sales", module("src/Shop.Sales"))
        assertEquals("Sales", module("src/Shop.Sales/Shop.Sales.csproj"))
        assertEquals("Crm", module("src/Shop.Contracts/Crm"))
        assertEquals(null, module("src/Shop.Contracts/Localization/de.json"))
        assertEquals(null, module("src/Shop.Contracts/IdsRequest.cs"))
        assertEquals(null, module("src/Shop.ServiceDefaults/Extensions.cs"))
        assertEquals(null, module("src/Shop.Widgets.Components/Tracking.razor"))
        assertEquals(null, module("src/Other.Sales/Domain/Order.cs"))
        assertEquals(null, ContextTarget.moduleOf(Path.of("elsewhere", "src", "Shop.Sales", "Order.cs").toAbsolutePath(), root, "Shop"))
    }

    @Test
    fun aPageOpensWithTheTokenOfTheFirstUrl() {
        assertEquals("http://127.0.0.1:5000/texts?token=abc", Protocol.pageUrl("http://127.0.0.1:5000/?token=abc", "/texts"))
        assertEquals("http://127.0.0.1:5000/entities/new?module=Sales&token=abc", Protocol.pageUrl("http://127.0.0.1:5000/?token=abc", "/entities/new?module=Sales"))
        assertEquals("http://127.0.0.1:5000/modules/new", Protocol.pageUrl("http://127.0.0.1:5000/", "modules/new"))
    }

    @Test
    fun theStatusBarShowsTheVersionAndANewerOne() {
        assertEquals("Coworkee", StatusText.of(null, "0.1.57") { "$it available" })
        assertEquals("Coworkee 0.1.56", StatusText.of("0.1.56", "0.1.56") { "$it available" })
        assertEquals("Coworkee 0.1.56 · 0.1.57 available", StatusText.of("0.1.56", "0.1.57") { "$it available" })
    }
}
