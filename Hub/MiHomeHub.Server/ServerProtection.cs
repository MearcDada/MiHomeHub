// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using MiHomeHub;

namespace MiHomeHub.Server;

/// <summary>管理密钥可以随时轮换。独立存储密钥可用只读 secret 挂载，未指定时在私有数据目录生成。</summary>
internal sealed class ServerProtection : IProtection, IDisposable
{
    private readonly byte[] _key;

    public ServerProtection(string directory)
    {
        var explicitPath = Environment.GetEnvironmentVariable("HUB_STORAGE_KEY_FILE");
        var file = explicitPath ?? Path.Combine(directory, "storage.key");
        if (!File.Exists(file) && explicitPath == null)
        {
            if (Directory.Exists(Path.Combine(directory, "desktop", "data")) ||
                File.Exists(Path.Combine(directory, "site.bin")) || File.Exists(Path.Combine(directory, "account.bin")))
                throw new InvalidDataException("已有配置缺少对应的 storage.key，请从备份还原");
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using var created = new FileStream(file, options);
            created.Write(RandomNumberGenerator.GetBytes(32));
            created.Flush(true);
        }
        _key = File.ReadAllBytes(file);
        if (_key.Length != 32) throw new InvalidDataException("存储密钥必须是 32 字节二进制数据");
    }

    public byte[] Protect(byte[] data)
    {
        var result = new byte[28 + data.Length];
        RandomNumberGenerator.Fill(result.AsSpan(0, 12));
        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(result.AsSpan(0, 12), data, result.AsSpan(28), result.AsSpan(12, 16), "mihomehub-1"u8);
        return result;
    }

    public byte[] Unprotect(byte[] data)
    {
        if (data.Length < 28) throw new InvalidDataException("配置文件不完整");
        var plain = new byte[data.Length - 28];
        using var aes = new AesGcm(_key, 16);
        aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain, "mihomehub-1"u8);
        return plain;
    }
    public void Dispose() => CryptographicOperations.ZeroMemory(_key);
}
