namespace AITravelPlanner.WebApi.Auth;

/// <summary>
/// Cookie settings shared by the session and anti-forgery cookies.
/// When the frontend is served from a different site than the API (for example
/// a Render Static Site calling a Render Web Service), the browser only sends
/// the cookies on cross-site requests if they use <c>SameSite=None</c> with
/// <c>Secure</c>.
/// </summary>
public static class AuthCookiePolicy
{
    public static Microsoft.AspNetCore.Http.SameSiteMode SameSite { get; } =
        Microsoft.AspNetCore.Http.SameSiteMode.None;
}
