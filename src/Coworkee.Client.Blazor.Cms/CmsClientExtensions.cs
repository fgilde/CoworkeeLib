using Coworkee.Client.Blazor.Cms.Api;
using Coworkee.Client.Blazor.Navigation;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Client.Blazor.Cms;

public static class CmsClientExtensions
{
    /// <summary>
    /// CMS pages: the page view under /pages (<see cref="CmsOptions.BasePath"/>; key cms-page, also for signed-out visitors), pages as navigation and
    /// header entries (<c>page:id</c>), the footer links, the API client and the admin pages (keys cms-pages, cms-page-new, cms-page-edit) with their
    /// menu item under Administration, User interface.
    /// </summary>
    public static IServiceCollection AddCoworkeeCms(this IServiceCollection services, Uri baseAddress, Action<CmsOptions>? configure = null)
    {
        var options = new CmsOptions();
        configure?.Invoke(options);
        services.AddSingleton(options);
        services.AddHttpClient<ICmsApi, CmsApi>(client => client.BaseAddress = baseAddress);
        services.AddScoped<CmsNavigationTargets>();
        services.AddScoped<INavigationTargetProvider>(sp => sp.GetRequiredService<CmsNavigationTargets>());
        services.AddScoped<IFooterContributor, CmsFooterContributor>();
        services.AddSingleton(new CoworkeePage("cms-page", typeof(Pages.CmsPageView), options.Path("{*Slug}")));
        services.AddSingleton<INavigationContributor, CmsNavigation>();
        services.AddSingleton(new CoworkeePage("cms-pages", typeof(Pages.Admin.CmsPages), "admin/pages"));
        services.AddSingleton(new CoworkeePage("cms-page-new", typeof(Pages.Admin.CmsPageEditor), "admin/pages/new"));
        services.AddSingleton(new CoworkeePage("cms-page-edit", typeof(Pages.Admin.CmsPageEditor), "admin/pages/{Id:guid}"));
        return services;
    }
}
