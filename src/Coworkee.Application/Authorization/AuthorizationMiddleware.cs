using System.Reflection;
using Coworkee.Application.Messaging;
using Coworkee.Core;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Application.Authorization;

internal sealed class AuthorizationMiddleware(ICurrentUser currentUser, IServiceProvider services) : IRequestMiddleware
{
    // set while the request a publishable key sent runs: the requests its handler sends in turn were vouched for by that request's own check
    private static readonly AsyncLocal<bool> InsideKeyRequest = new();

    public int Order => MiddlewareOrder.Authorization;

    public async Task<TResult> InvokeAsync<TRequest, TResult>(TRequest request, RequestHandlerDelegate<TResult> next, CancellationToken cancellationToken)
        where TRequest : IRequest<TResult>
    {
        var required = Requirements<TRequest>.Permissions;
        var resource = request as IResourceRequest;
        if (Requirements<TRequest>.NotWhileImpersonating && currentUser.ImpersonatorId is not null)
        {
            return Fail<TResult>(
                Error.Forbidden("auth.impersonating", "Not allowed while signed in as another user."), () => new ForbiddenException("Not allowed while signed in as another user."));
        }

        // a publishable key sits in public pages: it sends only requests that check a permission or say why they need none, never one that acts on
        // its owner's own data unchecked (chats, notifications, profile). The rule is for what the key sends, not for the system acting inside its
        // request (ISystemDispatcher) nor for the requests an allowed request's handler sends
        var keyRequest = currentUser.IsPublishableKey && !InsideKeyRequest.Value && CurrentUserScope.Current is not SystemActor;
        if (keyRequest)
        {
            InsideKeyRequest.Value = true; // flows into the handler; the caller's value comes back when this method returns
        }

        if (required.Length == 0 && resource is null)
        {
            if (keyRequest && !Requirements<TRequest>.NoPermissionRequired)
            {
                return Fail<TResult>(
                    Error.Forbidden("auth.publishable_key", "A publishable key cannot send this request."), () => new ForbiddenException("A publishable key cannot send this request."));
            }

            return await next();
        }

        if (!currentUser.IsAuthenticated)
        {
            return Fail<TResult>(Error.Unauthorized("auth.required", "Authentication is required."), () => new UnauthorizedAccessException("Authentication is required."));
        }

        var checker = services.GetRequiredService<IPermissionChecker>();
        foreach (var permission in required)
        {
            if (!await checker.IsGrantedAsync(permission, cancellationToken))
            {
                return Denied<TResult>(permission);
            }
        }

        if (resource is not null
            && !await checker.IsGrantedAsync(resource.RequiredPermission, resource.ResourceType, resource.ResourceId, cancellationToken))
        {
            return Denied<TResult>(resource.RequiredPermission);
        }

        return await next();
    }

    private static TResult Denied<TResult>(string permission) =>
        Fail<TResult>(Error.Forbidden("auth.forbidden", $"Permission '{permission}' is required."), () => new ForbiddenException($"Permission '{permission}' is required."));

    private static TResult Fail<TResult>(Error error, Func<Exception> exception) =>
        ResultFactory.TryCreateFailure<TResult>(error, out var failed) ? failed : throw exception();

    private static class Requirements<TRequest>
    {
        public static readonly string[] Permissions =
            typeof(TRequest).GetCustomAttributes<RequiresPermissionAttribute>().Select(a => a.Permission).ToArray();

        public static readonly bool NotWhileImpersonating = typeof(TRequest).IsDefined(typeof(NotWhileImpersonatingAttribute));

        public static readonly bool NoPermissionRequired = typeof(TRequest).IsDefined(typeof(NoPermissionRequiredAttribute));
    }
}
