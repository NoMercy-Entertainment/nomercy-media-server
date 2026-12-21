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

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Encoder.Execution;

namespace NoMercy.Tests.Encoder.Execution;

/// <summary>The server-wide pause is its own hold next to the single-task pause and the playback yield.</summary>
public class ServerPauseHoldTests
{
    private const int ProcessId = 4242;

    private readonly Mock<IProcessSuspender> _suspender = new();
    private readonly ProcessThrottle _throttle;

    public ServerPauseHoldTests()
    {
        _throttle = new(NullLogger<ProcessThrottle>.Instance, _suspender.Object);
    }

    [Fact]
    public void EndServerPause_KeepsATaskPausedOnItsOwn()
    {
        _throttle.Suspend(ProcessId);
        _throttle.HoldForServerPause(ProcessId);

        _throttle.EndServerPause(ProcessId);

        _throttle.IsSuspended(ProcessId).Should().BeTrue();
        _suspender.Verify(s => s.Resume(ProcessId), Times.Never);

        _throttle.Resume(ProcessId);
        _suspender.Verify(s => s.Resume(ProcessId), Times.Once);
    }

    [Fact]
    public void ResumeOfOneTask_DoesNotEndTheServerPause()
    {
        _throttle.HoldForServerPause(ProcessId);
        _throttle.Suspend(ProcessId);

        _throttle.Resume(ProcessId);

        _throttle.IsSuspended(ProcessId).Should().BeTrue();
        _suspender.Verify(s => s.Resume(ProcessId), Times.Never);
    }

    [Fact]
    public void EndServerPause_KeepsAProcessThatYieldsToPlayback()
    {
        _throttle.YieldToPlayback(ProcessId);
        _throttle.HoldForServerPause(ProcessId);

        _throttle.EndServerPause(ProcessId);

        _throttle.IsSuspended(ProcessId).Should().BeTrue();
        _suspender.Verify(s => s.Suspend(ProcessId), Times.Once);
        _suspender.Verify(s => s.Resume(ProcessId), Times.Never);
    }

    [Fact]
    public void Forget_DropsTheServerPauseToo_SoAReusedPidStartsClean()
    {
        _throttle.HoldForServerPause(ProcessId);

        _throttle.Forget(ProcessId);

        _throttle.IsSuspended(ProcessId).Should().BeFalse();
    }
}
