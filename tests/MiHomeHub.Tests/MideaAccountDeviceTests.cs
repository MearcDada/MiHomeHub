// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using MiHomeHub.Services.ThirdParty;
using MiHomeHub.Services.ThirdParty.Midea;
using Xunit;

namespace MiHomeHub.Tests;

public class MideaAccountDeviceTests
{
    [Fact]
    public void NoLanDevices_ShowsAllSevenFromSavedAccount()
    {
        var map = new Dictionary<string, string>();
        for (var id = 1; id <= 7; id++)
        {
            map[$"owned:{id}"] = "1";
            map[$"name:{id}"] = $"空调 {id}";
            map[$"room:{id}"] = "客厅";
            map[$"model:{id}"] = "AC-01";
        }

        var rows = MideaProvider.AccountOnlyDevicesFrom(map, []);
        Assert.Equal(7, rows.Count);
        Assert.Contains(new MideaAccountDevice("空调 1", "客厅 · AC-01"), rows);
        Assert.Empty(MideaProvider.AccountOnlyDevicesFrom(map, Enumerable.Range(1, 7).Select(id => id.ToString())));
    }

    [Fact]
    public void KnownOrDismissedDevices_AreExcludedByIdEvenWithIdenticalNames()
    {
        var map = new Dictionary<string, string>
        {
            ["name:1"] = "空调", ["name:2"] = "空调", ["room:2"] = "主卧",
            ["owned:3"] = "1", ["ignore:3"] = "1",
            ["owned:4"] = "1", ["removed:4"] = "1",
            ["allow:5"] = "1", ["owned:invalid"] = "1",
        };

        var row = Assert.Single(MideaProvider.AccountOnlyDevicesFrom(map, ["1"]));
        Assert.Equal(new MideaAccountDevice("空调", "主卧"), row);
    }

    [Fact]
    public void MissingName_UsesShortIdentifierAndModel()
    {
        var map = new Dictionary<string, string> { ["owned:12345678"] = "1", ["model:12345678"] = "AC-02" };
        var row = Assert.Single(MideaProvider.AccountOnlyDevicesFrom(map, []));
        Assert.Equal(new MideaAccountDevice("美的设备 5678", "AC-02"), row);
    }
}
