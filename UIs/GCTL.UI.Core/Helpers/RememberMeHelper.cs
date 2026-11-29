using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using System.Text.Json;

namespace GCTL.UI.Core.Helpers
{
    public static class RememberMeHelper
    {
        public const string CookieName = ".GCTL.RememberMe";
        public const string Purpose = "GCTL.UI.Core.RememberMe.v1";

        private class CredentialPayload
        {
            public string Username { get; set; } = string.Empty;
            public string Password { get; set; } = string.Empty;
        }

        public static void SetRememberMeCookie(
            HttpResponse response,
            IDataProtector protector,
            string username,
            string password,
            bool isHttps = false,
            int days = 30)
        {
            if (response == null || protector == null) return;
            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password)) return;

            try
            {
                var payload = new CredentialPayload
                {
                    Username = username,
                    Password = password
                };

                var json = JsonSerializer.Serialize(payload);
                var protectedData = protector.Protect(json);

                var cookieOptions = new CookieOptions
                {
                    Path = "/",
                    HttpOnly = true,
                    Secure = isHttps,
                    SameSite = SameSiteMode.Lax,
                    IsEssential = true,
                    Expires = DateTimeOffset.UtcNow.AddDays(days)
                };

                response.Cookies.Append(CookieName, protectedData, cookieOptions);
            }
            catch
            {
                // Never log credentials or throw during cookie write
            }
        }

        public static bool TryGetRememberedCredentials(
            HttpRequest request,
            IDataProtector protector,
            out string username,
            out string password)
        {
            username = string.Empty;
            password = string.Empty;

            if (request == null || protector == null) return false;

            if (!request.Cookies.TryGetValue(CookieName, out var protectedData) || string.IsNullOrWhiteSpace(protectedData))
            {
                return false;
            }

            try
            {
                var json = protector.Unprotect(protectedData);
                var payload = JsonSerializer.Deserialize<CredentialPayload>(json);

                if (payload != null && !string.IsNullOrEmpty(payload.Username) && !string.IsNullOrEmpty(payload.Password))
                {
                    username = payload.Username;
                    password = payload.Password;
                    return true;
                }
            }
            catch
            {
                // Invalidation or decryption failure (e.g. keys rotated or cookie tampered)
            }

            return false;
        }

        public static void ClearRememberMeCookie(HttpResponse response)
        {
            if (response == null) return;
            try
            {
                response.Cookies.Delete(CookieName, new CookieOptions { Path = "/" });
            }
            catch
            {
            }
        }
    }
}

