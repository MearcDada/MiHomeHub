// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using MiHomeHub.Models;
using MiHomeHub.ViewModels;
using Xunit;

namespace MiHomeHub.Tests;

public class DesktopAcTests
{
    [Fact]
    public void AcMeta_CanBeReadBeforeAndAfterDeviceSelection()
    {
        Assert.Equal("", DesktopAcVm.GetAcMeta(null));
        var device = new MijiaDevice { IsOnline = true, IsOn = true, AcMode = 1 };
        Assert.Equal("运行中", DesktopAcVm.GetAcMeta(device));

        device.AcSchema = new AcControlSchema
        {
            Valid = true,
            Modes = { new AcOptionItem { Value = 1, Label = "制冷" } }
        };
        Assert.Equal("制冷", DesktopAcVm.GetAcMeta(device));
        device.IsOn = false;
        Assert.Equal("已关机", DesktopAcVm.GetAcMeta(device));
        device.IsOnline = false;
        Assert.Equal("离线", DesktopAcVm.GetAcMeta(device));
        Assert.Equal("", DesktopAcVm.GetAcMeta(null));
    }
}
