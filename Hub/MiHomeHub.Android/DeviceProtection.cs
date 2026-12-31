// SPDX-License-Identifier: GPL-3.0-only
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using MiHomeHub;

namespace MiHomeHub.Mobile;

/// <summary>Android Keystore 密钥保护本机凭据。损坏时拒绝用新密钥覆盖。</summary>
internal sealed class DeviceProtection(string alias) : IProtection
{
    private const string Provider = "AndroidKeyStore";
    private const string Suite = "AES/GCM/NoPadding";

    private IKey Open(bool create)
    {
        using var store = KeyStore.GetInstance(Provider)!;
        store.Load(null);
        if (store.GetKey(alias, null) is { } key) return key;
        if (!create) throw new InvalidDataException("本机密钥不可用");
        using var generator = KeyGenerator.GetInstance("AES", Provider)!;
        using var spec = new KeyGenParameterSpec.Builder(alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes(KeyProperties.BlockModeGcm)!
            .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)!
            .SetKeySize(256)!.Build();
        generator.Init(spec);
        return generator.GenerateKey()!;
    }

    public byte[] Protect(byte[] data)
    {
        using var cipher = Cipher.GetInstance(Suite)!;
        using var key = Open(true);
        cipher.Init(CipherMode.EncryptMode, key);
        var iv = cipher.GetIV()!;
        if (iv.Length != 12) throw new InvalidDataException();
        return [.. iv, .. cipher.DoFinal(data)!];
    }

    public byte[] Unprotect(byte[] data)
    {
        if (data.Length < 28) throw new InvalidDataException();
        using var cipher = Cipher.GetInstance(Suite)!;
        using var key = Open(false);
        using var spec = new GCMParameterSpec(128, data[..12]);
        cipher.Init(CipherMode.DecryptMode, key, spec);
        return cipher.DoFinal(data, 12, data.Length - 12)!;
    }
}
