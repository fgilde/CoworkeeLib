using System.Globalization;
using Coworkee.Application.Localization;
using Coworkee.Contracts.Identity;

namespace Coworkee.AuthServer.Registration;

/// <summary>Texts of the user fields on the account pages: the page's own texts first, then the app's (labels, choices), else the English key.</summary>
public static class FieldTexts
{
    public static string Text(IEnumerable<ITextTranslator> translators, string text) =>
        AuthTexts.Find(text, CultureInfo.CurrentUICulture) ?? translators.Translate(text, CultureInfo.CurrentUICulture);

    /// <summary>A problem of the field rules in the request language, with the field's translated label (of <paramref name="fields"/>).</summary>
    public static string Message(IEnumerable<ITextTranslator> translators, IEnumerable<UserFieldDefinition> fields, UserFieldProblem problem)
    {
        object[] arguments = [.. problem.Arguments];
        if (arguments.Length > 0 && fields.FirstOrDefault(f => f.Key == problem.Key) is { } field)
        {
            arguments[0] = UserFieldValues.PlainLabel(Text(translators, field.Label));
        }

        return string.Format(CultureInfo.CurrentCulture, Text(translators, problem.Message), arguments);
    }
}
