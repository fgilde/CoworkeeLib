namespace Coworkee.Mailing;

public static class MailTemplateValidation
{
    public static IReadOnlyList<string> Validate(string subject, string body) =>
        TemplateScript.Errors("subject", subject).Concat(TemplateScript.Errors("body", body)).ToList();
}
