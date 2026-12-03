using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>How a receiver checks the Standard Webhooks signature, with samples in C#, Node and Python (the docs show the same).</summary>
public partial class WebhookVerifyHelp
{
    private static readonly (string Language, string Code)[] Samples =
    [
        ("C#", """
            // dotnet add package Coworkee.Webhooks
            app.MapPost("/hooks/coworkee", async (HttpRequest request) =>
            {
                using var reader = new StreamReader(request.Body);
                var body = await reader.ReadToEndAsync();
                var h = request.Headers;
                var valid = WebhookSignature.Verify(secret, h["webhook-id"]!, h["webhook-timestamp"]!, body,
                    h["webhook-signature"]!, DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5));
                return valid ? Results.Ok() : Results.Unauthorized();
            });
            """),
        ("Node", """
            import crypto from 'node:crypto';

            function verify(secret, headers, rawBody, toleranceSeconds = 300) {
              const id = headers['webhook-id'], timestamp = headers['webhook-timestamp'];
              if (Math.abs(Date.now() / 1000 - Number(timestamp)) > toleranceSeconds) return false;
              const key = Buffer.from(secret.replace(/^whsec_/, ''), 'base64');
              const expected = Buffer.from('v1,' + crypto.createHmac('sha256', key)
                .update(`${id}.${timestamp}.`).update(rawBody).digest('base64'));
              return (headers['webhook-signature'] ?? '').split(' ')
                .some(s => s.length === expected.length && crypto.timingSafeEqual(Buffer.from(s), expected));
            }
            """),
        ("Python", """
            import base64, hashlib, hmac, time

            def verify(secret: str, headers, body: bytes, tolerance: int = 300) -> bool:
                msg_id, timestamp = headers["webhook-id"], headers["webhook-timestamp"]
                if abs(time.time() - int(timestamp)) > tolerance:
                    return False
                key = base64.b64decode(secret.removeprefix("whsec_"))
                digest = hmac.new(key, f"{msg_id}.{timestamp}.".encode() + body, hashlib.sha256).digest()
                expected = "v1," + base64.b64encode(digest).decode()
                return any(hmac.compare_digest(expected, s) for s in headers.get("webhook-signature", "").split())
            """),
    ];

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;
}
