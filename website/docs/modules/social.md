# Comments, tags, ratings and reactions

`Coworkee.Social` attaches comments, tags, star ratings and emoji reactions to any entity, addressed by entity type and id, like the CMS kit of other frameworks. Entity types are opt-in: for each of these blocks, an app names the types that get it.

```csharp
[DependsOn(typeof(CoworkeeSocialModule))]
public sealed class MyAppProductsModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context) =>
        context.Services.AddCoworkeeSocial(social => social
            .Comments<Product>("Products", id => $"/products/{id}")
            .Tags<Product>("Products")
            .Ratings<Product>("Products")
            .Reactions<Product>("Products")
            .CommentReactions());
}
```

If you register the entity class, users only get the social data of rows they can see. If the type has an [OData set](../web/odata.md), these are the rows this set shows them (the set's permission, the tenant, soft delete and every `IODataEntityFilter<T>` row filter apply). Without a set, they are all rows of the user's own tenant. For any other row, comments, tags, ratings and reactions answer 404 and the realtime topics cannot be followed. Tag counts and `tags/{entityType}/entities` only count visible rows.

Without the entity class (`Comments("Products")`), any id is accepted. Several modules may call `AddCoworkeeSocial`.

With an optional hook you can also decide whether the user may see (`Write == false`) or change the social data of one entity, e.g. for an entity type without an OData set:

```csharp
social.Authorize(async (services, access, ct) =>
    access.EntityId is not { } id || await services.GetRequiredService<IProductAccess>().CanSeeAsync(id, ct));
```

## Database

The module adds the tables `cw.Comments` (with `Status` and `Properties`), `cw.Tags`, `cw.EntityTags`, `cw.Ratings` and `cw.Reactions`. Create a migration in the app after adding the module, and after updates that change these tables.

## Comments

Comments are threaded through `ParentId`. Deleting a comment deletes its replies. Every change is sent on the realtime topic `comments:{entityType}:{entityId}` (`SocialTopics.Comments`), so open threads reload live. If the app uses `Coworkee.Notifications`, the creator of an audited entity and everyone who commented before get a notification. It links to the path from the registration.

### Status, app values and checks

A comment has a `Status`: `None`, `Open` (a question or request that waits for an answer) or `Closed`. It is set when the comment is written (`CommentRequest.Status`). Users with `Social.Comments.SetStatus` can change it later, with `PUT /api/v1/comments/{id}/status` (`SetCommentStatusCommand`) or by editing the comment.

`Properties` holds app values of a comment, such as a reference number (at most 20, names up to 50 and values up to 500 characters). An edit that does not send them leaves them unchanged.

With `ValidateComments`, an app checks comments before they change. The check gets the action, the entity, text, status and values. If it returns an error, that error is the response and nothing is written:

```csharp
services.AddCoworkeeSocial(social => social
    .Comments<Quotation>("Quotations", id => $"/quotations/{id}")
    .ValidateComments(async (services, comment, ct) =>
        await services.GetRequiredService<AppDbContext>().Quotations.AnyAsync(q => q.Id == comment.EntityId && q.Status == QuoteStatus.Booked, ct)
            ? Error.Conflict("quotations.booked", "Comments cannot be added or changed on a booked quotation.")
            : null));
```

Every add, edit, status change and delete raises the domain event `CommentChanged(CommentId, EntityType, EntityId, Status, Action)`. It goes through the outbox, so an `IDomainEventHandler<CommentChanged>` runs after the commit, as the user who made the change, and reads the current thread. You can use this, for example, to set a quotation to *Request* while one of its comments is Open and back otherwise.

## Tags

Each entity type has its own tag set per tenant. Names are compared case-insensitively. Saving replaces the tags of an entity. For filters, `GET /api/v1/tags/{entityType}/entities?tag=red` returns the ids of the tagged entities.

## Ratings

Each user can give an entity one rating of 1 to 5 stars; a second rating replaces the first. The summary contains the average, the count and the user's own rating.

## Reactions

Every user can put several emojis on an entity, each of them once. Reacting with the same emoji again removes it (at most 20 per user and entity). Reactions list the users per emoji, first reaction first, and change live on the topic `reactions:{entityType}:{entityId}` (`SocialTopics.Reactions`).

`CommentReactions()` turns them on for the comments of every entity type with comments. The entity type is then `Social.Comment` (`SocialReactions.Comment`) and the id is the comment's. Users who may see or write the comments of an entity may see or add reactions there if they also have the reaction permissions. The reactions are loaded with the thread, change live on the thread's comments topic and are deleted with their comment.

## In the client

```razor
<CoworkeeRating EntityType="Products" EntityId="product.Id" />
<CoworkeeTags EntityType="Products" EntityId="product.Id" />
<CoworkeeReactions EntityType="Products" EntityId="product.Id" />
<CoworkeeComments EntityType="Products" EntityId="product.Id" />
```

Or everything the server opted the type into, in one component:

```razor
<CoworkeeSocial EntityType="Products" EntityId="product.Id" />
<CoworkeeSocial EntityType="Products" EntityId="product.Id" ShowComments="false" ReadOnly="true" RatingSize="Size.Small" />
```

`CoworkeeSocial` asks `GET /api/v1/social/{entityType}` which blocks the type has (`SocialFeaturesDto`, `ISocialApi.GetFeaturesAsync`) and shows those the user has the view permission for; permission changes apply live. Rating and reactions are in one row, the tags below, then the comments under a heading. A type without blocks renders nothing.

- `ShowRating`, `ShowReactions`, `ShowTags`, `ShowComments` and `ShowCommentsTitle` hide parts.
- `ReadOnly`, `RatingSize`, `Emojis`, `NewStatus` and `TagsChanged` are passed to the blocks, `Class` and `Style` to the frame.

An app created with `--social` opts its sample products in and shows `CoworkeeSocial` under each product row (use the toggle in front of the row).

The components ask the server what the user may do and hide the inputs otherwise.

- `CoworkeeReactions` shows a chip per emoji with its count (your own are filled), who reacted on hover and a picker with `SocialReactions.Defaults` (👍 ❤️ 😂 🎉 😮 😢; `Emojis` sets others). With `CommentReactions()`, the same row appears under each comment.
- `CoworkeeComments` shows the status of each comment. Users with `Social.Comments.SetStatus` get a status menu. New comments get the status `NewStatus` (default `None`).
- `ISocialApi` (`SetCommentStatusAsync`, `AddCommentAsync(entityType, entityId, CommentRequest)`, reactions, tags, ratings) calls the same endpoints from your own components.
- `CoworkeeTagCloud` lists the tag set and turns the chosen tag into an OData filter for a data table:

```razor
<CoworkeeTagCloud EntityType="Products" @bind-Filter="_tagFilter" @bind-Filter:after="() => _table.ReloadAsync()" />
<CoworkeeDataTable @ref="_table" T="Product" EntitySet="Products" Filter="@_tagFilter" />
```

## Permissions

| Block | View | Create | Moderate |
|---|---|---|---|
| Comments | `Social.Comments.View` | write, edit and delete own comments | delete any comment |
| Tags | `Social.Tags.View` | tag entities, new tags join the set | remove a tag from the set |
| Ratings | `Social.Ratings.View` | rate, take back the own rating | remove the rating of anyone |
| Reactions | `Social.Reactions.View` | react, take back the own reaction | – |

Moderate implies Create, Create implies View.

`Social.Comments.SetStatus` (implies View) allows changing the status of any comment. Authors can only set a status when they write a comment (as in a request thread). Every later change needs `Social.Comments.SetStatus`, also reopening a comment someone closed, and both when editing and with `PUT /api/v1/comments/{id}/status`.

## Limits

| | |
|---|---|
| Comment | text 4,000 characters; `Properties` at most 20, names 50 and values 500 characters |
| Tags | 50 per entity, names 50 characters |
| Reactions | 20 per user and entity, an emoji 16 characters |
| Entity type | name 100 characters |

## Personal data

The personal data export has a section `social` with the user's comments, ratings and reactions; erasing a user deletes them.

## Endpoints

| Endpoint | |
|---|---|
| `GET /api/v1/social/{entityType}` | the blocks the type takes `{ "comments", "tags", "ratings", "reactions" }` (every signed-in user) |
| `GET/POST /api/v1/comments/{entityType}/{entityId}` | the thread / comment with `{ "text", "parentId", "status", "properties" }` |
| `PUT/DELETE /api/v1/comments/{id}` | edit the own comment with `{ "text", "status", "properties" }` / delete |
| `PUT /api/v1/comments/{id}/status` | set the status with `{ "status" }` (`Social.Comments.SetStatus`) |
| `GET /api/v1/tags/{entityType}` | tag cloud with counts |
| `DELETE /api/v1/tags/{entityType}?tag=` | remove a tag from the set |
| `GET/PUT /api/v1/tags/{entityType}/{entityId}` | tags of an entity / replace with `{ "tags": [...] }` |
| `GET/PUT/DELETE /api/v1/ratings/{entityType}/{entityId}` | summary / rate with `{ "stars" }` / take back (`?userId=` for moderators) |
| `GET/POST /api/v1/reactions/{entityType}/{entityId}` | reactions with who reacted / toggle the own `{ "emoji" }` |
