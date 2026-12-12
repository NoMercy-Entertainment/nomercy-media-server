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

using FluentAssertions;
using NoMercy.Storage;
using Xunit;

namespace NoMercy.Tests.Storage.Contract;

/// <summary>
/// #111: a storage driver without a contract suite is a driver nobody proved. Every
/// concrete IStorageDriver must have a XxxStorageContractTests class (Xxx = the driver name).
/// </summary>
[Trait("Category", "Unit")]
public class EveryDriverHasAContractSuiteTests
{
    [Fact]
    public void EveryShippedDriver_HasAContractSuite()
    {
        IEnumerable<Type> drivers = typeof(IStorageDriver).Assembly.GetTypes().Where(IsDriver);
        IEnumerable<string> suites = typeof(IStorageContractTests)
            .Assembly.GetTypes()
            .Where(t => !t.IsAbstract && t.IsAssignableTo(typeof(IStorageContractTests)))
            .Select(t => t.Name);

        MissingSuites(drivers, suites).Should().BeEmpty();
    }

    [Fact]
    public void MissingSuites_NamesADriverWithoutASuite()
    {
        MissingSuites([typeof(FakeNewStorageDriver)], ["LocalStorageContractTests"])
            .Should()
            .Equal("FakeNewStorageContractTests");
    }

    [Fact]
    public void MissingSuites_AcceptsADriverWithItsSuite()
    {
        MissingSuites([typeof(FakeNewStorageDriver)], ["FakeNewStorageContractTests"])
            .Should()
            .BeEmpty();
    }

    private static bool IsDriver(Type type) =>
        type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IStorageDriver));

    private static List<string> MissingSuites(IEnumerable<Type> drivers, IEnumerable<string> suites)
    {
        HashSet<string> present = [.. suites];
        return
        [
            .. drivers
                .Select(d => d.Name.Replace("StorageDriver", "StorageContractTests"))
                .Where(expected => !present.Contains(expected)),
        ];
    }

    private abstract class FakeNewStorageDriver;
}
