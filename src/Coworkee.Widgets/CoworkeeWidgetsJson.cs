using System.Text.Json;
using System.Text.Json.Serialization;
using Coworkee.Contracts.Widgets;
using Coworkee.Widgets.Library;

namespace Coworkee.Widgets;

/// <summary>The library's source-generated JSON (survives trimming): the loader's config, the boot and captcha calls and the library's events.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(WidgetConfig))]
[JsonSerializable(typeof(WidgetBootDto))]
[JsonSerializable(typeof(WidgetCaptchaDto))]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(RowSelected))]
[JsonSerializable(typeof(SignedIn))]
[JsonSerializable(typeof(CultureChanged))]
public sealed partial class CoworkeeWidgetsJson : JsonSerializerContext;
