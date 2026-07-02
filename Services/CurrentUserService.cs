using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace PpeInventory.Services;

public class CurrentUserService
{
    private readonly AuthenticationStateProvider _authenticationStateProvider;

    public CurrentUserService(AuthenticationStateProvider authenticationStateProvider)
    {
        _authenticationStateProvider = authenticationStateProvider;
    }

    public async Task<CurrentUserInfo> GetCurrentUserAsync()
    {
        var authState = await _authenticationStateProvider.GetAuthenticationStateAsync();
        var principal = authState.User;

        if (principal.Identity?.IsAuthenticated != true)
        {
            return new CurrentUserInfo();
        }

        var userIdText = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var projectIdText = principal.FindFirstValue("ProjectId");

        int.TryParse(userIdText, out var userId);
        int? projectId = int.TryParse(projectIdText, out var parsedProjectId) ? parsedProjectId : null;

        return new CurrentUserInfo
        {
            IsAuthenticated = true,
            UserId = userId,
            FullName = principal.FindFirstValue(ClaimTypes.Name) ?? string.Empty,
            UserName = principal.FindFirstValue("UserName") ?? string.Empty,
            Role = principal.FindFirstValue(ClaimTypes.Role) ?? string.Empty,
            ProjectId = projectId
        };
    }
}
