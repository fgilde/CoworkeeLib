using System.Text;
using Bunit;
using Coworkee.Ide.Pages;

namespace Coworkee.Ide.Tests;

public sealed class TextsPageTests : IdeTest
{
    private string Localization => Path.Combine(App.Path, "src", "Shop.Contracts", "Localization");

    [Fact]
    public void Saving_one_text_changes_only_its_line()
    {
        var path = Write("de.json", "{\r\n  \"Size\": \"Größe\",\r\n  \"Quote \\\"x\\\"\": \"Zitat \\\"x\\\"\",\r\n  \"Name\": \"Name\"\r\n}");
        var before = File.ReadAllBytes(path);

        var file = TextsFile.Read(path);
        file.Set("Name", "Bezeichnung");
        file.Save();

        var after = Encoding.UTF8.GetString(File.ReadAllBytes(path));
        after.ShouldBe(Encoding.UTF8.GetString(before).Replace("\"Name\": \"Name\"", "\"Name\": \"Bezeichnung\"", StringComparison.Ordinal));
        TextsFile.Read(path).Entries.ShouldBe([new("Size", "Größe"), new("Quote \"x\"", "Zitat \"x\""), new("Name", "Bezeichnung")]);
    }

    [Fact]
    public void A_new_key_is_appended_before_the_closing_brace()
    {
        var path = Write("de.json", "{\n    \"A\": \"a\"\n}\n");

        var file = TextsFile.Read(path);
        file.Set("Größe", "Größe \"neu\"");
        file.Set("B", "b");
        file.Save();

        File.ReadAllText(path).ShouldBe("{\n    \"A\": \"a\",\n    \"Größe\": \"Größe \\\"neu\\\"\",\n    \"B\": \"b\"\n}\n");
    }

    [Fact]
    public void Escaped_files_stay_escaped_and_the_byte_order_mark_stays()
    {
        var path = Path.Combine(Localization, "fr.json");
        Directory.CreateDirectory(Localization);
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("{\n  \"Size\": \"Gr\\u00f6\\u00dfe\"\n}")]);

        var file = TextsFile.Read(path);
        file.Set("New", "été");
        file.Save();

        var bytes = File.ReadAllBytes(path);
        bytes[..3].ShouldBe(new byte[] { 0xEF, 0xBB, 0xBF });
        Encoding.UTF8.GetString(bytes[3..]).ShouldBe("{\n  \"Size\": \"Gr\\u00f6\\u00dfe\",\n  \"New\": \"\\u00E9t\\u00E9\"\n}");
    }

    [Fact]
    public void An_empty_file_gets_its_first_text()
    {
        var path = Write("it.json", "{}");

        var file = TextsFile.Read(path);
        file.Set("A", "a");
        file.Save();

        TextsFile.Read(path).Entries.ShouldBe([new("A", "a")]);
    }

    [Fact]
    public void The_table_unions_file_keys_and_keys_used_in_the_client()
    {
        Write("de.json", """{"A":"a"}""");
        Write("fr.json", "{}");
        var page = Path.Combine(App.Path, "src", "Shop.Web.Client", "Pages", "Orders.razor");
        Directory.CreateDirectory(Path.GetDirectoryName(page)!);
        File.WriteAllText(page, "<h1>@L[\"B\"]</h1> @L[\"Say \\\"hi\\\"\"]");

        var rows = TextTable.Load(App.Path, "Shop");

        rows.Select(r => r.Key).ShouldBe(["A", "B", "Say \"hi\""]);
        rows[0].Values.ShouldBe(new Dictionary<string, string?> { ["de"] = "a", ["fr"] = null });
        rows[1].Values.ShouldBe(new Dictionary<string, string?> { ["de"] = null, ["fr"] = null });
    }

    [Fact]
    public void A_key_twice_in_a_hand_edited_file_still_opens_the_table()
    {
        Write("de.json", """{"A":"first","A":"second"}""");

        TextTable.Load(App.Path, "Shop").ShouldHaveSingleItem().Values["de"].ShouldBe("second");
    }

    [Fact]
    public void Missing_only_filters_the_rows()
    {
        Write("de.json", """{"A":"a","B":"b"}""");
        Write("fr.json", """{"A":"a"}""");
        var page = RenderPage<Texts>();
        page.FindAll("td.ide-text-key").Count.ShouldBe(2);

        page.Find("[data-testid=texts-missing]").Change(true);

        page.WaitForAssertion(() => page.FindAll("td.ide-text-key").Select(c => c.TextContent.Trim()).ShouldBe(["B"]));
        page.Find("[data-testid=cell-fr]").ClassList.ShouldContain("ide-missing");
    }

    [Fact]
    public void Editing_a_cell_saves_the_file()
    {
        var path = Write("de.json", "{\r\n  \"A\": \"a\"\r\n}\r\n");
        Write("fr.json", "{\r\n  \"A\": \"a\"\r\n}\r\n");
        var page = RenderPage<Texts>();

        page.Find("[data-testid=cell-de] textarea").Change("Ä neu");

        File.ReadAllText(path).ShouldBe("{\r\n  \"A\": \"Ä neu\"\r\n}\r\n");
        page.WaitForAssertion(() => page.Find("[data-testid=cell-de] textarea").GetAttribute("value").ShouldBe("Ä neu"));
    }

    [Fact]
    public void Adding_a_language_runs_add_then_export()
    {
        Write("de.json", "{}");
        var page = RenderPage<Texts>();
        var select = page.FindComponents<MudBlazor.MudSelect<string>>()[0];

        select.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync("fr"));
        page.Find("[data-testid=texts-add-language]").Click();

        page.WaitForAssertion(() => Launcher.Texts.ShouldBe(["add languages=fr --no-migration", "texts export --lang fr"]));
    }

    private string Write(string name, string text)
    {
        Directory.CreateDirectory(Localization);
        var path = Path.Combine(Localization, name);
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return path;
    }
}
