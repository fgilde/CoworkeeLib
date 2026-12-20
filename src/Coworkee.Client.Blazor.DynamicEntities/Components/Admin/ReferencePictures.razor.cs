using System.Globalization;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Extraction;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>The reference pictures of a property: upload, the marked region in percent with a preview frame, a hint, delete. Saved at once, not with the draft.</summary>
public partial class ReferencePictures
{
    private readonly Dictionary<Guid, DynamicReferenceImageRequest> _edits = [];
    private List<DynamicReferenceImageDto> _pictures = [];
    private string? _problem;
    private bool _busy;

    [Inject] private IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public string SchemaKey { get; set; } = string.Empty;

    [Parameter, EditorRequired] public Guid PropertyId { get; set; }

    [Parameter] public bool Disabled { get; set; }

    protected override Task OnParametersSetAsync() => RunAsync(async () => _pictures = [.. (await Api.GetReferenceImagesAsync(SchemaKey)).Where(p => p.PropertyId == PropertyId)]);

    private DynamicReferenceImageRequest Edit(DynamicReferenceImageDto picture) => _edits.GetValueOrDefault(picture.Id) ?? new(picture.Region, picture.Hint);

    private ExtractionRegion? Region(DynamicReferenceImageDto picture) => Edit(picture).Region;

    private double? Part(DynamicReferenceImageDto picture, int index) => Region(picture) is { } r
        ? Math.Round(100 * index switch { 0 => r.X, 1 => r.Y, 2 => r.Width, _ => r.Height }, 1)
        : null;

    private void SetPart(DynamicReferenceImageDto picture, int index, double? percent)
    {
        var r = Region(picture) ?? new ExtractionRegion(0, 0, 0, 0);
        var value = (percent ?? 0) / 100;
        r = index switch { 0 => r with { X = value }, 1 => r with { Y = value }, 2 => r with { Width = value }, _ => r with { Height = value } };
        // typed from left to right: x and y stand before the size, all four empty is no region
        _edits[picture.Id] = Edit(picture) with { Region = r == new ExtractionRegion(0, 0, 0, 0) ? null : r };
    }

    private static string Frame(ExtractionRegion r)
    {
        static string P(double v) => (v * 100).ToString("0.##", CultureInfo.InvariantCulture);
        return $"position: absolute; left: {P(r.X)}%; top: {P(r.Y)}%; width: {P(r.Width)}%; height: {P(r.Height)}%; border: 2px solid var(--mud-palette-error); pointer-events: none";
    }

    private Task AddAsync(IBrowserFile? file) => file is null ? Task.CompletedTask : RunAsync(async () =>
    {
        await using var content = file.OpenReadStream(2 * 1024 * 1024);
        _pictures.Add(await Api.AddReferenceImageAsync(SchemaKey, PropertyId, file.Name, file.ContentType, content));
    });

    private Task SaveAsync(DynamicReferenceImageDto picture) => RunAsync(async () =>
    {
        if (Edit(picture).Region is { IsValid: false })
        {
            _problem = L["The region lies inside the picture: from 0 to 100 %, not empty."];
            return;
        }

        var saved = await Api.UpdateReferenceImageAsync(picture.Id, Edit(picture));
        _pictures[_pictures.IndexOf(picture)] = saved;
        _edits.Remove(picture.Id);
    });

    private Task DeleteAsync(DynamicReferenceImageDto picture) => RunAsync(async () =>
    {
        await Api.DeleteReferenceImageAsync(picture.Id);
        _pictures.Remove(picture);
        _edits.Remove(picture.Id);
    });

    private async Task RunAsync(Func<Task> action)
    {
        (_busy, _problem) = (true, null);
        try
        {
            await action();
        }
        catch (ApiException exception)
        {
            _problem = SchemaTexts.Describe(exception, L);
        }
        catch (IOException)
        {
            _problem = L["A reference is a picture (PNG, JPEG, WebP, GIF) of at most 2 MB."];
        }
        finally
        {
            _busy = false;
        }
    }
}
