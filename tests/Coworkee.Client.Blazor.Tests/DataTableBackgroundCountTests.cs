using System.Collections.Concurrent;
using Bunit;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Contracts.Data;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The rows never wait for the total: it is counted in a request of its own, after them.</summary>
public sealed class DataTableBackgroundCountTests : ClientTestBase
{
    private readonly HeldCounts _odata = new();

    public DataTableBackgroundCountTests()
    {
        Services.AddSingleton<IODataClient>(_odata);
        AddAuthorization().SetAuthorized("Ada");
    }

    [Fact]
    public void The_rows_render_before_the_count_returns()
    {
        var table = Pager();

        table.WaitForAssertion(() => table.FindAll("tbody tr").Count.ShouldBe(25));
        table.WaitForAssertion(() => _odata.Counts.Count.ShouldBe(1));
        _odata.Counts.Single().Answer.Task.IsCompleted.ShouldBeFalse("the count is still held");
        _odata.Rows.ShouldAllBe(q => !q.Count, "the rows ask for no count");
        table.WaitForAssertion(() => Info(table).ShouldBe("1-25 of many"));
        table.Find("[data-testid='pager-last']").HasAttribute("disabled").ShouldBeTrue("the last page is not known yet");
        table.FindAll(".mud-table-pagination-actions button")[2].HasAttribute("disabled").ShouldBeFalse("the next page opens");
    }

    [Fact]
    public void A_short_first_page_is_the_total_and_asks_for_no_count()
    {
        _odata.Total = 10;
        var counts = new List<long>();
        var table = Pager(p => p.Add(t => t.TotalCountChanged, EventCallback.Factory.Create<long>(this, counts.Add)));

        table.WaitForAssertion(() => Info(table).ShouldBe("1-10 of 10"));
        _odata.Queries.ShouldAllBe(q => !q.Count);
        table.WaitForAssertion(() => counts.ShouldBe([10]));
    }

    [Fact]
    public async Task The_count_arriving_later_updates_the_pager_without_loading_the_rows_again()
    {
        var counts = new List<long>();
        var table = Pager(p => p.Add(t => t.TotalCountChanged, EventCallback.Factory.Create<long>(this, counts.Add)));
        table.WaitForAssertion(() => _odata.Counts.Count.ShouldBe(1));
        table.WaitForAssertion(() => Info(table).ShouldBe("1-25 of many"));
        counts.ShouldBeEmpty("no total is known yet");

        await table.InvokeAsync(() => _odata.Counts.Single().Answer.SetResult(100));

        table.WaitForAssertion(() => Info(table).ShouldBe("1-25 of 100"));
        _odata.Rows.Count.ShouldBe(1, "the rows stay");
        counts.ShouldBe([100]);
        table.Instance.TotalCount.ShouldBe(100);
    }

    [Fact]
    public async Task The_last_page_button_is_disabled_until_the_count_arrives()
    {
        var table = Pager();
        table.WaitForAssertion(() => _odata.Counts.Count.ShouldBe(1));
        var last = table.Find("[data-testid='pager-last']");
        last.HasAttribute("disabled").ShouldBeTrue("disabled, not only looking so: no click and no keyboard reach it");
        last.GetAttribute("aria-label").ShouldBe("Last page");

        await table.InvokeAsync(() => _odata.Counts.Single().Answer.SetResult(100));

        table.WaitForAssertion(() => table.Find("[data-testid='pager-last']").HasAttribute("disabled").ShouldBeFalse());
        table.Find("[data-testid='pager-last']").Click();
        table.WaitForAssertion(() => Info(table).ShouldBe("76-100 of 100"));
        table.Find("[data-testid='pager-last']").HasAttribute("disabled").ShouldBeTrue("on the last page");
    }

