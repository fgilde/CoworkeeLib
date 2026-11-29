namespace Coworkee.Reporting;

internal static class ReportLimits
{
    public const int NameLength = 200;
    public const int DescriptionLength = 2000;
    public const int IconLength = 4000;
    public const int Widgets = 60;
    public const int Aggregates = 8;
    public const int HiddenColumns = 40;
    public const int TextLength = 20_000;
    public const int Groups = Contracts.Reporting.SaveReportRequest.MaxGroups;
    public const int AppDataLength = 20_000;
    public const int DateFields = 8;
    public const int FacetFields = 20;
    public const int ValueIcons = 50;
    public const int UnitLength = 16;
}
