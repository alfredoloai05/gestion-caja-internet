using Microsoft.AspNetCore.Authorization;

namespace Caja;

public static class MenuEndpointExtensions
{
    public static TBuilder RequireMenu<TBuilder>(this TBuilder builder, params string[] paths)
        where TBuilder : IEndpointConventionBuilder => builder.RequireMenu(_ => paths);

    public static TBuilder RequireMenu<TBuilder>(this TBuilder builder, Func<HttpContext, string[]> paths)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new RequiredMenu(paths)).RequireAuthorization(MenuAuthorization.Policy);
}

internal sealed record RequiredMenu(Func<HttpContext, string[]> Paths);

internal sealed class MenuAuthorization : IAuthorizationRequirement
{
    internal const string Policy = "activo-en-menu";
}

internal sealed class MenuAuthorizationHandler(RoleMenuRepository menu) : AuthorizationHandler<MenuAuthorization>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, MenuAuthorization requirement)
    {
        if (context.Resource is not HttpContext http || context.User.Identity?.IsAuthenticated != true) return;
        var role = context.User.FindFirst("role")?.Value;
        var entries = http.GetEndpoint()?.Metadata.GetOrderedMetadata<RequiredMenu>();
        if (role is null || entries is null || entries.Count == 0) return;

        var alternatives = entries.Select(entry => entry.Paths(http)).ToArray();
        var requested = alternatives.SelectMany(paths => paths).Distinct(StringComparer.Ordinal).ToArray();
        var active = await menu.ActivePathsAsync(role, requested, http.RequestAborted);
        if (alternatives.All(paths => paths.Any(active.Contains))) context.Succeed(requirement);
    }
}
