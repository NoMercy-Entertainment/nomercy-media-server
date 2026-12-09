// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Entertainment
//
//  Licensed under the Apache License, Version 2.0. See LICENSE for details.
//
//  SPDX-License-Identifier: Apache-2.0
// -----------------------------------------------------------------------------

using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Api.Media;

// A client may send a word the server does not know yet (a newer app, a typo). The page still answers.
[Trait("Category", "Unit")]
[Trait("Category", "Home")]
public class RuneDeviceHeaderTests
{
    private sealed class NoPermissions : IAccountPermissions
    {
        public IReadOnlySet<Permission> For(ClaimsPrincipal user) => new HashSet<Permission>();
    }

    private static Device Read(string header)
    {
        DefaultHttpContext http = new();
        http.Request.Headers[ClientInfoReader.DeviceHeader] = header;

        return new ClientInfoReader(new NoPermissions(), []).Read(http).Device;
    }

    [Fact]
    public void KnownWords_AreRead()
    {
        Device device = Read("screen=tv; input=dpad");

        Assert.Equal(Screen.Tv, device.Screen);
        Assert.Equal(Input.Dpad, device.Input);
    }

    [Theory]
    [InlineData("screen=desktop; input=mouse")]
    [InlineData("screen=watch; input=pointer")]
    [InlineData("screen=; input=")]
    [InlineData("screen=7; input=7")]
    public void UnknownWords_FallBackToADesktopWithAPointer(string header)
    {
        Device device = Read(header);

        Assert.Equal(Screen.Desktop, device.Screen);
        Assert.Equal(Input.Pointer, device.Input);
    }

    [Fact]
    public void OneUnknownWord_KeepsTheKnownOne()
    {
        Device device = Read("screen=phone; input=mouse");

        Assert.Equal(Screen.Phone, device.Screen);
        Assert.Equal(Input.Pointer, device.Input);
    }
}
