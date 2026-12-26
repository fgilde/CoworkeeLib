# Mailing

Mails are templates with a model. Modules define them with default texts per culture, and administrators can override subject and body in the UI. A mail is queued and sent by a background job, which retries failed attempts. Every mail is listed in the mail log.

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

Templates use [Scriban](https://github.com/scriban/scriban). The sample model fills the preview and the *Send test to me* button of the template editor. An `en` default is required. Register the contributor with `services.AddSingleton<IMailTemplateContributor, OrderMailTemplates>()`.

`QueueAsync` renders the mail and adds it to the caller's unit of work. Inside a command, the pipeline saves it together with the command's changes, so a refused command sends nothing. Other code calls `IUnitOfWork.SaveChangesAsync`. The overload with six parameters also takes a campaign id.

A model is an object, a dictionary (`Dictionary<string, object?>`) or a JSON object (`JsonElement`), for example one stored with a waiting mail. In each case, names are converted to lower case with underscores (`OrderNumber` becomes `order_number`), and text values are HTML-escaped in the body. The layout only links an `unsubscribe_url` of the model if it is an absolute http(s) address. [Notification types](realtime.md#mail-templates-per-type-and-delay-per-tenant) render their template with such a model.

### Attachments

```csharp
await mails.QueueWithAttachmentsAsync(customer.Email, "Orders.Invoice", model, culture: null,
    [new MailAttachment("invoice-A-1001.pdf", "application/pdf", pdfBytes)], ct);
```

The files are kept with the mail in `cw.OutgoingMailAttachments` until it is sent. Together they may be at most 10 MB (`MailAttachment.MaxTotalBytes`); more throws an `ArgumentException`. All four built-in providers send them. Your own `IMailSender` implementations throw `NotSupportedException` if they do not override the method.

### Templates of the library

| Template | Sent by |
|---|---|
| `Layout` | the frame around every mail (header, footer, `unsubscribe_url`) |
| `Identity.ConfirmEmail`, `Identity.ResetPassword`, `Identity.RegistrationPending`, `Identity.RegistrationApproved`, `Identity.Welcome`, `Identity.Invitation`, `Identity.ChangeEmail`, `Identity.EmailChangeNotice` | the account and the user administration |
| `Notifications.Notification`, `Notifications.Digest` | a notification by mail and the daily digest, see [Realtime and notifications](realtime.md) |
| `Data.Export` | a mailed or scheduled export (`IExportMailer`); the file is attached if it fits into 10 MB, otherwise it stays in the owner's job list, see [import and export](../web/import-export.md) |
| `Reports.Subscription` | report subscriptions, see [Reporting](reporting.md#subscriptions-by-mail) |

Administrators change them under *Mail templates*, just like templates of their own.

## Delivery and the mail log

A queued mail starts the background job `SendMailJob` on the queue `mail`. The job resolves the provider and its values for the mail's tenant (see [Own server per tenant](#own-server-per-tenant)), checks the whitelist and hands the mail to the transport. A mail goes through these states:

| Status | Meaning |
|---|---|
| `Queued` | waiting for the job, also between two attempts |
| `Sending` | an instance claimed it (`SendingSince`) |
| `Sent` | the provider accepted it (`SentAt`) |
| `Failed` | every attempt failed; the last error (secrets masked) is in `LastError` |
| `Skipped` | the recipient is not on the whitelist (`Recipient is not on the whitelist.`); nothing was sent |

A failed attempt is retried like every background job: `Coworkee:Jobs:Attempts` (3) attempts, waiting `Coworkee:Jobs:RetryDelaysInSeconds` (10, 60, 300) in between.

The whitelist `Mail.Whitelist` contains addresses and `@domain` entries, one per line (commas and semicolons separate too). If it is empty, every recipient is allowed. Use it on test systems that hold copies of real data.

If a sender stops between handing the mail to the provider and saving the result (a crash, a restart), the mail stays in `Sending`. Nobody knows then whether the provider sent it. The recurring job `coworkee-mail-stuck-sending` (every five minutes) decides what happens, based on `Coworkee:Mail`:

| Setting | Default | |
|---|---|---|
| `SendingTimeout` | `00:30:00` | a mail in `Sending` longer than this is stuck |
| `RetryStuckSending` | `false` | `false`: the mail becomes `Failed` with *Delivery unknown: ... may have been sent* and is never sent again. `true`: it is queued again and sent once more |

With the default, no mail is sent twice, but one may be lost: check the mail log for *Delivery unknown* and resend by hand. Turn on `RetryStuckSending` where a lost mail is worse than a duplicate (sign-in codes, password resets). Keep `SendingTimeout` above the longest time your provider takes for a mail.

**Administration > Communication > Mail log** (`/cw/admin/mail/log`, permission `Mail.Log.View`) lists the mails of your own tenant with status, attempts and error. You can filter by status or campaign (`?campaign=<id>`). API: `GET /api/v1/mail/outgoing?status=Failed&campaignId=...` (paged) and the OData set `Mails` (without the body).

With the [Retention](retention.md) module, the target `mail-log` deletes old mails. It has no default: mails are kept until you set a number of days. Queued and sending mails always stay.

The personal data export lists the mails sent to the user's address in their tenant (section `mails`). Erasing removes them there; mails of another tenant to the same address stay.

![Mail log with two failed mails selected for a retry](../assets/screenshots/mail-log-light.webp){ .shot }
![A logged mail in the preview sheet](../assets/screenshots/mail-log-preview-light.webp){ .shot }

With `Mail.Log.Manage`, each row of the log has a button that shows the mail as the recipient got it (or would have got it). You see the subject and the HTML body exactly as the sender handed them to the provider; both are stored with the mail. They open in the sandboxed preview sheet of the template editor, where no script of the mail runs. The permission is separate from `Mail.Log.View` because bodies hold live links such as password resets.

Failed mails can be sent again:

- **Retry** on a failed row
- **Retry N selected** for the ticked rows (only their failed ones count)
- **Retry all failed** (asks first; on a log filtered to a campaign, only that campaign's mails)

A retried mail goes back to *Queued* with all its attempts and no error, and the sender picks it up like a new mail. The log of every administrator is updated at once. The server only retries `Failed` mails of your own tenant and ignores other ids.

API: `GET /api/v1/mail/outgoing/{id}` (`RenderedMailDto`) and `POST /api/v1/mail/outgoing/retry` with `{ "ids": [...] }` (at most 1000), `{ "campaignId": "..." }` or `{}` for every failed mail. The response is the number of queued mails (`ICoworkeeApi.GetOutgoingMailAsync`, `RetryOutgoingMailsAsync`).

```csharp
// in your own page or job: send the failed mails of a campaign again
var queued = await api.RetryOutgoingMailsAsync(new RetryOutgoingMailsRequest(CampaignId: campaignId));
```

## Providers

All mails are sent through one *provider*, chosen with `Mail.Provider`. The other settings belong to the provider and are in the same group. Every provider needs a sender address (`Mail.From`). The optional whitelist (`Mail.Whitelist`, one address or `@domain` per line, empty allows everyone) applies to all of them.

| Provider | Value | Settings | Notes |
|---|---|---|---|
| SMTP | `smtp` (default) | `Mail.Smtp.Host` (required), `Mail.Smtp.Port` (25), `Mail.Smtp.UseSsl`, `Mail.Smtp.UserName`, `Mail.Smtp.Password` | the keys are the same as before, so there is nothing to migrate; without SSL the connection upgrades with STARTTLS when the server offers it |
| SendGrid | `sendGrid` | `Mail.ApiKey` (required) | an API key with the *Mail Send* permission |
| Mailgun | `mailgun` | `Mail.ApiKey` and `Mail.Mailgun.Domain` (both required), `Mail.Mailgun.Region` (`us` or `eu`, default `us`) | the region must match the one of your Mailgun account: EU accounts use `api.eu.mailgun.net` |
| Mailchimp Transactional | `mailchimp` | `Mail.ApiKey` (required) | the key of **Mailchimp Transactional** (formerly Mandrill, `mandrillapp.com`), not of Mailchimp marketing: it is a paid add-on of a Mailchimp account that you create under *Transactional* and whose keys are *not* the marketing API keys. A marketing key is rejected |

The HTTP providers call the service's REST API directly with `IHttpClientFactory`, so you need no extra package. `Mail.Smtp.Password` and `Mail.ApiKey` are secrets: they are encrypted at rest and never sent to the client. If a provider rejects a mail, the attempt fails and is retried, see [Delivery and the mail log](#delivery-and-the-mail-log); the message (with the key masked) is in the mail log.

## The mail settings page

**Administration > Communication > Mail settings** (`/cw/admin/mail-settings`, permission `Settings.Manage`) replaces the Mail tab of the settings page. You choose the provider, fill in its fields, set sender and whitelist and save. Changes apply to the next mail, without a restart.

**Send test mail** sends a mail to your own address with the values currently in the form, saved or not, and shows the result. An empty secret field keeps the stored key, so you can test without typing it again. If the test fails, you see the provider's answer. Tenants (see below) only see a short message: a tenant chooses its own host and must not read the network errors of the server.

## Own server per tenant

Tenants send through the system's server by default. The setting `Mail.UseOwnServer` (scope tenant, off by default) lets a tenant use its own server. Tenant administrators see the switch on the mail settings page. When it is on, they also see the same form for provider and credentials.

- With the switch **on**, every value comes from the tenant: provider, credentials, sender and whitelist. With it **off**, every value comes from the system. The two are never mixed, so a tenant never sends with the system's password and a sender of its own.
- When a tenant switches it off, its values are kept. They apply again when it is switched back on, without typing them in.
- The values the provider needs (SMTP host, API key, Mailgun domain) must be stored in the tenant itself. A deployment default such as `Coworkee:Settings:Defaults:Mail.Smtp.Host` does not count. Otherwise a tenant would send through the system's server while believing it uses its own. The mail fails with *... is not configured.* instead.
- The system tenant always uses the system settings.

## Sending and own transports

A background job takes the queued mail, resolves the connection (provider and values) for the mail's tenant and hands it to the `IMailTransport` whose `Provider` matches.

!!! warning "Breaking change"
    `ISmtpTransport` is gone. `IMailTransport` replaces it, with one implementation per provider; there is no obsolete shim. The settings keys `Mail.Smtp.*`, `Mail.From` and `Mail.Whitelist` are unchanged, so stored values keep working. If your code implemented or replaced `ISmtpTransport`, implement `IMailTransport` instead.

```csharp
public interface IMailTransport
{
    string Provider { get; }

    Task SendAsync(MailEnvelope mail, MailConnection connection, CancellationToken cancellationToken);
}
```

`MailEnvelope` holds `From`, `To`, `Subject`, `HtmlBody` and the attached `Files` (`MailAttachment`: file name, content type, bytes). Attachments are queued with `IMailSender.QueueWithAttachmentsAsync`, at most 10 MB per mail, and kept with the mail in `cw.OutgoingMailAttachments`; the four built-in providers send them. `MailConnection` holds the provider name and the resolved values by setting name (`connection[MailSettings.ApiKey]`, null when empty).

To fail the mail, throw an exception; the job retries it. A transport with a name of its own is a new provider. This one writes mails to the log, which is handy in tests:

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

The settings page only offers the four built-in providers. Select your own by its name as the default: `Coworkee:Settings:Defaults:Mail.Provider` = `log`. If it needs credentials, they come from your own settings or configuration; the system checks no required values for a provider it does not know. The same works for a service with an HTTP API such as Amazon SES: implement `SendAsync` with an `HttpClient` from `IHttpClientFactory` and sign the request the way the service demands.

Locally, the app host points the SMTP settings to Mailpit (`Coworkee:Settings:Defaults:Mail.Smtp.Host` and `Mail.Smtp.Port`). In a deployment, the mail server is set through parameters.

## Own templates

Besides the templates of the modules, administrators can create their own under **Administration > Communication > Mail templates** (`/cw/admin/mail/templates`, permission `Mail.Templates.Manage`).

- **New template** asks for a name, a display name and a description; the editor opens right after. The name may contain letters, digits, ., _ and -. It cannot be changed later and must differ from every template of the system and of the tenant.
- The copy button next to a template creates a custom template from its text in all languages, under a free name like Identity.Welcome.copy.
- Own templates are marked *custom*. Only they can be deleted, which also removes their texts.
- Users of the system tenant can tick **Global**: the template is then available to every tenant.

### Editing a template

![Template editor with the back link, Send test to me and Send…](../assets/screenshots/mail-template-editor-light.png){ .shot }

The body has two modes, which you switch above the editor. Both use the whole height of the window next to the placeholder list. The stored body is always plain Scriban text; a chip is saved as `{{ user.first_name }}`.

- **Visual** is a rich text editor with the formatting a mail client shows (headings, bold, italic, underline, strike, colors, lists, quotes, links). Placeholders are chips showing their name. To insert one, type `{` (or `{{`, the second brace is not typed), press Ctrl+Space or use the toolbar button *Insert placeholder*, then pick it from the list. The list filters while you type, also for `user.first`.
- **Source** is a code editor for the HTML and Scriban text. Typing `{{` or pressing Ctrl+Space anywhere suggests the placeholders and the statements `if`, `else`, `end` and `for`. Your pick replaces the braces you typed and the ones the editor closed by itself, so nothing is doubled. Every `{{ ... }}` is highlighted.

The visual editor is TipTap by default. With the setting **Rich text editor** (`Editors.RichTextEditor`, *Settings → System*), administrators switch every rich text editor of the library to Quill. Placeholders, the mention list, light and dark mode work the same in both. Code (HTML source, CSS) always stays in the code editor.

Your own pages get the same choice with `<RichTextEditor @bind-Value="..." Modules="..." />`. It renders the engine of the setting (or the one in `Engine`) and passes each engine the modules it understands; a `MentionModule<T>` fits both. Both editors only keep the markup they know, so pasted scripts or unknown tags are removed. The server escapes placeholders when it renders.

**Preview** opens a sheet on the right that stays open while you type. A moment after each change it renders the mail with the sample data. It shows the inbox line (subject and the first words) and switches between desktop and phone width and between a light and a dark mail client. The dark one inverts the colors roughly the way mail apps do, which is good enough to spot unreadable text.

**Send test to me** asks once, showing your address (the one of your session), and then mails the saved version with the sample data to it. **Reset to default** asks before it removes the override. The back button at the top left returns to the template list.

The editor marks unsaved changes and asks before you leave the page or switch the language. **Version history** (the clock button) lists every saved version of this language with who saved it and when. It is read from the audit trail, so it also has versions from before a reset. Pick one to see line by line what changed between it and the editor. **Restore into the editor** puts it back as unsaved text, and *Save* keeps it. API: `GET /api/v1/mail/templates/{name}/{culture}/history`.

The visual editor rewrites markup. Everything it would change therefore becomes a protected chip (dashed border), whose source is kept byte for byte when you save:

- every Scriban statement on its own (`if x`, `else`, `end`, `for item in list`, also `while`, `case`, `capture`, `with`, `func`, `tablerow` and comments)
- a styled button or any element with tags, attributes or styles the editor does not keep (*Button: Confirm email*, `<div>`, `<img>`, comments)
- a table (*Table*)
- a list with statements between its items (*List*)

Text formatting, paragraphs, headings, lists, quotes, links and the styles `color`, `background-color` and `text-align` stay editable, so you can change the text around the chips. You can delete a chip but not edit it; switch to Source for that.

Only a whole document (`<html>`, `<head>`, `<body>`, the layout) or an element that is never closed opens in Source with the Visual button disabled. Switching from Visual to Source is always possible. Placeholders the template does not know stay plain text in the visual editor.

The HTML pages of the [CMS](cms.md#writing-pages) are written in the same editor: `MailBodyEditor` is a component of `Coworkee.Client.Blazor` that your own pages can use too. Its parameters:

- `Placeholders="false"` edits plain HTML: there is no placeholder list and no `{` suggestions, and the editor takes the full width. The visual mode then keeps layout markup instead of turning it into chips (containers, lists, inline elements and images with class, `role`, `aria-*` and their other attributes; `TiptapLayoutModule`, always TipTap).
- `ContentClass` puts CSS classes on its text area, so content styles apply while writing (the CMS passes `cw-cms-content`).
- `Label` names the source editor (default *Body*), `Height` sets its height.

`InsertHtmlAsync(html)` puts markup at the cursor, in Visual as a protected chip:

```razor
<MailBodyEditor @ref="_editor" @bind-Value="_html" Placeholders="false" Label="@L["Content"]" Height="480px" />
<MudButton OnClick="InsertAsync">@L["Insert"]</MudButton>

@code {
    private MailBodyEditor _editor = null!;
    private string _html = "";

    private Task InsertAsync() => _editor.InsertHtmlAsync("<cw-sign-in></cw-sign-in>");
}
```

`EditChip` makes the protected chips of Visual clickable. It gets the chip's source and returns the replacement, or null to keep the chip. The CMS uses it to open the attribute dialog of a web component:

```razor
<MailBodyEditor @bind-Value="_html" Placeholders="false" EditChip="EditAsync" />

@code {
    private Task<string?> EditAsync(string source) =>
        Task.FromResult(source.StartsWith("<cw-sign-in", StringComparison.Ordinal) ? "<cw-sign-in outlined></cw-sign-in>" : null);
}
```

Next to the editor, the **Placeholders** list shows every variable of the template with its type and a sample value. A click inserts it at the cursor: as a chip in Visual, as `{{ name }}` in Source. The button next to the subject appends a placeholder to the subject.

In Source, a list (for example the notifications of a digest) inserts a loop skeleton `{{ for item in list }} ... {{ end }}`; its members (listed as list[].title) insert as {{ item.title }}. In Visual, both are added at the end of the source, because loops cannot be built visually.

Own templates use the recipient model (`user.first_name`, `user.display_name`, `app.name` and the other values of the list). They have no default, so the *Reset to default* button only exists for the templates of modules.

### Sending a template for real

**Send…** next to **Send test to me** sends the template to users right away. This works for any template, of a module or your own. It needs `Mail.Campaigns.Send` and `Identity.Users.View` besides `Mail.Templates.Manage`. A wizard leads through three steps:

1. **Recipients** is the user selection of the library (`CoworkeeUserSelection`, see [User selections](../fundamentals/event-targets.md#user-selections)). You get everyone the filter of the users table matches (facets, search, roles, groups with their sub-groups) and can leave out or add single users by hand. The count comes from the server.
2. **Values** asks only for what the template reads. The server parses the template's subjects and bodies of every language (Scriban) and reduces its sample model to the values they use (`MailTemplateDto.SendModel`). A template that shows `shipment.number` and `shipment.eta` asks for these two, not for the whole shipment. In a loop `{{ for c in shipment.containers }}{{ c.number }}{{ end }}`, each container asks for its number. The form is the MudBlazor.Extensions object editor (`MudExStructuredDataEditor`) with a readable label per field, a group per object and the sample as hint. The switch **JSON** edits the same values in the code editor (Monaco). You are never asked for the fields of `user` (`first_name`, `last_name`, `display_name`, `email`, `culture`) and `unsubscribe_url`: they are filled in for each recipient.
3. **Preview and send** renders the mail of the first recipient and shows how many get it and how many are left out. You can page through the recipients ("1 of 37") and see each one's mail with their values. **Send to N users** queues one mail per recipient, in their language, through the mail log (`OutgoingMail`, delivered like every other mail).

`POST /api/v1/mail/templates/{name}/send/preview?index=n` renders the mail of the recipient at `n` in send order (`MailTemplateSendPreviewDto.Recipient` names them). To reduce a sample model in the same way for your own pages, use `MailTemplateUsage.Read(texts)` and `MailTemplateUsage.SendModel(sampleJson, usage)` (Coworkee.Mailing).

The recipients follow the campaign rules: users without an address, locked and deactivated users and users who turned off **Receive newsletters** are left out. One send reaches at most 1,000 users; for more, use a campaign. The layout cannot be sent.

Permissions: `Mail.Templates.Manage` and `Mail.Campaigns.Send` (the permission to mail many users), plus `Identity.Users.View` because the recipients are picked from the users. Sending for real is a mailing and not a notification, so it does not need `Notifications.Send`.

API: `POST /api/v1/mail/templates/{name}/send/preview` and `POST /api/v1/mail/templates/{name}/send` with `{ "recipients": { ...user selection... }, "model": "{ \"login_url\": \"https://...\" }" }`. `model` is the JSON object as text, or null for the sample (`MailTemplateDto.SampleModel`). The send returns the number of queued mails (`ICoworkeeApi.PreviewMailTemplateSendAsync`, `SendMailTemplateAsync`). Campaigns accept the same selection as recipient source `Selection` (`RecipientSourceDto.Selection`).

### Languages of a template

A template has one variant per language. The *Languages* column lists them with their flags (highlighted: changed here). In the editor, the same languages are chips next to the title: a click opens that variant, and the translate button next to them adds one. If a language is switched on later on the Languages page, it does not get a variant by itself.

**Add language** (the translate button of a template) asks for the language, the existing variant to start from, and whether to machine translate. If a translation service is set up in the translation settings, only the texts between the HTML tags are translated; tags, styles and `{{ ... }}` placeholders stay as they are. Without a service, the variant starts as a copy. The editor of the new variant opens right after, so check the text there. The button is off when every active language already has a variant.

You can remove an added language with the cross on its chip. The shipped languages of a module template are reset in the editor instead, and the last language of an own template stays.

If a mail's language has no variant, the first match in this order is used:

1. the language (de-AT)
2. its parent (de)
3. the default language (of the tenant, else of the system, else the default of the Languages page) and its parent
4. English
5. for own templates, the oldest variant

API: `POST /api/v1/mail/templates/{name}/{culture}` with `{ "from": "en", "translate": true }` adds a variant, `DELETE` on the same path removes it.

## Campaigns

**Administration > Communication > Mail campaigns** (`/cw/admin/mail/campaigns`, permission `Mail.Campaigns.Send`) sends one of your own templates to many users of your tenant. A campaign only ever reaches users of the sender's tenant; this also applies to the system tenant. Built-in templates cannot be sent because they need their own model; copy one to get an own template first.

**New campaign** opens a wizard with three steps:

1. **Template**: choose an own template and name the campaign.
2. **Recipients**: choose who gets it, see below. The box under the choice always shows how many users that is, how many were excluded, and the first ones.
3. **Send**: summary, **Send test to me** (sends the template to your own address; its footer links to your real unsubscribe page), **Send now** or **Schedule** with a date and time. Both ask once more with the number of recipients. The time is the wall clock time of your browser; a time more than a minute in the past is refused.

Recipients come from one of these sources:

- **Smart list** offers three ways to define the recipients:
    - a preset: all active users; not signed in for more than N days, default 30; never signed in; signed up in the last N days; e-mail not confirmed; members of roles; deactivated users
    - a **saved list**
    - a **custom query**, built with the same query builder as the advanced filter of the user table. **Save as list** stores it under a name for later campaigns.

    A saved list is copied into a campaign, so editing or deleting it later does not change a campaign that is already scheduled.
- **Manual selection** is the user table with checkboxes. Search, facets and the advanced filter narrow it first. **Select all matching** switches from the ticked rows to every user matching the current filter, also those on other pages. The selection then follows the filter: if you search or filter further, other users are selected, until you tick or untick a row.

A custom query and a manual selection also need the permission to view users (`Identity.Users.View`), because they let you pick people by name. With only `Mail.Campaigns.Send` the presets work, and the preview shows the counts without the names.

Users without an e-mail address, locked users and users who turned off **Receive newsletters** are never mailed; deactivated users only with the preset *Deactivated users*. They are counted as excluded. The recipients are determined when the campaign starts, not when you choose them, so a scheduled campaign reaches the users that match at that moment. Each mail is rendered in the recipient's language: the user's, else the tenant's, else the default.

Every campaign mail ends with an unsubscribe link. It opens a confirmation page without sign-in; confirming turns off the setting **Receive newsletters** (`Mail.Newsletters`, on by default) for that user. Users can switch it back on in their own settings.

The link contains a signed token and does not expire. The token is protected with the shared Data Protection key ring in the database, so links keep working across redeploys and hosts. The confirmation is a plain form post. The web app (BFF) accepts it without the usual `X-CSRF` header because the path is listed in `Coworkee:Bff:CsrfExemptPaths` (default `/api/v1/mail/unsubscribe` and `/api/v1/reports/subscriptions/unsubscribe`); the token alone authorizes it.

The list shows each campaign with its status, `Sent/Total`, and a red *failed* count when some mails could not be delivered. It refreshes every five seconds while a campaign is sending. If a campaign is still *Scheduled* ten minutes after it was due, it was not picked up: the list shows a warning and stops refreshing it. Check that the background worker is running.

- A **draft** (a wizard that was left before sending) has an **Edit** button that reopens the wizard with its template, name and recipients. Recipients the wizard cannot show again (ticked users, a filter of the user table) stay as saved until you change the selection.
- The log button opens the mail log filtered to that campaign (`/cw/admin/mail/log?campaign=<id>`).
- **Cancel** is offered for scheduled and sending campaigns. No further recipients are queued, and mails still waiting in the queue are removed; mails already sent stay sent.
- Other campaigns can be deleted.

!!! warning
    Links in campaign mails need an absolute address. Set `Coworkee:Notifications:PublicAppUrl` (for example `https://app.example.com`); without it a campaign cannot be started or scheduled. The unsubscribe token is protected with ASP.NET Core Data Protection. If the campaign job runs in another host than the web app, both must share the same Data Protection key ring, otherwise the links do not open.

## Permissions

| Permission | Allows |
|---|---|
| `Mail.Templates.Manage` | *Mail templates*: own templates, texts, languages, preview and test mails |
| `Mail.Log.View` | *Mail log*, `GET /api/v1/mail/outgoing`, OData `Mails` |
| `Mail.Log.Manage` | (includes `Mail.Log.View`) the content of logged mails and sending failed ones again, `GET /api/v1/mail/outgoing/{id}`, `POST /api/v1/mail/outgoing/retry` |
| `Mail.Campaigns.Send` | *Mail campaigns*: create, schedule, cancel; custom queries and manual selection also need `Identity.Users.View`; with `Mail.Templates.Manage` and `Identity.Users.View` sending a template for real |
| `Settings.Manage` | *Mail settings*: provider, credentials, sender, whitelist, test mail |
