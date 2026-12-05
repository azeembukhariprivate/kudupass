// Web addresses: the site's name from an address, for showing and for finding a login by the site it's for.
using System;

namespace Kudupass.Core
{
    public static class Sites
    {
        /// <summary>The site's name ("example.com" from "https://www.example.com/login"), or "" when it isn't an address.</summary>
        public static string Host(string url)
        {
            url = (url ?? string.Empty).Trim();
            if (url.Length == 0) return string.Empty;
            if (url.IndexOf("://", StringComparison.Ordinal) < 0) url = "https://" + url;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host) || uri.Host.IndexOf('.') < 0 && uri.Host != "localhost")
                return string.Empty;
            var host = uri.Host.ToLowerInvariant();
            return host.StartsWith("www.", StringComparison.Ordinal) ? host.Substring(4) : host;
        }

        /// <summary>The address to open: as typed, with https:// added when it has no scheme. Null when it isn't a web address.</summary>
        public static string OpenAddress(string url)
        {
            url = (url ?? string.Empty).Trim();
            if (Host(url).Length == 0) return null;
            if (url.IndexOf("://", StringComparison.Ordinal) < 0) url = "https://" + url;
            return Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? uri.AbsoluteUri : null;
        }
    }
}
