using System.Security.Claims;
using Oki.Application;
using Oki.Domain;

namespace Oki.Api;

public class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string? UserIdOrNull => accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
    public string UserId => UserIdOrNull ?? throw new InvalidOperationException("No authenticated user.");
    public bool IsAdmin => accessor.HttpContext?.User.IsInRole(Roles.Admin) ?? false;
}
