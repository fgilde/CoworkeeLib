using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Webhooks;
using Coworkee.Contracts.Webhooks;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

public partial class Webhooks
{
    private IReadOnlyList<WebhookSubscriptionDto> _webhooks = [];
    private IReadOnlyList<WebhookDeliveryDto> _deliveries = [];
    private static readonly string SubscriptionsTopic = Contracts.Realtime.RealtimeTopics.Type("WebhookSubscription");

    // what every delivery attempt changes: no reason to reload the page of everyone who manages webhooks
    private static readonly HashSet<string> CounterProperties = new(StringComparer.OrdinalIgnoreCase) { "ConsecutiveFailures", "ModifiedAt", "ModifiedBy" };

    private IReadOnlyList<WebhookEventTypeDto> _eventTypes = [];
    private WebhookInfoDto _info = new(true, false);
    private bool _busy;

    [Inject] private IWebhooksApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    protected override async Task OnInitializedAsync()
    {
        await Snackbar.RunAsync(async () =>
        {
            _eventTypes = await Api.GetEventTypesAsync();
            _info = await Api.GetInfoAsync();
        });
        await RunAsync(() => Task.CompletedTask);
    }

    // someone else changed an endpoint; a delivery that only counted a failure (or reset the count) is no change worth a reload
    private Task EndpointChangedAsync(Contracts.Realtime.RealtimeEnvelope envelope) =>
        envelope.Payload.ValueKind == System.Text.Json.JsonValueKind.Object && envelope.Payload.TryGetProperty("changedProperties", out var changes)
        && changes.ValueKind == System.Text.Json.JsonValueKind.Array && changes.GetArrayLength() > 0
        && changes.EnumerateArray().All(c => c.GetString() is { } name && CounterProperties.Contains(name))
            ? Task.CompletedTask
            : RunAsync(() => Task.CompletedTask);

    private async Task CreateAsync()
    {
        if (await OpenAsync(L["Add endpoint"], null) is WebhookSecretDto created)
        {
            await ShowSecretAsync(L["Copy the secret now, it is not shown again:"], created.Secret);
        }
    }

    private Task EditAsync(WebhookSubscriptionDto webhook) => OpenAsync(L["Edit endpoint"], webhook);

    private async Task<object?> OpenAsync(string title, WebhookSubscriptionDto? webhook)
    {
        var dialog = await Dialogs.ShowSideSheetAsync<WebhookDialog>(title, new DialogParameters<WebhookDialog>
        {
            { d => d.Webhook, webhook },
            { d => d.EventTypes, _eventTypes },
            { d => d.Info, _info },
        }, o => o.MaxWidth = MaxWidth.Medium);
        if (await dialog.Result is not { Canceled: false } result)
        {
            return null;
        }

        await RunAsync(() => Task.CompletedTask);
        return result.Data;
    }

    private async Task DeleteAsync(WebhookSubscriptionDto webhook)
    {
        if (await Dialogs.ConfirmAsync(L["Delete"], L["Delete {0}? This cannot be undone.", webhook.Url], L["Delete"], L["Cancel"], Icons.Material.Outlined.DeleteForever))
        {
            await RunAsync(() => Api.DeleteAsync(webhook.Id));
        }
    }

    private Task SendTestAsync(WebhookSubscriptionDto webhook) => RunAsync(() => Api.SendTestAsync(webhook.Id), L["Test event queued"]);

    private Task RedeliverAsync(WebhookDeliveryDto delivery) => RunAsync(() => Api.RedeliverAsync(delivery.Id), L["Queued again"]);

    private async Task RotateSecretAsync(WebhookSubscriptionDto webhook)
    {
        if (!await Dialogs.ConfirmAsync(L["Rotate secret"], L["Create a new signing secret for {0}? The old one keeps signing next to it for a while, so the receiver can switch.", webhook.Url],
                L["Rotate secret"], L["Cancel"], Icons.Material.Outlined.Autorenew))
        {
            return;
        }

        WebhookSecretDto? rotated = null;
        await RunAsync(async () => rotated = await Api.RotateSecretAsync(webhook.Id));
        if (rotated is not null)
        {
            await ShowSecretAsync(L["Copy the secret now, it is not shown again:"], rotated.Secret);
        }
    }

    private async Task ShowSecretAsync(WebhookSubscriptionDto webhook)
    {
        WebhookSecretDto? secret = null;
        if (await Snackbar.RunAsync(async () => secret = await Api.GetSecretAsync(webhook.Id)) && secret is not null)
        {
            await ShowSecretAsync(L["Check the webhook-signature header with this secret:"], secret.Secret);
        }
    }

    private Task ShowSecretAsync(string text, string secret) =>
        Dialogs.ShowMessageBoxAsync(L["Signing secret"],
            (MarkupString)$"<p>{System.Net.WebUtility.HtmlEncode(text)}</p><code data-testid=\"webhook-secret\">{System.Net.WebUtility.HtmlEncode(secret)}</code>");

    private string UrlOf(Guid subscriptionId) => _webhooks.FirstOrDefault(w => w.Id == subscriptionId)?.Url ?? string.Empty;

    private static Color StatusColor(WebhookDeliveryStatus status) => status switch
    {
        WebhookDeliveryStatus.Succeeded => Color.Success,
        WebhookDeliveryStatus.Failed => Color.Error,
        _ => Color.Default,
    };

    private async Task RunAsync(Func<Task> action, string? success = null)
    {
        _busy = true;
        try
        {
            await Snackbar.RunAsync(action, success);
            await Snackbar.RunAsync(async () =>
            {
                _webhooks = await Api.GetAsync();
                _deliveries = await Api.GetDeliveriesAsync();
            });
        }
        finally
        {
            _busy = false;
        }
    }
}
