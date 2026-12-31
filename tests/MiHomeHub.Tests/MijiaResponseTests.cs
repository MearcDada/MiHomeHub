// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using MiHomeHub.Services;
using Xunit;

namespace MiHomeHub.Tests;

public class MijiaResponseTests
{
    [Theory]
    [InlineData("  {\"code\":-1} ", JsonValueKind.Object)]
    [InlineData("\uFEFF[1,2]", JsonValueKind.Array)]
    [InlineData("true", JsonValueKind.True)]
    [InlineData("1234", JsonValueKind.Number)]
    [InlineData("null", JsonValueKind.Null)]
    [InlineData("\"ok\"", JsonValueKind.String)]
    public async Task PlainJson_DoesNotRequireSession(string json, JsonValueKind kind)
    {
        var result = await MijiaClient.ParseResponseAsync(Encoding.UTF8.GetBytes(json), "", "");
        Assert.Equal(kind, result.ValueKind);
    }

    [Fact]
    public async Task EncryptedJson_ReadsResponseEnvelope()
    {
        var secret = Convert.ToBase64String("test-client"u8);
        var nonce = MijiaCrypto.GenNonce();
        var data = MijiaCrypto.Rc4Encrypt(MijiaCrypto.SignedNonce(secret, nonce), """{"code":0,"result":"客厅"}""");

        var result = await MijiaClient.ParseResponseAsync(Encoding.UTF8.GetBytes(data + "\r\n"), secret, nonce);
        Assert.Equal("客厅", result.GetProperty("result").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GzipPayload_IsDecompressedBeforeParsing(bool encrypted)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionMode.Compress, leaveOpen: true))
            gzip.Write("""{"code":0,"result":[1,2]}"""u8);

        var bytes = buffer.ToArray();
        var secret = Convert.ToBase64String("test-client"u8);
        var nonce = MijiaCrypto.GenNonce();
        if (encrypted)
        {
            // 压缩后是二进制，用同一对称变换构造加密响应，避免把压缩包转成 UTF-8 字符串。
            var cipher = MijiaCrypto.Rc4Decrypt(MijiaCrypto.SignedNonce(secret, nonce), Convert.ToBase64String(bytes));
            bytes = Encoding.ASCII.GetBytes(Convert.ToBase64String(cipher));
        }

        var result = await MijiaClient.ParseResponseAsync(bytes, secret, nonce);
        Assert.Equal(2, result.GetProperty("result").GetArrayLength());
    }

    [Fact]
    public async Task InvalidEnvelope_ReportsJsonError()
    {
        await Assert.ThrowsAnyAsync<JsonException>(() => MijiaClient.ParseResponseAsync("{"u8.ToArray(), "", ""));
    }
}
