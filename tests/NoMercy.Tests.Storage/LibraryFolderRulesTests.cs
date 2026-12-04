// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using NoMercy.Storage.Validation;
using Xunit;

namespace NoMercy.Tests.Storage;

[Trait("Category", "Unit")]
public class LibraryFolderRulesTests
{
    [Theory]
    [InlineData("C:/")]
    [InlineData("C:\\")]
    [InlineData("D:\\")]
    [InlineData("d:")]
    [InlineData("/")]
    [InlineData("\\")]
    [InlineData("  C:/  ")]
    [InlineData("C:/Windows")]
    [InlineData("C:\\Program Files\\Some App")]
    [InlineData("/usr")]
    [InlineData("/etc/nginx")]
    [InlineData("/home")]
    public void Evaluate_DriveRootOrSystemFolder_IsRefusedWithAReason(string path)
    {
        LibraryFolderVerdict verdict = LibraryFolderRules.Evaluate(path);

        Assert.False(verdict.Allowed);
        Assert.False(string.IsNullOrWhiteSpace(verdict.Reason));
    }

    [Fact]
    public void Evaluate_UserProfileRoot_IsRefused()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        LibraryFolderVerdict verdict = LibraryFolderRules.Evaluate(profile);

        Assert.False(verdict.Allowed);
    }

    [Fact]
    public void Evaluate_AppDataFolder_IsRefused()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        LibraryFolderVerdict verdict = LibraryFolderRules.Evaluate(appData);

        Assert.False(verdict.Allowed);
    }

    [Theory]
    [InlineData("D:/Media/Films")]
    [InlineData("E:\\Movies")]
    [InlineData("/mnt/media/films")]
    [InlineData("/home/someone/Videos")]
    [InlineData("//nas-01/media/films")]
    [InlineData("s3://bucket/")]
    public void Evaluate_NormalMediaFolder_IsAllowed(string path)
    {
        LibraryFolderVerdict verdict = LibraryFolderRules.Evaluate(path);

        Assert.True(verdict.Allowed);
        Assert.Null(verdict.Reason);
    }

    [Fact]
    public void Evaluate_FolderInsideTheUserProfile_IsAllowed()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        LibraryFolderVerdict verdict = LibraryFolderRules.Evaluate(Path.Combine(profile, "Videos"));

        Assert.True(verdict.Allowed);
    }
}
