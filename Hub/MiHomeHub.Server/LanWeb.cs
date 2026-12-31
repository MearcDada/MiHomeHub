// SPDX-License-Identifier: GPL-3.0-only
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace MiHomeHub.Server;

internal static class LanWeb
{
    // 局域网设备发现使用宿主网络。HTTPS 只监听私网和回环地址，健康检查走回环。
    internal static void Configure(KestrelServerOptions server, string directory)
    {
        var port = Environment.GetEnvironmentVariable("HUB_WEB_PORT");
        if (string.IsNullOrEmpty(port) || port == "0") return;
        var web = int.Parse(port);
        var local = int.Parse(Environment.GetEnvironmentVariable("HUB_PORT") ?? "8787");
        server.Listen(IPAddress.Loopback, local);
        var bind = Environment.GetEnvironmentVariable("HUB_WEB_IP");
        var addresses = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address).Where(IsPrivate)
            .Where(a => string.IsNullOrWhiteSpace(bind) || a.ToString() == bind).Distinct().ToArray();
        var cert = Certificate(directory, addresses);
        Console.WriteLine("Web TLS SHA-256 " + cert.GetCertHashString(HashAlgorithmName.SHA256));
        foreach (var ip in addresses.Prepend(IPAddress.Loopback))
        {
            server.Listen(ip, web, endpoint => endpoint.UseHttps(cert));
            Console.WriteLine($"MiHomeHub Web https://{ip}:{web}/");
        }
    }

    private static bool IsPrivate(IPAddress address) => address.GetAddressBytes() switch
    {
        [10, _, _, _] or [192, 168, _, _] or [172, >= 16 and <= 31, _, _] => true,
        _ => false
    };

    private static X509Certificate2 Certificate(string directory, IPAddress[] addresses)
    {
        var path = Path.Combine(directory, "web.pfx");
        // Windows Schannel cannot use ephemeral private keys. Linux containers have a read-only root.
        var flags = OperatingSystem.IsWindows() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet;
        if (File.Exists(path))
        {
            var existing = X509CertificateLoader.LoadPkcs12FromFile(path, null, flags);
            if (existing.NotAfter > DateTime.Now.AddDays(5)) return existing;
            existing.Dispose();
        }
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=MiHomeHub", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, true));
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        foreach (var ip in addresses.Prepend(IPAddress.Loopback)) san.AddIpAddress(ip);
        request.CertificateExtensions.Add(san.Build());
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-10), DateTimeOffset.UtcNow.AddDays(365));
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using (var output = new FileStream(path + ".tmp", options)) output.Write(created.Export(X509ContentType.Pfx));
        File.Move(path + ".tmp", path, true);
        return X509CertificateLoader.LoadPkcs12FromFile(path, null, flags);
    }
}
