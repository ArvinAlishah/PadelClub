namespace PadelClub.Common;

// کنترلرها فقط نام «توانایی» را می‌نویسند؛ اینکه کدام نقش چه می‌تواند، فقط همین‌جا مشخص می‌شود
public static class Policies
{
    public const string AdminOnly = "AdminOnly";
    public const string ClubManage = "ClubManage";
    public const string ClubOperations = "ClubOperations";
}

public static class AuthorizationSetup
{
    public static IServiceCollection AddAppAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.AdminOnly, p => p.RequireRole(AppRoles.Admin, AppRoles.SuperAdmin))
            .AddPolicy(Policies.ClubManage, p => p.RequireRole(AppRoles.ClubOwner, AppRoles.Admin, AppRoles.SuperAdmin))
            .AddPolicy(Policies.ClubOperations, p => p.RequireRole(AppRoles.ClubOwner, AppRoles.Staff, AppRoles.Admin, AppRoles.SuperAdmin));
        return services;
    }
}
