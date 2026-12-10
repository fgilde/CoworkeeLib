using System.Reflection;
using System.Text.RegularExpressions;
using Coworkee.Widgets.Build;
using Microsoft.Build.Utilities;

namespace Coworkee.Widgets.Tests;

public class CssScoperTests
{
    [Theory]
    [InlineData(".mud-button{padding:1rem}", ".cw-root .mud-button{padding:16px}")]
    [InlineData("html,body{margin:0}", ".cw-root,.cw-root{margin:0}")]
    [InlineData(":root .x{a:b}", ".cw-root .x{a:b}")]
    [InlineData(".cw-root .y{a:b}", ".cw-root .y{a:b}")]
    [InlineData("@media (min-width:600px){.a{width:.5rem}}", "@media (min-width:600px){.cw-root .a{width:8px}}")]
    [InlineData("@keyframes k{from{top:1rem}to{top:0}}", "@keyframes k{from{top:16px}to{top:0}}")]
    [InlineData(".a[title=\"x,y{\"]{c:d}", ".cw-root .a[title=\"x,y{\"]{c:d}")]
    [InlineData(".a:is(.b,.c){c:d}", ".cw-root .a:is(.b,.c){c:d}")]
    [InlineData("@-moz-document url-prefix(){.a{c:d}}", "@-moz-document url-prefix(){.cw-root .a{c:d}}")]
    [InlineData("@position-try --below{top:1rem}", "@position-try --below{top:16px}")]
    public void Scopes(string css, string expected) => CssScoper.Scope(css).ShouldBe(expected);

    [Fact]
    public void MudBlazor_min_css_has_no_unscoped_selector_left()
    {
        var path = typeof(CssScoperTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "MudBlazorCss").Value!;
        var css = CssScoper.Scope(File.ReadAllText(path));

        css.Count(c => c == '{').ShouldBe(css.Count(c => c == '}'));
        css.ShouldNotBeEmpty();
        // plain rules outside keyframes/font-face: every selector part starts with the root
        var rule = new Regex(@"(?:^|[};])([^{};@]+)\{([^{}]*)\}");
        var rules = rule.Matches(css).Where(m => !m.Groups[1].Value.Contains("%") && m.Groups[1].Value.Trim() is not ("from" or "to")).ToList();
        rules.Count.ShouldBeGreaterThan(100);
        foreach (var m in rules)
        {
            foreach (var part in SplitTop(m.Groups[1].Value))
                if (!part.StartsWith(".cw-root", StringComparison.Ordinal) && !IsKeyframeStep(part))
                    Assert.Fail("unscoped selector: " + part);
            m.Groups[2].Value.ShouldNotMatch(@"\drem\b");
        }
    }

    static bool IsKeyframeStep(string s) => Regex.IsMatch(s.Trim(), @"^(from|to|[\d.]+%)$");

    static IEnumerable<string> SplitTop(string list)
    {
        int depth = 0, from = 0;
        for (var i = 0; i < list.Length; i++)
        {
            if (list[i] is '(' or '[') depth++;
            else if (list[i] is ')' or ']') depth--;
            else if (list[i] == ',' && depth == 0) { yield return list[from..i].Trim(); from = i + 1; }
        }
        yield return list[from..].Trim();
    }

    [Fact]
    public void The_task_writes_the_guard_first_and_skips_unchanged_output()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var input = Path.Combine(dir, "a.css");
            File.WriteAllText(input, ".a{margin:1rem}");
            var output = Path.Combine(dir, "out", "widgets.css");
            ScopeWidgetsCss NewTask() => new() { BuildEngine = new BuildEngineStub(), Inputs = [new TaskItem(input)], Output = output };

            NewTask().Execute().ShouldBeTrue();
            var text = File.ReadAllText(output);
            text.ShouldStartWith(CssScoper.Guard);
            text.ShouldEndWith(".cw-root .a{margin:16px}");

            File.SetLastWriteTimeUtc(output, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            NewTask().Execute().ShouldBeTrue();
            File.GetLastWriteTimeUtc(output).ShouldBe(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void The_task_fails_for_a_missing_stylesheet_and_rewrites_changed_output()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var input = Path.Combine(dir, "a.css");
            var output = Path.Combine(dir, "widgets.css");
            var engine = new BuildEngineStub();
            new ScopeWidgetsCss { BuildEngine = engine, Inputs = [new TaskItem(input)], Output = output }.Execute().ShouldBeFalse();
            File.Exists(output).ShouldBeFalse();

            File.WriteAllText(input, ".a{margin:1rem}");
            new ScopeWidgetsCss { BuildEngine = new BuildEngineStub(), Inputs = [new TaskItem(input)], Output = output }.Execute().ShouldBeTrue();
            File.WriteAllText(input, ".a{margin:2rem}");
            new ScopeWidgetsCss { BuildEngine = new BuildEngineStub(), Inputs = [new TaskItem(input)], Output = output }.Execute().ShouldBeTrue();
            File.ReadAllText(output).ShouldEndWith(".cw-root .a{margin:32px}");
        }
        finally { Directory.Delete(dir, true); }
    }
}
