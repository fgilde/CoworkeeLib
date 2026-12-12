# Mailing

Mails are templates with a model. Modules define them with defaults per culture; administrators can override subject and body in the UI. Sending is queued and retried by a background job, every mail lands in the mail log.

## Templates and sending

```csharp
internal sealed class OrderMailTemplates : IMailTemplateContributor
{
    public void Define(MailTemplateContext context) =>
        context.Add(new MailTemplateDefinition("Orders.Shipped", "Order shipped", new OrderShippedMail("Ada", "A-1001"),
            new Dictionary<string, MailTemplateContent>
            {
                ["en"] = new("Your order {{ number }} is on its way", "Hello {{ name }}, ..."),
                ["de"] = new("Ihre Bestellung {{ number }} ist unterwegs", "Hallo {{ name }}, ..."),
            }));
}

await mails.QueueAsync(customer.Email, "Orders.Shipped", new OrderShippedMail(customer.Name, order.Number), culture: "de", ct);
```

Templates use [Scriban](https://github.com/scriban/scriban). The sample model fills the preview and the *Send test* button of the template editor. An `en` default is required. Register the contributor with `services.AddSingleton<IMailTemplateContributor, OrderMailTemplates>()`.

`QueueAsync` renders the mail and adds it to the caller's unit of work: inside a command the pipeline saves it with the command's changes, so a refused command sends nothing; other code calls `IUnitOfWork.SaveChangesAsync`. The overload with six parameters also takes a campaign id.

A model is an object, a dictionary (`Dictionary<string, object?>`) or a JSON object (`JsonElement`), for example one stored with a waiting mail; names are made lower case with underscores in each case (`OrderNumber` is `order_number`), and text values are HTML-escaped in the body. The layout links an `unsubscribe_url` of the model only when it is an absolute http(s) address. [Notification types](realtime.md#mail-templates-per-type-and-delay-per-tenant) render their template with such a model.

### Attachments

```csharp
await mails.QueueWithAttachmentsAsync(customer.Email, "Orders.Invoice", model, culture: null,
    [new MailAttachment("invoice-A-1001.pdf", "application/pdf", pdfBytes)], ct);
```

The files are kept with the mail in `cw.OutgoingMailAttachments` until it is sent; together they are at most 10 MB (`MailAttachment.MaxTotalBytes`), more throws an `ArgumentException`. All four built-in providers send them. Own `IMailSender` implementations that do not override the method throw `NotSupportedException`.

### Templates of the library

| Template | Sent by |
|---|---|
| `Layout` | the frame around every mail (header, footer, `unsubscribe_url`) |
| `Identity.ConfirmEmail`, `Identity.ResetPassword`, `Identity.RegistrationPending`, `Identity.RegistrationApproved`, `Identity.Welcome`, `Identity.Invitation`, `Identity.ChangeEmail`, `Identity.EmailChangeNotice` | the account and the user administration |
| `Notifications.Notification`, `Notifications.Digest` | a notification by mail and the daily digest, see [Realtime and notifications](realtime.md) |
| `Data.Export` | a mailed or scheduled export (`IExportMailer`); the file is attached while it fits into 10 MB, else it stays in the owner's job list, see [import and export](../web/import-export.md) |
| `Reports.Subscription` | report subscriptions, see [Reporting](reporting.md#subscriptions-by-mail) |

Administrators change them under *Mail templates* like their own.

## Delivery and the mail log

A queued mail starts the background job `SendMailJob` on the queue `mail`. The job resolves the provider and its values for the mail's tenant (see [Own server per tenant](#own-server-per-tenant)), checks the whitelist and hands the mail to the transport. A mail goes through these states:

| Status | Meaning |
|---|---|
| `Queued` | waiting for the job, also between two attempts |
| `Sending` | an instance claimed it (`SendingSince`) |
| `Sent` | the provider took it (`SentAt`) |
| `Failed` | every attempt failed; the last error (secrets masked) is in `LastError` |
| `Skipped` | the recipient is not on the whitelist (`Recipient is not on the whitelist.`); nothing was sent |

A failed attempt is retried like every background job: `Coworkee:Jobs:Attempts` (3) attempts, waiting `Coworkee:Jobs:RetryDelaysInSeconds` (10, 60, 300) in between. The whitelist `Mail.Whitelist` takes addresses and `@domain` entries, one per line (commas and semicolons separate too); empty lets every recipient through. Use it on test systems that hold copies of real data.

A sender that stops between handing the mail to the provider and saving the result (a crash, a restart) leaves the mail in `Sending`. Whether the provider sent it is unknown, so the recurring job `coworkee-mail-stuck-sending` (every five minutes) decides by `Coworkee:Mail`:

| Setting | Default | |
|---|---|---|
| `SendingTimeout` | `00:30:00` | a mail in `Sending` longer than this is stuck |
| `RetryStuckSending` | `false` | `false`: the mail becomes `Failed` with *Delivery unknown: ... may have been sent* and is never sent again. `true`: it is queued again and sent once more |

The default never sends a mail twice but may lose one; check the mail log for *Delivery unknown* and resend by hand. Turn on `RetryStuckSending` where a lost mail is worse than a duplicate (sign-in codes, password resets). Keep `SendingTimeout` above the longest time your provider takes for a mail.

**Administration > Communication > Mail log** (`/cw/admin/mail/log`, permission `Mail.Log.View`) lists the mails of the own tenant with status, attempts and error, filtered by status or campaign (`?campaign=<id>`). API: `GET /api/v1/mail/outgoing?status=Failed&campaignId=...` (paged) and the OData set `Mails` (without the body). With the [Retention](retention.md) module the target `mail-log` deletes old mails (no default: kept until days are set; queued and sending mails stay). The personal data export lists the mails sent to the user's address in his tenant (section `mails`); erasing removes them there, mails of another tenant to the same address stay.

![Mail log with two failed mails selected for a retry](../assets/screenshots/mail-log-light.webp){ .shot }
![A logged mail in the preview sheet](../assets/screenshots/mail-log-preview-light.webp){ .shot }

With `Mail.Log.Manage` the log has a button per row that shows the mail as the recipient got it (or would have got it): subject and the HTML body exactly as the sender handed it to the provider, stored with the mail, in the sandboxed preview sheet of the template editor (no script of the mail runs). The permission is separate from `Mail.Log.View` because bodies hold live links such as password resets. Failed mails can be sent again: **Retry** on a failed row, **Retry N selected** for the ticked rows (only their failed ones count) and **Retry all failed** (asks first; on a log filtered to a campaign only that campaign's). A retried mail goes back to *Queued* with all its attempts and no error, and the sender picks it up as a new mail; the log of every administrator follows at once. The server retries only `Failed` mails of the own tenant and ignores other ids. API: `GET /api/v1/mail/outgoing/{id}` (`RenderedMailDto`) and `POST /api/v1/mail/outgoing/retry` with `{ "ids": [...] }` (at most 1000), `{ "campaignId": "..." }` or `{}` for every failed mail; it answers the number of queued mails (`ICoworkeeApi.GetOutgoingMailAsync`, `RetryOutgoingMailsAsync`).

```csharp
// in your own page or job: send the failed mails of a campaign again
var queued = await api.RetryOutgoingMailsAsync(new RetryOutgoingMailsRequest(CampaignId: campaignId));
```

## Providers

Mails leave through one *provider*. `Mail.Provider` picks it, the other settings belong to the provider and sit in the same group. Every provider needs a sender address (`Mail.From`); the optional whitelist (`Mail.Whitelist`, one address or `@domain` per line, empty allows everyone) applies to all of them.

| Provider | Value | Settings | Notes |
|---|---|---|---|
| SMTP | `smtp` (default) | `Mail.Smtp.Host` (required), `Mail.Smtp.Port` (25), `Mail.Smtp.UseSsl`, `Mail.Smtp.UserName`, `Mail.Smtp.Password` | the existing keys, nothing to migrate; without SSL the connection upgrades with STARTTLS when the server offers it |
| SendGrid | `sendGrid` | `Mail.ApiKey` (required) | an API key with the *Mail Send* permission |
| Mailgun | `mailgun` | `Mail.ApiKey` and `Mail.Mailgun.Domain` (both required), `Mail.Mailgun.Region` (`us` or `eu`, default `us`) | the region must match the one of your Mailgun account: EU accounts use `api.eu.mailgun.net` |
| Mailchimp Transactional | `mailchimp` | `Mail.ApiKey` (required) | the key of **Mailchimp Transactional** (formerly Mandrill, `mandrillapp.com`), not of Mailchimp marketing: it is a paid add-on of a Mailchimp account that you create under *Transactional* and whose keys are *not* the marketing API keys. A marketing key is rejected |

The HTTP providers talk to their REST API directly with `IHttpClientFactory`; no extra package. `Mail.Smtp.Password` and `Mail.ApiKey` are secrets: encrypted at rest and never sent to the client. A provider that rejects a mail makes the attempt fail and retry, see [Delivery and the mail log](#delivery-and-the-mail-log); the message (with the key masked) is in the mail log.

## The mail settings page

**Administration > Communication > Mail settings** (`/cw/admin/mail-settings`, permission `Settings.Manage`) replaces the Mail tab of the settings page. You choose the provider, fill its fields, set sender and whitelist and save; changes apply to the next mail, without a restart. **Send test mail** sends a mail to your own address with the values currently in the form, saved or not, and shows the result: an empty secret field keeps the stored key, so you can test without typing it again. A failure shows the provider's answer; for tenants (see below) it shows only a short message, because a tenant chooses its own host and must not read the network errors of the server.

## Own server per tenant

Tenants send through the system's server by default. The setting `Mail.UseOwnServer` (scope tenant, off by default) lets a tenant use its own: on the mail settings page a tenant administrator sees the switch, and with it on the same form for provider and credentials.

- With the switch **on**, every value comes from the tenant: provider, credentials, sender and whitelist. With it **off**, every value comes from the system. Nothing is mixed, so a tenant never sends with the system's password and a sender of its own.
- Switching off keeps the tenant's values; switching on again uses them without typing them in.
- The values the provider needs (SMTP host, API key, Mailgun domain) must be stored in the tenant itself. A deployment default such as `Coworkee:Settings:Defaults:Mail.Smtp.Host` does not count, otherwise a tenant would send through the system's server while believing it uses its own; the mail fails with *... is not configured.* instead.
- The system tenant always uses the system settings.

## Sending and own transports

A background job takes the queued mail, resolves the connection (provider and values) for the mail's tenant and hands it to the `IMailTransport` whose `Provider` matches.

!!! warning "Breaking change"
    `ISmtpTransport` is gone, replaced by `IMailTransport`, one implementation per provider. There is no obsolete shim. The settings keys `Mail.Smtp.*`, `Mail.From` and `Mail.Whitelist` are unchanged, so stored values keep working. Code that implemented or replaced `ISmtpTransport` implements `IMailTransport` instead.

```csharp
public interface IMailTransport
{
    string Provider { get; }

    Task SendAsync(MailEnvelope mail, MailConnection connection, CancellationToken cancellationToken);
}
```

`MailEnvelope` holds `From`, `To`, `Subject`, `HtmlBody` and the attached `Files` (`MailAttachment`: file name, content type, bytes; queued with `IMailSender.QueueWithAttachmentsAsync`, at most 10 MB per mail, kept in `cw.OutgoingMailAttachments` with the mail; the four built-in providers send them); `MailConnection` the provider name and the resolved values by setting name (`connection[MailSettings.ApiKey]`, null when empty). Throw to fail the mail; the job retries it. A transport with a name of its own is a new provider. This one writes mails to the log, which is handy in tests:

```csharp
using Coworkee.Mailing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

public sealed class LogMailTransport(ILogger<LogMailTransport> logger) : IMailTransport
{
    public string Provider => "log";

    public Task SendAsync(MailEnvelope mail, MailConnection connection, CancellationToken cancellationToken)
    {
        logger.LogInformation("Mail from {From} to {To}: {Subject}", mail.From, mail.To, mail.Subject);
        return Task.CompletedTask;
    }
}

// in ConfigureServices
services.TryAddEnumerable(ServiceDescriptor.Singleton<IMailTransport, LogMailTransport>());
```

The settings page offers the four built-in providers only. Select your own by its name as the default: `Coworkee:Settings:Defaults:Mail.Provider` = `log`. Its credentials, if it needs any, come from your own settings or configuration; the system checks no required values for a provider it does not know. The same works for a service with an HTTP API such as Amazon SES: implement `SendAsync` with an `HttpClient` from `IHttpClientFactory` and sign the request the way the service demands.

Locally the app host points the SMTP settings to Mailpit (`Coworkee:Settings:Defaults:Mail.Smtp.Host` and `Mail.Smtp.Port`); a deployment takes the mail server as parameters.

## Own templates

Besides the templates of the modules, administrators create their own under **Administration > Communication > Mail templates** (`/cw/admin/mail/templates`, permission `Mail.Templates.Manage`). **New template** asks for a name (letters, digits, ., _ and -; it cannot change later and cannot repeat a template of the system or of the tenant), a display name and a description; the editor opens right after. The copy button next to a template creates a custom template from its text in all languages, under a free name like Identity.Welcome.copy. Own templates are marked *custom*; only they can be deleted, which also removes their texts. Users of the system tenant can tick **Global**: the template is then available to every tenant.

### Editing a template

![Template editor with the back link, Send test to me and Send…](../assets/screenshots/mail-template-editor-light.png){ .shot }

The body has two modes, switched above the editor. **Visual** is a rich text editor with the formatting a mail client shows (headings, bold, italic, underline, strike, colors, lists, quotes, links). Placeholders are chips showing their name: type `{` (or `{{`, the second brace is not typed), press Ctrl+Space or use the toolbar button *Insert placeholder*, then pick one from the list (it filters while you type, also for `user.first`). **Source** is a code editor for the HTML and Scriban text: typing `{{` or pressing Ctrl+Space anywhere suggests the placeholders and the statements `if`, `else`, `end` and `for`; a pick replaces the typed braces and the ones the editor closed by itself, so nothing is doubled, and every `{{ ... }}` is highlighted. The stored body is always plain Scriban text, a chip is saved as `{{ user.first_name }}`. Both take the whole height of the window next to the placeholder list.

The visual editor is TipTap by default. Administrators switch every rich text editor of the library to Quill with the setting **Rich text editor** (`Editors.RichTextEditor`, *Settings → System*); placeholders, the mention list, light and dark mode work the same in both. Code (HTML source, CSS) always stays in the code editor. Your own pages get the same choice with `<RichTextEditor @bind-Value="..." Modules="..." />`: it renders the engine of the setting (or the one in `Engine`) and hands each engine the modules it understands, a `MentionModule<T>` fits both. Both editors only keep the markup they know, so pasted scripts or unknown tags do not survive; the server escapes placeholders when it renders.

**Preview** opens a sheet on the right that stays open while you type and renders the mail with the sample data a moment after each change. It shows the inbox line (subject and the first words) and switches between desktop and phone width and between a light and a dark mail client (the dark one inverts the colours roughly the way mail apps do, good enough to spot unreadable text). **Send test to me** asks once with your address (the one of your session) and then mails the saved version with the sample data to it. **Reset to default** asks before it removes the override. The back button at the top left returns to the template list.

The editor marks unsaved changes and asks before you leave the page or switch the language with them. **Version history** (the clock button) lists every saved version of this language with who saved it and when, read from the audit trail, so also versions from before a reset. Pick one to see what changed between it and the editor, line by line; **Restore into the editor** puts it back as unsaved text, and *Save* keeps it. API: `GET /api/v1/mail/templates/{name}/{culture}/history`.

The visual editor rewrites markup, so everything it would change becomes a protected chip (dashed border) that keeps its source byte for byte when you save: every Scriban statement on its own (`if x`, `else`, `end`, `for item in list`, also `while`, `case`, `capture`, `with`, `func`, `tablerow` and comments), a styled button or any element with tags, attributes or styles the editor does not keep (*Button: Confirm email*, `<div>`, `<img>`, comments), a table (*Table*) and a list with statements between its items (*List*). Text formatting, paragraphs, headings, lists, quotes, links and the styles `color`, `background-color` and `text-align` stay editable, so the text around the chips can be changed; a chip can be deleted, but not edited, for that switch to Source. Only a whole document (`<html>`, `<head>`, `<body>`, the layout) or an element that is never closed opens in Source with the Visual button disabled; switching from Visual to Source is always possible. Placeholders the template does not know stay plain text in the visual editor.

The same editor writes the HTML pages of the [CMS](cms.md#writing-pages): `MailBodyEditor` is a component of `Coworkee.Client.Blazor` your own pages can use too. `Placeholders="false"` edits plain HTML: no placeholder list, no `{` suggestions, the editor takes the full width, and the visual mode keeps layout markup (containers, lists, inline elements and images with class, `role`, `aria-*` and their other attributes; `TiptapLayoutModule`, always TipTap) instead of turning it into chips. `ContentClass` puts CSS classes on its text area, so content styles apply while writing (the CMS passes `cw-cms-content`). `Label` names the source editor (default *Body*), `Height` sets its height, and `InsertHtmlAsync(html)` puts markup at the cursor, in Visual as a protected chip:

```razor
<MailBodyEditor @ref="_editor" @bind-Value="_html" Placeholders="false" Label="@L["Content"]" Height="480px" />
<MudButton OnClick="InsertAsync">@L["Insert"]</MudButton>

@code {
    private MailBodyEditor _editor = null!;
    private string _html = "";

    private Task InsertAsync() => _editor.InsertHtmlAsync("<cw-sign-in></cw-sign-in>");
}
```

`EditChip` makes the protected chips of Visual clickable: it gets the chip's source and returns what replaces it, or null to keep it. The CMS opens the web component's attribute dialog with it:

```razor
<MailBodyEditor @bind-Value="_html" Placeholders="false" EditChip="EditAsync" />

@code {
    private Task<string?> EditAsync(string source) =>
        Task.FromResult(source.StartsWith("<cw-sign-in", StringComparison.Ordinal) ? "<cw-sign-in outlined></cw-sign-in>" : null);
}
```

Next to the editor the **Placeholders** list shows every variable of the template with its type and a sample value. A click inserts it at the cursor: as a chip in Visual, as `{{ name }}` in Source. A list (for example the notifications of a digest) inserts a loop skeleton `{{ for item in list }} ... {{ end }}` in Source; its members (listed as list[].title) insert as {{ item.title }}. In Visual both are added at the end of the source, because loops cannot be built visually. The button next to the subject appends a placeholder to the subject. Own templates use the recipient model (`user.first_name`, `user.display_name`, `app.name` and the other values of the list); a *Reset to default* button exists for the templates of modules only, own templates have no default.

### Sending a template for real

**Send…** next to **Send test to me** (with `Mail.Campaigns.Send` and `Identity.Users.View` besides `Mail.Templates.Manage`) sends the template to users right away, any template of a module or your own. A wizard of three steps leads through it:

1. **Recipients**: the user selection of the library (`CoworkeeUserSelection`, see [User selections](../fundamentals/event-targets.md#user-selections)): everyone the filter of the users table matches (facets, search, roles, groups with their sub-groups), single users left out or added by hand, with the count of the server.
2. **Values**: only what the template reads. The server parses the template's subjects and bodies of every language (Scriban) and cuts its sample model down to the values they use (`MailTemplateDto.SendModel`): a template that shows `shipment.number` and `shipment.eta` asks for these two, not for the whole shipment; in a loop `{{ for c in shipment.containers }}{{ c.number }}{{ end }}` each container asks for its number. The form is the MudBlazor.Extensions object editor (`MudExStructuredDataEditor`) with a readable label per field, a group per object and the sample as hint; the switch **JSON** edits the same values in the code editor (Monaco). The fields of `user` (`first_name`, `last_name`, `display_name`, `email`, `culture`) and `unsubscribe_url` are never asked for: the send fills them for each recipient.
3. **Preview and send** renders the mail of the first recipient, shows how many get it and how many are left out, and pages through the recipients ("1 of 37", the mail of each one with his values); **Send to N users** queues one mail per recipient, in his language, through the mail log (`OutgoingMail`, delivery as every other mail).

`POST /api/v1/mail/templates/{name}/send/preview?index=n` renders the mail of the recipient at `n` in send order (`MailTemplateSendPreviewDto.Recipient` names him). `MailTemplateUsage.Read(texts)` and `MailTemplateUsage.SendModel(sampleJson, usage)` (Coworkee.Mailing) do the cut for own pages.

Who gets it follows the campaign rules: users without an address, locked and deactivated users and users who turned off **Receive newsletters** are left out. One send reaches at most 1,000 users; more go through a campaign. The layout cannot be sent.

Permissions: `Mail.Templates.Manage` and `Mail.Campaigns.Send` (the right to mail many users), plus `Identity.Users.View` because the recipients are picked from the users. A send for real is a mailing, not a notification, so it does not need `Notifications.Send`.

API: `POST /api/v1/mail/templates/{name}/send/preview` and `POST /api/v1/mail/templates/{name}/send` with `{ "recipients": { ...user selection... }, "model": "{ \"login_url\": \"https://...\" }" }` (`model` is the JSON object as text, null for the sample; `MailTemplateDto.SampleModel` has the sample); the send answers the number of queued mails (`ICoworkeeApi.PreviewMailTemplateSendAsync`, `SendMailTemplateAsync`). Campaigns take the same selection as recipient source `Selection` (`RecipientSourceDto.Selection`).

### Languages of a template

A template has one variant per language; the *Languages* column lists them with their flags (highlighted: changed here). In the editor the same languages sit as chips next to the title: a click opens that variant, the translate button next to them adds one. A language switched on later on the Languages page gets no variant by itself. **Add language** (the translate button of a template) asks for the language, from which existing variant to start, and whether to machine translate: with a translation service set up under the translation settings, only the texts between the HTML tags are translated, and tags, styles and `{{ ... }}` placeholders stay as they are; without one the variant starts as a copy. The editor of the new variant opens right after, so check the text there. An added language can be removed with the cross on its chip; the shipped languages of a module template are reset in the editor instead, and the last language of an own template stays. The button is off when every active language already has a variant.

A mail in a language without a variant falls back step by step: the language (de-AT), its parent (de), the default language (of the tenant, else of the system, else the default of the Languages page) and its parent, English, and for own templates the oldest variant. API: `POST /api/v1/mail/templates/{name}/{culture}` with `{ "from": "en", "translate": true }` adds a variant, `DELETE` on the same path removes it.

## Campaigns

**Administration > Communication > Mail campaigns** (`/cw/admin/mail/campaigns`, permission `Mail.Campaigns.Send`) sends one of your own templates to many users of your tenant. A campaign only ever reaches users of the tenant of the person who sends it, also for the system tenant. Built-in templates cannot be sent, they need their own model; copy one to get an own template first.

**New campaign** opens a wizard with three steps:

1. **Template**: choose an own template and name the campaign.
2. **Recipients**: choose who gets it, see below. The box under the choice always shows how many users that is, how many were excluded, and the first ones.
3. **Send**: summary, **Send test to me** (sends the template to your own address, its footer links your real unsubscribe page), **Send now** or **Schedule** with a date and time. Both ask once more with the number of recipients. The time is the wall clock time of your browser; a time more than a minute in the past is refused.

Recipients come from one of these sources:

- **Smart list**: a preset (all active users; not signed in for more than N days, default 30; never signed in; signed up in the last N days; e-mail not confirmed; members of roles; deactivated users), a **saved list**, or a **custom query** built with the same query builder as the advanced filter of the user table. **Save as list** stores a query under a name for later campaigns; a saved list is copied into a campaign, so editing or deleting it later does not change a campaign that is already scheduled.
- **Manual selection**: the user table with checkboxes. Search, facets and the advanced filter narrow it first. **Select all matching** switches from the ticked rows to every user matching the current filter, also those on other pages. The selection then follows the filter: searching or filtering further changes who is meant, until you tick or untick a row.

A custom query and a manual selection also need the right to view users (`Identity.Users.View`), because they let you pick people by name. With only `Mail.Campaigns.Send` the presets work, and the preview shows the counts without the names.

Users without an e-mail address, locked users and users who turned off **Receive newsletters** are never mailed; deactivated users only with the preset *Deactivated users*. They are counted as excluded. Recipients are resolved when the campaign starts, not when you choose them, so a scheduled campaign reaches the users of that moment. Each mail is rendered in the recipient's language: the user's, else the tenant's, else the default.

Every campaign mail ends with an unsubscribe link. It opens a confirmation page without sign-in; confirming turns off the setting **Receive newsletters** (`Mail.Newsletters`, on by default) for that user. Users can switch the setting back on in their own settings. The link carries a signed token and does not expire; the token is protected with the shared Data Protection key ring in the database, so links keep working across redeploys and hosts. The confirmation is a plain form post; the web app (BFF) lets it through without the usual `X-CSRF` header because the path is listed in `Coworkee:Bff:CsrfExemptPaths` (default `/api/v1/mail/unsubscribe` and `/api/v1/reports/subscriptions/unsubscribe`), the token alone authorizes it.

The list shows each campaign with its status, `Sent/Total`, and a red *failed* count when some mails could not be delivered, and refreshes every five seconds while one is sending. A campaign that is due but still *Scheduled* ten minutes later was not picked up: the list shows a warning and stops refreshing it, check that the background worker is running. A **draft** (a wizard that was left before sending) has an **Edit** button that reopens the wizard with its template, name and recipients; recipients the wizard cannot show again (ticked users, a filter of the user table) stay as saved until you change the selection. The log button opens the mail log filtered to that campaign (`/cw/admin/mail/log?campaign=<id>`). **Cancel** is offered for scheduled and sending campaigns: no further recipients are queued and mails still waiting in the queue are removed; mails already sent stay sent. Other campaigns can be deleted.

!!! warning
    Links in campaign mails need an absolute address. Set `Coworkee:Notifications:PublicAppUrl` (for example `https://app.example.com`); without it a campaign cannot be started or scheduled. The unsubscribe token is protected with ASP.NET Core Data Protection: when the campaign job runs in another host than the web app, both must share the same Data Protection key ring, otherwise links do not open.

## Permissions

| Permission | Allows |
|---|---|
| `Mail.Templates.Manage` | *Mail templates*: own templates, texts, languages, preview and test mails |
| `Mail.Log.View` | *Mail log*, `GET /api/v1/mail/outgoing`, OData `Mails` |
| `Mail.Log.Manage` | (includes `Mail.Log.View`) the content of logged mails and sending failed ones again, `GET /api/v1/mail/outgoing/{id}`, `POST /api/v1/mail/outgoing/retry` |
| `Mail.Campaigns.Send` | *Mail campaigns*: create, schedule, cancel; custom queries and manual selection also need `Identity.Users.View`; with `Mail.Templates.Manage` and `Identity.Users.View` sending a template for real |
| `Settings.Manage` | *Mail settings*: provider, credentials, sender, whitelist, test mail |
