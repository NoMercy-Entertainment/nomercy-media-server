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

using System.Security.AccessControl;
using System.Security.Principal;
using NoMercy.NmSystem.Information;

namespace NoMercy.Tests.NmSystem.Information;

[Trait("Category", "Unit")]
public class AppDataRootTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"nm-appdataroot-{Guid.NewGuid():N}"
    );

    public void Dispose()
    {
        string keys = Path.Combine(_root, "keys");
        if (OperatingSystem.IsWindows() && Directory.Exists(keys))
        {
            DirectoryInfo info = new(keys);
            DirectorySecurity security = info.GetAccessControl();
            security.AddAccessRule(
                new(
                    WindowsIdentity.GetCurrent().User!,
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow
                )
            );
            info.SetAccessControl(security);
        }

        if (Directory.Exists(_root))
            Directory.Delete(_root, true);
    }

    private string MakeRootWithData(string name)
    {
        string folder = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(folder, "data"));
        File.WriteAllText(Path.Combine(folder, "data", "media.db"), "x");
        return folder;
    }

    [Fact]
    public void ResolveBase_RunningAsLocalSystem_UsesCommonApplicationData()
    {
        string result = AppDataRoot.ResolveBase(
            true,
            @"C:\Windows\System32\config\systemprofile\AppData\Local",
            @"C:\ProgramData"
        );

        result.Should().Be(@"C:\ProgramData");
    }

    [Fact]
    public void ResolveBase_RunningAsNormalUser_UsesLocalApplicationData()
    {
        string result = AppDataRoot.ResolveBase(
            false,
            @"C:\Users\Someone\AppData\Local",
            @"C:\ProgramData"
        );

        result.Should().Be(@"C:\Users\Someone\AppData\Local");
    }

    [Fact]
    public void ResolveUserRoot_ServiceHasDataAndUserHasNone_FollowsTheService()
    {
        string service = MakeRootWithData("service");
        string user = Path.Combine(_root, "user");

        AppDataRoot.ResolveUserRoot(user, service).Should().Be(service);
    }

    [Fact]
    public void ResolveUserRoot_UserHasOwnData_KeepsTheUserRoot()
    {
        string service = MakeRootWithData("service");
        string user = MakeRootWithData("user");

        AppDataRoot.ResolveUserRoot(user, service).Should().Be(user);
    }

    [Fact]
    public void ResolveUserRoot_NoServiceData_KeepsTheUserRoot()
    {
        string service = Path.Combine(_root, "service");
        string user = Path.Combine(_root, "user");

        AppDataRoot.ResolveUserRoot(user, service).Should().Be(user);
    }

    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void RestrictToAdministrators_OnWindows_StopsInheritingUsersAccess()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string keys = Path.Combine(_root, "keys");
        Directory.CreateDirectory(keys);
        File.WriteAllText(Path.Combine(keys, "key-1.xml"), "<key />");

        AppDataRoot.RestrictToAdministrators(keys);

        DirectorySecurity security = new DirectoryInfo(keys).GetAccessControl();
        SecurityIdentifier users = new(WellKnownSidType.BuiltinUsersSid, null);
        security.AreAccessRulesProtected.Should().BeTrue();
        security
            .GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Select(rule => rule.IdentityReference)
            .Should()
            .NotContain(users);
        new FileInfo(Path.Combine(keys, "key-1.xml"))
            .GetAccessControl()
            .GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Select(rule => rule.IdentityReference)
            .Should()
            .NotContain(users);
    }
}
