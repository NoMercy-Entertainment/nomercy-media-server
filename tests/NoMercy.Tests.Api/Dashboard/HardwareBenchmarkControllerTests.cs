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

using Microsoft.AspNetCore.Mvc;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Controllers.V1.Dashboard.Encoder;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Hardware;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Dashboard")]
public class HardwareBenchmarkControllerTests
{
    [Fact]
    public void GetCachedIndex_MeasuredInBothBitDepths_ListsEachSizeOnce()
    {
        SpeedKey plain = new(VideoCodecType.H265, "libx265", 1920, DeviceName: null);
        SpeedIndex measured = new(
            new()
            {
                [plain] = new(60, 2, DateTime.UnixEpoch),
                [plain with { BitDepth = 10 }] = new(45, 1.5, DateTime.UnixEpoch),
            }
        );
        Mock<IHardwareBenchmark> benchmark = new();
        benchmark.Setup(run => run.GetCachedIndex()).Returns(measured);

        IActionResult answer = new HardwareBenchmarkController(benchmark.Object).GetCachedIndex();

        object? body = answer.Should().BeOfType<OkObjectResult>().Subject.Value;
        JToken row = JObject
            .FromObject(body ?? new object())["measurements"]
            .Should()
            .ContainSingle()
            .Subject;
        row.Value<int>("width").Should().Be(1920);
        row.Value<double>("fps").Should().Be(60);
    }
}
