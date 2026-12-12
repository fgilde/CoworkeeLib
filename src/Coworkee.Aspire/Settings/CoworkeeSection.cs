using Coworkee.Contracts.Configuration;

namespace Coworkee.Aspire.Settings;

public sealed class CoworkeeSection
{
    public AuthServerOptions Auth { get; } = new();

    public BffOptions Bff { get; } = new();

    public AccountOptions Account { get; } = new();

    public RegistrationOptions Registration { get; } = new();

    public ApiAuthenticationOptions ApiAuth { get; } = new();

    public CoworkeeCorsOptions Cors { get; } = new();

    public StorageOptions Storage { get; } = new();

    public NotificationOptions Notifications { get; } = new();

    public BackgroundJobOptions Jobs { get; } = new();

    public DatabaseOptions Database { get; } = new();

    public SettingsSection Settings { get; } = new();

    public CoworkeeServicesOptions Services { get; } = new();

    public CoworkeeAspireUIOptions AspireUI { get; } = new();

    public CoworkeeMidwayOptions Midway { get; } = new();

    public KeycloakThemeOptions Keycloak { get; } = new();

    public WidgetsSection Widgets { get; } = new();

    public EnvironmentViewOptions EnvironmentView { get; } = new();

    public string? SetupToken { get; set; }
}

/// <summary>The settings <see cref="CoworkeeApp.WithWidgets"/> writes for the api (Coworkee.Widgets.Server's <c>WidgetServerOptions</c>).</summary>
public sealed class WidgetsSection
{
    public string? PublicUrl { get; set; }

    public string? AppName { get; set; }

    public List<string> AppOrigins { get; } = [];
}
