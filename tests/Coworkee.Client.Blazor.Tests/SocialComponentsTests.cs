using System.Security.Claims;
using Bunit;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Social;
using Coworkee.Contracts.Social;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class SocialComponentsTests : ClientTestBase
{
    private static readonly Guid Me = Guid.CreateVersion7();
    private static readonly Guid Bob = Guid.CreateVersion7();
    private readonly ISocialApi _api = Substitute.For<ISocialApi>();
    private readonly Guid _id = Guid.CreateVersion7();
    private readonly IRenderedComponent<MudPopoverProvider> _popovers;

    public SocialComponentsTests()
    {
        Services.AddSingleton(_api);
        AddAuthorization().SetAuthorized("Ada").SetClaims(new Claim("sub", Me.ToString()));
        _popovers = Render<MudPopoverProvider>();
        Render<MudSnackbarProvider>();
    }

    [Fact]
    public async Task Comments_show_replies_under_their_parent_reply_and_reload_on_realtime_events()
    {
        var root = Comment(Bob, "Root");
        var later = Comment(Bob, "Later");
        var reply = Comment(Me, "Mine", root.Id);
        _api.GetCommentsAsync("Products", _id, default).ReturnsForAnyArgs(new CommentThreadDto([root, later, reply], true, false));
        var comments = Render<CoworkeeComments>(p => p.Add(c => c.EntityType, "Products").Add(c => c.EntityId, _id));
        comments.WaitForAssertion(() => comments.FindAll("[data-comment]").Count.ShouldBe(3));

        comments.FindAll("[data-comment]").Select(c => c.GetAttribute("data-comment")).ShouldBe([root.Id.ToString(), reply.Id.ToString(), later.Id.ToString()]);
        comments.FindAll($"[data-comment='{root.Id}'] > div [data-testid='comment-edit']").ShouldBeEmpty();
        comments.Find($"[data-comment='{reply.Id}'] [data-testid='comment-edit']").ShouldNotBeNull();

        await comments.Find($"[data-comment='{root.Id}'] [data-testid='comment-reply']").ClickAsync(new());
        comments.Find($"[data-comment='{root.Id}'] textarea[data-testid='comment-text']").Input("Thanks");
        await comments.Find($"[data-comment='{root.Id}'] [data-testid='comment-send']").ClickAsync(new());
        await _api.Received(1).AddCommentAsync("Products", _id, "Thanks", root.Id, Arg.Any<CancellationToken>());

        _api.GetCommentsAsync("Products", _id, default).ReturnsForAnyArgs(new CommentThreadDto([root], true, false));
        Services.GetRequiredService<FakeRealtimeConnection>().Push(SocialTopics.Comments("Products", _id));
        comments.WaitForAssertion(() => comments.FindAll("[data-comment]").Count.ShouldBe(1));
    }

    [Fact]
    public async Task Tags_are_added_and_removed_through_the_whole_list()
    {
        _api.GetEntityTagsAsync("Products", _id, default).ReturnsForAnyArgs(new EntityTagsDto(["red"], true));
        _api.SaveEntityTagsAsync("Products", _id, default!, default).ReturnsForAnyArgs(call => new EntityTagsDto(call.ArgAt<IReadOnlyList<string>>(2), true));
        var tags = Render<CoworkeeTags>(p => p.Add(t => t.EntityType, "Products").Add(t => t.EntityId, _id));
        tags.WaitForAssertion(() => tags.Find("[data-tag='red']"));

        var input = tags.Find("input[data-testid='tag-input'], [data-testid='tag-input'] input");
        input.Input("blue");
        await input.KeyDownAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" });

        await _api.Received(1).SaveEntityTagsAsync("Products", _id, Arg.Is<IReadOnlyList<string>>(t => t.SequenceEqual(new[] { "red", "blue" })), Arg.Any<CancellationToken>());
        tags.WaitForAssertion(() => tags.Find("[data-tag='blue']"));
    }

    [Fact]
    public void Read_only_tags_and_ratings_offer_no_input()
    {
        _api.GetEntityTagsAsync("Products", _id, default).ReturnsForAnyArgs(new EntityTagsDto([], false));
        _api.GetRatingAsync("Products", _id, default).ReturnsForAnyArgs(new RatingDto(3.5, 4, null, false));

        var tags = Render<CoworkeeTags>(p => p.Add(t => t.EntityType, "Products").Add(t => t.EntityId, _id));
        var rating = Render<CoworkeeRating>(p => p.Add(r => r.EntityType, "Products").Add(r => r.EntityId, _id));

        tags.WaitForAssertion(() => tags.FindAll("[data-testid='tag-input']").ShouldBeEmpty());
        rating.WaitForAssertion(() => rating.Find("[data-testid='rating-summary']").TextContent.ShouldContain("4"));
        rating.FindAll("[data-testid='rating-clear']").ShouldBeEmpty();
    }

    [Fact]
    public void Tag_filter_matches_the_ids_or_nothing() =>
        (CoworkeeTagCloud.ToFilter([]), CoworkeeTagCloud.ToFilter([Me, Bob])).ShouldBe(("false", $"Id in ({Me},{Bob})"));

    [Fact]
    public async Task Reactions_show_counts_highlight_the_own_toggle_through_the_picker_and_reload_on_realtime_events()
    {
        _api.GetReactionsAsync("Products", _id, default).ReturnsForAnyArgs(new ReactionsDto([new ReactionDto("👍", [Bob, Me]), new ReactionDto("🎉", [Bob])], true));
        _api.ToggleReactionAsync("Products", _id, default!, default).ReturnsForAnyArgs(new ReactionsDto([new ReactionDto("👍", [Bob, Me]), new ReactionDto("🎉", [Bob, Me])], true));
        var reactions = Render<CoworkeeReactions>(p => p.Add(r => r.EntityType, "Products").Add(r => r.EntityId, _id));
        reactions.WaitForAssertion(() => reactions.FindAll("[data-reaction]").Count.ShouldBe(2));

        reactions.Find("[data-reaction='👍']").TextContent.ShouldContain("2");
        reactions.Find("[data-reaction='👍']").ClassList.ShouldContain("mud-chip-filled");
        reactions.Find("[data-reaction='🎉']").ClassList.ShouldNotContain("mud-chip-filled");
        await reactions.Find("[data-reaction='🎉']").ClickAsync(new());
        await _api.Received(1).ToggleReactionAsync("Products", _id, "🎉", Arg.Any<CancellationToken>());
        reactions.WaitForAssertion(() => reactions.Find("[data-reaction='🎉']").TextContent.ShouldContain("2"));

        _api.GetReactionsAsync("Products", _id, default).ReturnsForAnyArgs(new ReactionsDto([], true));
        Services.GetRequiredService<FakeRealtimeConnection>().Push(SocialTopics.Reactions("Products", _id));
        reactions.WaitForAssertion(() => reactions.FindAll("[data-reaction]").ShouldBeEmpty());
        reactions.Find("[data-testid='reaction-add']").ShouldNotBeNull();
    }

    [Fact]
    public void Comments_show_their_reactions_from_the_thread_and_without_the_right_offer_no_picker()
    {
        var root = Comment(Bob, "Root") with { Reactions = [new ReactionDto("❤️", [Bob])] };
        _api.GetCommentsAsync("Products", _id, default).ReturnsForAnyArgs(new CommentThreadDto([root], true, false) { ShowReactions = true, CanReact = false });

        var comments = Render<CoworkeeComments>(p => p.Add(c => c.EntityType, "Products").Add(c => c.EntityId, _id));

        comments.WaitForAssertion(() => comments.Find($"[data-comment='{root.Id}'] [data-reaction='❤️']").TextContent.ShouldContain("1"));
        comments.FindAll("[data-testid='reaction-add']").ShouldBeEmpty();
        _api.DidNotReceiveWithAnyArgs().GetReactionsAsync(default!, default, default);
    }

    [Fact]
    public async Task Comments_show_their_status_and_holders_of_the_permission_change_it_new_ones_start_open_where_asked()
    {
        var open = Comment(Bob, "Price?") with { Status = CommentStatus.Open };
        _api.GetCommentsAsync("Quotes", _id, default).ReturnsForAnyArgs(new CommentThreadDto([open], true, false) { CanSetStatus = true });
        var comments = Render<CoworkeeComments>(p => p.Add(c => c.EntityType, "Quotes").Add(c => c.EntityId, _id).Add(c => c.NewStatus, CommentStatus.Open));
        comments.WaitForAssertion(() => comments.Find("[data-testid='comment-status']").TextContent.ShouldContain("Waiting for an answer"));

        await comments.Find("[data-testid='comment-status-menu'] button").ClickAsync(new());
        _popovers.WaitForElement("[data-testid='comment-status-Closed']");
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='comment-status-Closed']").ClickAsync(new()));
        await _api.Received(1).SetCommentStatusAsync(open.Id, CommentStatus.Closed, Arg.Any<CancellationToken>());

        comments.Find("textarea[data-testid='comment-text']").Input("Another");
        await comments.Find("[data-testid='comment-send']").ClickAsync(new());
        await _api.Received(1).AddCommentAsync("Quotes", _id, Arg.Is<CommentRequest>(r => r.Text == "Another" && r.Status == CommentStatus.Open), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Social_shows_the_blocks_the_server_opted_the_type_into_and_the_user_may_see()
    {
        _api.GetFeaturesAsync("Products", default).ReturnsForAnyArgs(new SocialFeaturesDto(Comments: true, Tags: true, Ratings: true, Reactions: false));
        _api.GetRatingAsync("Products", _id, default).ReturnsForAnyArgs(new RatingDto(4, 2, null, true));
        _api.GetEntityTagsAsync("Products", _id, default).ReturnsForAnyArgs(new EntityTagsDto(["red"], true));
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([SocialPermissions.Ratings.View, SocialPermissions.Tags.View, SocialPermissions.Reactions.View]);

        var social = Render<CoworkeeSocial>(p => p.Add(s => s.EntityType, "Products").Add(s => s.EntityId, _id).Add(s => s.ShowTags, false));

        social.WaitForAssertion(() => social.Find("[data-testid='rating']"));
        social.FindAll("[data-testid='reactions']").ShouldBeEmpty(); // not opted in
        social.FindAll("[data-tag='red']").ShouldBeEmpty(); // hidden by the page
        social.FindAll("textarea[data-testid='comment-text']").ShouldBeEmpty(); // no view permission
        _api.DidNotReceiveWithAnyArgs().GetCommentsAsync(default!, default, default);
        _api.DidNotReceiveWithAnyArgs().GetEntityTagsAsync(default!, default, default);
    }

    [Fact]
    public async Task Social_follows_permission_changes_live_and_passes_options_to_the_blocks()
    {
        _api.GetFeaturesAsync("Products", default).ReturnsForAnyArgs(new SocialFeaturesDto(true, false, true, false));
        _api.GetRatingAsync("Products", _id, default).ReturnsForAnyArgs(new RatingDto(3, 1, 3, true));
        _api.GetCommentsAsync("Products", _id, default).ReturnsForAnyArgs(new CommentThreadDto([], true, false));
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([SocialPermissions.Ratings.View]);
        var social = Render<CoworkeeSocial>(p => p.Add(s => s.EntityType, "Products").Add(s => s.EntityId, _id).Add(s => s.ReadOnly, true));
        social.WaitForAssertion(() => social.Find("[data-testid='rating']"));
        social.FindAll("[data-testid='rating-clear']").ShouldBeEmpty(); // read-only reached the rating
        social.FindAll("textarea[data-testid='comment-text']").ShouldBeEmpty();

        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([SocialPermissions.Ratings.View, SocialPermissions.Comments.View]);
        await social.InvokeAsync(() => Services.GetRequiredService<Security.PermissionStore>().Reset());

        social.WaitForAssertion(() => social.Find("textarea[data-testid='comment-text']"));
    }

    [Fact]
    public void Social_shows_nothing_for_a_type_without_blocks()
    {
        _api.GetFeaturesAsync("Brands", default).ReturnsForAnyArgs(new SocialFeaturesDto(false, false, false, false));
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([SocialPermissions.Ratings.View]);

        var social = Render<CoworkeeSocial>(p => p.Add(s => s.EntityType, "Brands").Add(s => s.EntityId, _id));

        social.WaitForAssertion(() => _api.ReceivedWithAnyArgs(1).GetFeaturesAsync(default!, default));
        social.FindAll("[data-testid='social']").ShouldBeEmpty();
    }

    private static CommentDto Comment(Guid author, string text, Guid? parentId = null) =>
        new(Guid.CreateVersion7(), parentId, author, text, DateTimeOffset.UtcNow, null);
}
