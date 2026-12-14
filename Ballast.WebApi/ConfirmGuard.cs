using System.Security.Cryptography;

namespace Ballast.WebApi;

/// <summary>
/// Session confirm guard (Brief §6 transport, slice 24): destructive routes require a
/// random per-startup token — embedded in the served index.html and echoed back in the
/// <c>X-Ballast-Confirm</c> header — AND an explicit <c>confirmed=true</c> payload.
/// Anything else is a 400. There is no CORS anywhere, so a webpage in the user's
/// browser cannot send the custom header cross-origin; other local processes never
/// see the token (it is only embedded in the HTML we serve). The token is never logged.
/// </summary>
public sealed class ConfirmGuard
{
    public const string HeaderName = "X-Ballast-Confirm";
    public const string ScriptGlobal = "__ballastConfirm";

    public string Token { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    /// <summary>True only when the header echoes the session token AND the payload confirmed explicitly.</summary>
    public bool IsValid(Microsoft.AspNetCore.Http.HttpRequest request, bool confirmed) =>
        confirmed
        && string.Equals(request.Headers[HeaderName].ToString(), Token, StringComparison.Ordinal);

    /// <summary>Injects the token script into an HTML document (before &lt;/head&gt;, or prepended).</summary>
    public static string Inject(string html, string token)
    {
        var script = $"<script>window.{ScriptGlobal}=\"{token}\";</script>";
        var index = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        return index < 0 ? script + html : html[..index] + script + html[index..];
    }
}
