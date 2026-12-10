using Aspire.Hosting.ApplicationModel;
using Coworkee.Aspire.Settings;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    /// <summary>
    /// The web components of <paramref name="api"/> (Coworkee.Widgets.Server) for other sites: the public client <c>widgets</c> of the auth server with the
    /// redirect <c>{api}/widgets/login</c> (the popup sign-in) and the api's origin in the auth server's CORS policy; the api's
    /// <c>Coworkee:Widgets:PublicUrl</c> is the same address, so the redirect the auth server knows and the one the login page sends are equal. With a web
    /// app its address counts as the app's own (<c>Coworkee:Widgets:AppOrigins</c>) and its CSP lets it frame the api (the preview of the developer
    /// portal). Add it after the api and the web app.
    /// </summary>
    public IResourceBuilder<ProjectResource> WithWidgets(IResourceBuilder<ProjectResource> api)
    {
        var url = PublicUrl(api);
        AddSpaClient("widgets", api, redirectPath: "/widgets/login", publicUrl: url);
        api.WithSetting(s => s.Coworkee.Widgets.PublicUrl, url)
            .WithSetting(s => s.Coworkee.Widgets.AppName, Title);
        if (Web is { } web)
        {
            api.WithSetting(s => s.Coworkee.Widgets.AppOrigins[0], PublicUrl(web));
            // an index of its own: frame-src entries of the app's configuration stay
            web.WithSetting(s => s.Coworkee.Bff.SecurityHeaders.Sources["frame-src"][100], url);
        }

        return api;
    }
}
