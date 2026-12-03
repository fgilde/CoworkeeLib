using System.Globalization;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Webhooks;
using Coworkee.Settings;
using Microsoft.Extensions.Options;

namespace Coworkee.Webhooks;

/// <summary>With WithAdminUI: every value of <see cref="WebhookOptions"/> as a global setting whose default is the code value; the webhook page shows them.</summary>
internal sealed class WebhookSettingDefinitions(IOptions<WebhookOptions> options) : ISettingDefinitionContributor
{
    public void Define(SettingDefinitionContext context)
    {
        var o = options.Value;
        if (!o.AdminUI)
        {
            return;
        }

        static string Text(bool value) => value ? "true" : "false";
        static string Number(double value) => ((long)value).ToString(CultureInfo.InvariantCulture);
        SettingScope[] global = [SettingScope.Global];
        context.Group(WebhookSettingNames.Group, "Webhooks", page: "/admin/webhooks")
            .Add(WebhookSettingNames.RequireHttps, "Require https", SettingType.Bool, global, Text(o.RequireHttps),
                description: "Endpoints must use https. Off sends events unencrypted; for local tests only.")
            .Add(WebhookSettingNames.AllowPrivateNetworks, "Allow private networks", SettingType.Bool, global, Text(o.AllowPrivateNetworks),
                description: "Lets endpoints reach loopback, private and link-local addresses, the cloud metadata services included. For tests and closed networks only.")
            .Add(WebhookSettingNames.AllowedPorts, "Allowed ports", SettingType.String, global, WebhookPorts.Format(o.AllowedPorts),
                description: "Ports besides 443 (and 80 without https), comma separated; ranges like 50000-60000.", check: WebhookPorts.Problem)
            .Add(WebhookSettingNames.TimeoutSeconds, "Timeout (seconds)", SettingType.Int, global, Number(o.Timeout.TotalSeconds),
                description: "How long an attempt waits for the answer.")
            .Add(WebhookSettingNames.MaxAttempts, "Attempts", SettingType.Int, global, Number(o.MaxAttempts),
                description: "Attempts per delivery, the first one included.")
            .Add(WebhookSettingNames.FirstRetryDelaySeconds, "First retry after (seconds)", SettingType.Int, global, Number(o.FirstRetryDelay.TotalSeconds),
                description: "The wait after the first failed attempt; it doubles with every further one.")
            .Add(WebhookSettingNames.MaxRetryDelaySeconds, "Longest wait between attempts (seconds)", SettingType.Int, global, Number(o.MaxRetryDelay.TotalSeconds),
                description: "The doubling wait never grows beyond this.")
            .Add(WebhookSettingNames.DisableAfterFailures, "Switch off after failed deliveries", SettingType.Int, global, Number(o.DisableAfterFailures),
                description: "Failed deliveries in a row after which an endpoint is switched off and the admins are told.")
            .Add(WebhookSettingNames.LogBodyLimit, "Logged body length (characters)", SettingType.Int, global, Number(o.LogBodyLimit),
                description: "Request and response bodies in the delivery log are cut after this many characters.")
            .Add(WebhookSettingNames.LogRetentionDays, "Keep deliveries (days)", SettingType.Int, global, Number(o.LogRetentionDays),
                description: "A daily job deletes older deliveries, 0 keeps them. With the Retention module its setting decides.")
            .Add(WebhookSettingNames.SecretGracePeriodSeconds, "Old secret signs after a rotation (seconds)", SettingType.Int, global, Number(o.SecretGracePeriod.TotalSeconds),
                description: "How long deliveries carry the signature of the old secret next to the new one.")
            .Add(WebhookSettingNames.Filters, "Filters", SettingType.Bool, global, Text(o.Filters),
                description: "Endpoints may filter the changed rows they get. Off, no filter can be added or changed; stored filters keep applying, so no endpoint gets more than before.");
    }
}
