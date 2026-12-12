using Coworkee.Cli.Generation;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Coworkee.Cli.Tests;

public sealed class EditPlanTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_plan_writes_all_or_nothing()
    {
        using var app = GenerationTests.MinimalApp();
        var (first, second) = (app.File("src/A.cs"), app.File("src/B.cs"));
        File.WriteAllText(first, "a\r\n");
        File.WriteAllText(second, "b\n");
        var plan = new EditPlan(Solution.Find(app.Path));
        plan.Add(SiteEdit.Changed("src/A.cs", "x", "a2\n"));
        plan.Add(SiteEdit.Changed("src/B.cs", "y", "b2\n"));
        plan.Create("src/New/C.cs", "c\n");
        File.SetAttributes(second, FileAttributes.ReadOnly);
        try
        {
            await Should.ThrowAsync<UnauthorizedAccessException>(() => plan.WriteAsync(Ct));
        }
        finally
        {
            File.SetAttributes(second, FileAttributes.Normal);
        }

        File.ReadAllText(first).ShouldBe("a\r\n");
        File.ReadAllText(second).ShouldBe("b\n");
        Directory.Exists(Path.Combine(app.Path, "src/New")).ShouldBeFalse();

        await plan.WriteAsync(Ct);
        File.ReadAllText(first).ShouldBe("a2\r\n", "the file keeps its line ends");
        File.ReadAllText(second).ShouldBe("b2\n");
    }

    [Fact]
    public void Plan_lines_say_what_would_and_what_did_change()
    {
        using var app = GenerationTests.MinimalApp();
        File.WriteAllText(app.File("src/Shop.Orders/Domain/Order.cs"), "class Order;\n");
        File.WriteAllText(app.File("src/Shop.Orders/Old.cs"), "old\n");
        var plan = new EditPlan(Solution.Find(app.Path));
        plan.Add(SiteEdit.Changed("src/Shop.Orders/Domain/Order.cs", "property Note", "class Order { }\n"));
        plan.Add(SiteEdit.NotChanged("src/Shop.Web.Client/Pages/Orders/OrdersPage.razor", "page column", "not found"));
        plan.Add(SiteEdit.Changed("src/Shop.Orders/Domain/Order.cs", "nothing new", "class Order { }\n"));
        plan.Create("src/Shop.Orders/New.cs", "new\n");
        plan.Delete("src/Shop.Orders/Old.cs");

        plan.Lines(true).ShouldBe(
        [
            "would change src/Shop.Orders/Domain/Order.cs: property Note",
            "not changed src/Shop.Web.Client/Pages/Orders/OrdersPage.razor: page column: not found",
            "would create src/Shop.Orders/New.cs",
            "would delete src/Shop.Orders/Old.cs",
        ]);
        plan.Lines(false).ShouldBe(
        [
            "changed src/Shop.Orders/Domain/Order.cs: property Note",
            "not changed src/Shop.Web.Client/Pages/Orders/OrdersPage.razor: page column: not found",
            "created src/Shop.Orders/New.cs",
            "deleted src/Shop.Orders/Old.cs",
        ]);
        plan.Text("src/Shop.Orders/Domain/Order.cs").ShouldBe("class Order { }\n");
        plan.Text("src/Shop.Orders/Old.cs").ShouldBeNull();
        File.ReadAllText(Path.Combine(app.Path, "src/Shop.Orders/Domain/Order.cs")).ShouldBe("class Order;\n", "nothing is written before WriteAsync");
    }

    [Fact]
    public async Task A_deleted_folder_comes_back_when_deleting_fails()
    {
        using var app = GenerationTests.MinimalApp();
        File.WriteAllText(app.File("src/Shop.Orders/Order.cs"), "class Order;\n");
        var locked = app.File("src/Shop.Orders/Z/Locked.cs");
        var plan = new EditPlan(Solution.Find(app.Path));
        plan.DeleteFolder("src/Shop.Orders");
        using (Undeletable(locked))
        {
            await Should.ThrowAsync<UnauthorizedAccessException>(() => plan.WriteAsync(Ct));
        }

        File.ReadAllText(Path.Combine(app.Path, "src/Shop.Orders/Order.cs")).ShouldBe("class Order;\n");
        plan.Lines(true).ShouldBe(["would delete src/Shop.Orders"]);
    }

    [Fact]
    public async Task A_restore_brings_back_binary_files_byte_for_byte()
    {
        using var app = GenerationTests.MinimalApp();
        byte[] logo = [0x89, 0x50, 0x4E, 0x47, 0xFF, 0xFE, 0x00, 0xC3, 0x28, 0x0A];
        File.WriteAllBytes(app.File("src/Shop.Orders/A/logo.png"), logo);
        var locked = app.File("src/Shop.Orders/Z/Locked.cs");
        var plan = new EditPlan(Solution.Find(app.Path));
        plan.DeleteFolder("src/Shop.Orders");
        using (Undeletable(locked))
        {
            await Should.ThrowAsync<UnauthorizedAccessException>(() => plan.WriteAsync(Ct));
        }

        File.ReadAllBytes(Path.Combine(app.Path, "src/Shop.Orders/A/logo.png")).ShouldBe(logo);
    }

    [Fact]
    public async Task A_changed_file_keeps_its_bom_and_encoding()
    {
        using var app = GenerationTests.MinimalApp();
        var (utf8, utf16) = (app.File("src/Utf8.cs"), app.File("src/Utf16.cs"));
        File.WriteAllText(utf8, "// Grüße\n", new System.Text.UTF8Encoding(true));
        File.WriteAllText(utf16, "// Grüße\n", System.Text.Encoding.Unicode);
        var plan = new EditPlan(Solution.Find(app.Path));
        plan.Add(SiteEdit.Changed("src/Utf8.cs", "x", "// Grüße!\n"));
        plan.Add(SiteEdit.Changed("src/Utf16.cs", "x", "// Grüße!\n"));

        await plan.WriteAsync(Ct);

        File.ReadAllBytes(utf8).ShouldBe([.. new System.Text.UTF8Encoding(true).GetPreamble(), .. System.Text.Encoding.UTF8.GetBytes("// Grüße!\n")]);
        File.ReadAllBytes(utf16).ShouldBe([.. System.Text.Encoding.Unicode.GetPreamble(), .. System.Text.Encoding.Unicode.GetBytes("// Grüße!\n")]);
    }

    [Fact]
    public void A_site_with_two_matches_is_not_changed()
    {
        const string Text = "class A\n{\n    void M()\n    {\n        x();\n        x();\n        y();\n    }\n}\n";
        SiteEdit Statement(string? snippet, string name) => SourceSites.Apply("A.cs", "statement", Text,
            text => SourceSites.Statements(text, ((MethodDeclarationSyntax)SourceSites.Method(SourceSites.Parse(text), "A", "M").Method!).Body, s => s.ToString() == name + "();"), snippet, expected: true);

        Statement("        z();\n", "y").ShouldBe(SiteEdit.NotChanged("A.cs", "statement", "found 2 times"));
        Statement(null, "x").Reason.ShouldBe("found 2 times");
    }

    [Fact]
    public void Sites_add_replace_and_remove_lines_and_list_elements()
    {
        const string Text = "class A\n{\n    void M()\n    {\n        a();\n        b();\n    }\n\n    int[] L = [1, 2, 3];\n}\n";
        SiteEdit Statement(string? snippet, string name, bool expected = true) => SourceSites.Apply("A.cs", "s", Text,
            text => SourceSites.Statements(text, ((MethodDeclarationSyntax)SourceSites.Method(SourceSites.Parse(text), "A", "M").Method!).Body, s => s.ToString() == name + "();"), snippet, expected);
        SiteEdit Element(string? snippet, string value, bool expected = true) => SourceSites.Apply("A.cs", "e", Text, text =>
        {
            var list = SourceSites.Parse(text).DescendantNodes().OfType<CollectionExpressionSyntax>().Single();
            return SourceSites.List(list.Elements, e => e.ToString() == value, list.OpenBracketToken.Span.End);
        }, snippet, expected);

        Statement("        c();\n", "c", expected: false).Text!.ShouldContain("        b();\n        c();\n    }");
        Statement("        b(1);\n", "b").Text!.ShouldContain("        a();\n        b(1);\n    }");
        Statement(null, "a").Text!.ShouldContain("    {\n        b();\n    }");
        Statement(null, "c").Reason.ShouldBe("not found");
        Element("4", "4", expected: false).Text!.ShouldContain("[1, 2, 3, 4]");
        Element("9", "2").Text!.ShouldContain("[1, 9, 3]");
        Element(null, "1").Text!.ShouldContain("[2, 3]");
        Element(null, "3").Text!.ShouldContain("[1, 2]");
        SourceSites.Apply("A.cs", "e", "int[] L = [];\n", text =>
        {
            var list = SourceSites.Parse(text).DescendantNodes().OfType<CollectionExpressionSyntax>().Single();
            return SourceSites.List(list.Elements, _ => false, list.OpenBracketToken.Span.End);
        }, "1", expected: false).Text.ShouldBe("int[] L = [1];\n");
        SourceSites.Apply("A.cs", "e", null, _ => throw new InvalidOperationException(), "1", false).Reason.ShouldBe("file is missing");
    }

    // Windows refuses to delete a read-only file; Linux and macOS ignore that and refuse only when the folder is not writable
    private static IDisposable Undeletable(string file)
    {
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(file, FileAttributes.ReadOnly);
            return new Undo(() => File.SetAttributes(file, FileAttributes.Normal));
        }

        var folder = Path.GetDirectoryName(file)!;
        var mode = File.GetUnixFileMode(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return new Undo(() => File.SetUnixFileMode(folder, mode));
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
