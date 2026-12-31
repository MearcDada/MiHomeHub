// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;

namespace MiHomeHub.Services;

// 与桌面 SecretStore 保持同一契约。密钥不可用时禁止回退到明文。
internal static class SecretStore
{
    private const string Prefix = "mhh:v1:";
    private static IProtection? _platform;
    internal static void Initialize(IProtection platform) => _platform = platform;
    public static bool IsLegacyKeychain(string text) => false;
    public static bool IsProtected(string text) => text?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static string? Protect(string plain)
    {
        if (_platform is null || plain is null) return null;
        var bytes = Encoding.UTF8.GetBytes(plain);
        try { return Prefix + Convert.ToBase64String(_platform.Protect(bytes)); }
        catch { return null; }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public static string? Unprotect(string text)
    {
        if (_platform is null || !IsProtected(text)) return null;
        try
        {
            var bytes = _platform.Unprotect(Convert.FromBase64String(text[Prefix.Length..]));
            try { return Encoding.UTF8.GetString(bytes); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        catch { return null; }
    }
}
