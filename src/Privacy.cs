using System;
using System.Text.RegularExpressions;
internal static class Privacy
{
    internal static bool AllowedLink(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.UserInfo.Length != 0 || !uri.IsDefaultPort) return false;
        return uri.Host == "osu.ppy.sh" && Regex.IsMatch(uri.AbsolutePath, @"^/beatmaps/[0-9]+$") ||
            uri.Host == "github.com" && Regex.IsMatch(uri.AbsolutePath, @"^/abzalzh/PoolDesk/releases/tag/v[0-9A-Za-z.\-]+$");
    }
    internal static string Redact(string text)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length > 0) text = text.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        text = Regex.Replace(text, @"(?i)(bearer\s+|(?:access_token|refresh_token|client_secret|api_key|token)=)[^&\s]+", "$1[redacted]");
        return text;
    }
}
