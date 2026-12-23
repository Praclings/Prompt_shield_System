using System.Security.Claims;

namespace PromptShield.Web.Services;

public static class AccessRules
{
    public static bool CanViewAll(ClaimsPrincipal user) =>
        user.IsInRole("Admin") || user.IsInRole("Reviewer");

    public static bool CanManage(ClaimsPrincipal user) =>
        user.IsInRole("Admin") || user.IsInRole("Developer");

    public static bool IsAdmin(ClaimsPrincipal user) => user.IsInRole("Admin");
}