    [Fact]
    public async Task Cards_render_before_the_count_and_load_more_until_the_total()
    {
        _odata.Total = 50;
        var counts = new List<long>();
        RenderFragment<Row> card = r => builder => builder.AddContent(0, r.Name);
        var table = Pager(p => p.Add(t => t.ItemTemplate, card).Add(t => t.View, DataTableView.Cards)
            .Add(t => t.TotalCountChanged, EventCallback.Factory.Create<long>(this, counts.Add)));

        table.WaitForAssertion(() => table.FindAll("[data-testid='table-card']").Count.ShouldBe(25));
        table.WaitForAssertion(() => _odata.Counts.Count.ShouldBe(1));
        _odata.Counts.Single().Answer.Task.IsCompleted.ShouldBeFalse("the cards did not wait for the count");
        _odata.Rows.ShouldAllBe(q => !q.Count);
        table.Find("[data-testid='cards-more']");

        await table.InvokeAsync(() => _odata.Counts.Single().Answer.SetResult(50));
        table.WaitForAssertion(() => counts.ShouldBe([50]));
        _odata.Rows.Count.ShouldBe(1, "the cards stay");
        table.Find("[data-testid='cards-more']");

        await table.InvokeAsync(() => table.Find("[data-testid='cards-more']").Click());
        table.WaitForAssertion(() => table.FindAll("[data-testid='table-card']").Count.ShouldBe(50));
        table.FindAll("[data-testid='cards-more']").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_newer_filter_ends_the_older_count_and_its_total_wins()
    {
        var counts = new List<long>();
        var table = Pager(p => p.Add(t => t.TotalCountChanged, EventCallback.Factory.Create<long>(this, counts.Add)));
        table.WaitForAssertion(() => _odata.Counts.Count.ShouldBe(1));

        table.Render(p => p.Add(t => t.Filter, "Name ne 'x'"));
        table.WaitForAssertion(() => _odata.Counts.Count.ShouldBe(2));
        var (older, newer) = (_odata.Counts.First(), _odata.Counts.Last());
        newer.Query.Filter.ShouldBe("Name ne 'x'");
        older.Cancellation.IsCancellationRequested.ShouldBeTrue("the newer filter ends the older count");

        // a source that ignores the cancellation answers anyway: the older total is not shown
        await table.InvokeAsync(() => older.Answer.SetResult(999));
        await table.InvokeAsync(() => newer.Answer.SetResult(60));

        table.WaitForAssertion(() => Info(table).ShouldBe("1-25 of 60"));
        counts.ShouldBe([60]);
    }

    [Fact]
    public async Task Sorting_and_paging_keep_the_count_of_their_filter()
    {
        var table = Pager();
        table.WaitForAssertion(() => _odata.Counts.Count.ShouldBe(1));
        await table.InvokeAsync(() => _odata.Counts.Single().Answer.SetResult(100));
        table.WaitForAssertion(() => Info(table).ShouldBe("1-25 of 100"));

        table.FindAll(".mud-table-pagination-actions button")[2].Click();

        table.WaitForAssertion(() => Info(table).ShouldBe("26-50 of 100"));
        _odata.Counts.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_reload_counts_again_and_keeps_the_old_total_meanwhile()
    {
        var table = Pager();
        table.WaitForAssertion(() => _odata.Counts.Count.ShouldBe(1));
        await table.InvokeAsync(() => _odata.Counts.Single().Answer.SetResult(100));
        table.WaitForAssertion(() => Info(table).ShouldBe("1-25 of 100"));

        await table.InvokeAsync(table.Instance.ReloadAsync);

        table.WaitForAssertion(() => _odata.Counts.Count.ShouldBe(2));
        Info(table).ShouldBe("1-25 of 100", "no \"of many\" while a live change counts again");
        await table.InvokeAsync(() => _odata.Counts[1].Answer.SetResult(90));
        table.WaitForAssertion(() => Info(table).ShouldBe("1-25 of 90"));
    }

    [Fact]
    public void The_next_page_while_counting_grows_the_pages_and_one_past_the_end_goes_back()
    {
        _odata.Total = 50;
        var table = Pager();
        table.WaitForAssertion(() => Info(table).ShouldBe("1-25 of many"));

        table.FindAll(".mud-table-pagination-actions button")[2].Click();
        table.WaitForAssertion(() => Info(table).ShouldBe("26-50 of many"));

        // the rows end right at this page: the empty page after it tells the total, the pager goes back to the last page
        table.FindAll(".mud-table-pagination-actions button")[2].Click();
        table.WaitForAssertion(() => Info(table).ShouldBe("26-50 of 50"));
        table.WaitForAssertion(() => table.FindAll("tbody tr").Count.ShouldBe(25));
    }

    [Fact]
    public async Task Endless_rows_render_before_the_count_and_grow_into_the_total()
    {
        _odata.Total = 5000;
        var counts = new List<long>();
        var table = Render<CoworkeeDataTable<Row>>(p => p.Add(t => t.EntitySet, "Rows").Add(t => t.PageMode, DataTablePageMode.EndlessScroll)
            .Add(t => t.TotalCountChanged, EventCallback.Factory.Create<long>(this, counts.Add)).Add(t => t.Columns, Columns()));

        table.WaitForAssertion(() => _odata.Counts.Count.ShouldBe(1));
        // the rows that came so far, the scrolling rows load the next page at their end
        table.WaitForAssertion(() => table.Find("[data-testid='table-total']").TextContent.ShouldMatch(@"^\d+\+ rows$"));
        var rows = _odata.Rows.Count;
        rows.ShouldBeLessThan(10, "the rows grow page by page, not to the end");

        await table.InvokeAsync(() => _odata.Counts.Single().Answer.SetResult(5000));

        table.WaitForAssertion(() => table.Find("[data-testid='table-total']").TextContent.ShouldBe("5,000 rows"));
        _odata.Rows.Count.ShouldBe(rows, "the kept pages tell the scrolling rows their new length");
        counts.ShouldBe([5000]);
    }

    [Fact]
    public void A_local_copy_counts_with_the_rows_as_before()
    {
        var cache = NSubstitute.Substitute.For<IClientDataCache>();
        NSubstitute.SubstituteExtensions.Returns(cache.AnswersLocally("Rows"), true);
        Services.AddSingleton(cache);
        var table = Pager();

        table.WaitForAssertion(() => Info(table).ShouldBe("1-25 of 120"));
        _odata.Rows.ShouldAllBe(q => q.Count);
        _odata.Counts.ShouldBeEmpty();
    }

    private IRenderedComponent<CoworkeeDataTable<Row>> Pager(Action<ComponentParameterCollectionBuilder<CoworkeeDataTable<Row>>>? parameters = null) =>
        Render<CoworkeeDataTable<Row>>(p =>
        {
            p.Add(t => t.EntitySet, "Rows").Add(t => t.PageMode, DataTablePageMode.Pager).Add(t => t.Columns, Columns());
            parameters?.Invoke(p);
        });

    private static string Info(IRenderedComponent<CoworkeeDataTable<Row>> table) => table.FindAll(".mud-table-pagination-caption")[^1].TextContent.Trim();

    private static RenderFragment Columns() => builder =>
    {
        builder.OpenComponent<PropertyColumn<Row, string>>(0);
        builder.AddComponentParameter(1, nameof(PropertyColumn<Row, string>.Property), (System.Linq.Expressions.Expression<Func<Row, string>>)(r => r.Name));
        builder.CloseComponent();
    };

    public sealed record Row(Guid Id, string Name);

    public sealed record HeldCount(ODataQuery Query, CancellationToken Cancellation)
    {
        public TaskCompletionSource<long> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    // rows at once, every count held until the test answers it
    private sealed class HeldCounts : IODataClient
    {
        public int Total { get; set; } = 120;

        public ConcurrentQueue<ODataQuery> Queries { get; } = new();

        public List<ODataQuery> Rows => [.. Queries.Where(q => q.Top > 0)];

        public List<HeldCount> Counts { get; } = [];

        public async Task<ODataPage<T>> QueryAsync<T>(string entitySet, ODataQuery query, CancellationToken cancellationToken = default)
        {
            Queries.Enqueue(query);
            if (query is { Top: 0, Count: true, Facets: false })
            {
                var held = new HeldCount(query, cancellationToken);
                lock (Counts)
                {
                    Counts.Add(held);
                }

                return new ODataPage<T>([], await held.Answer.Task, []);
            }

            IReadOnlyList<T> items = (IReadOnlyList<T>)(object)Enumerable.Range(0, Total).Skip(query.Skip ?? 0).Take(query.Top ?? Total)
                .Select(i => new Row(Guid.CreateVersion7(), $"Row {i:000}")).ToList();
            return new ODataPage<T>(items, query.Count ? Total : null, []);
        }
    }
}
