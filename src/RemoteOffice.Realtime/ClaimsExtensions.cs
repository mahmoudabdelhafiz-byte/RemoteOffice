using System.Security.Claims;
using RemoteOffice.Domain.Entities;

namespace RemoteOffice.Realtime;

public static class OfficeClaims
{
    public const string UserId = "ro_uid";
    public const string TenantId = "ro_tid";
    public const string Admin = "ro_admin";
    public const string ApiClient = "ro_client";
}

public static class ClaimsExtensions
{
    public static Guid GetUserId(this ClaimsPrincipal? user) =>
        Read(user, OfficeClaims.UserId) ?? throw new DomainException("Not signed in.");

    public static Guid GetTenantId(this ClaimsPrincipal? user) =>
        Read(user, OfficeClaims.TenantId) ?? throw new DomainException("No company on this account.");

    public static bool IsOfficeAdmin(this ClaimsPrincipal? user) =>
        user?.FindFirst(OfficeClaims.Admin)?.Value == "true";

    private static Guid? Read(ClaimsPrincipal? user, string type) =>
        Guid.TryParse(user?.FindFirst(type)?.Value, out var id) ? id : null;
}
