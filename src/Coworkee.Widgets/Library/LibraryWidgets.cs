namespace Coworkee.Widgets.Library;

public static class LibraryWidgets
{
    /// <summary>
    /// The library's widgets: <c>cw-data-table</c> (the rows of an OData set), <c>cw-record</c> (one record, follows the table of its group) and
    /// <c>cw-sign-in</c> (the popup sign-in) and <c>cw-language-switch</c> (the language of every widget on the page). The table and the record need a
    /// publishable key or a sign-in and reload live for signed-in users.
    /// </summary>
    public static WidgetRegistry AddLibraryWidgets(this WidgetRegistry w) => w
        .Add<CwDataTable>("cw-data-table", o => o.Title("Data table").Group("Data")
            .Description("The rows of an OData set with paging and sorting; a click on a row selects it.").Emits<RowSelected>())
        .Add<CwRecord>("cw-record", o => o.Title("Record").Group("Data")
            .Description("One record of an OData set; follows the row selected in a data table of its group."))
        .Add<CwSignIn>("cw-sign-in", o => o.Anonymous().Title("Sign in").Group("Account")
            .Description("Signs the visitor in through a popup, then shows who is signed in and a sign-out.").Emits<SignedIn>())
        .Add<CwLanguageSwitch>("cw-language-switch", o => o.Anonymous().Title("Language switch").Group("Account")
            .Description("Lets the visitor choose the language of the page's web components from the languages switched on in the app.").Emits<CultureChanged>());
}
