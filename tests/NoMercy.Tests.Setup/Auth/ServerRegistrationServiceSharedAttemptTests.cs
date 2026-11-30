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

using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Networking.Certificate;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Status;
using NoMercy.Setup.Auth;
using NoMercy.Tests.Setup.Infrastructure;

namespace NoMercy.Tests.Setup.Auth;

[Trait("Category", "Unit")]
[Collection(ProcessWideSetupStateCollection.Name)]
public sealed class ServerRegistrationServiceSharedAttemptTests : IDisposable
{
    private readonly string? _originalSwitch = Environment.GetEnvironmentVariable(
        ServerRegistrationSwitch.VariableName
    );

    public ServerRegistrationServiceSharedAttemptTests()
    {
        Environment.SetEnvironmentVariable(ServerRegistrationSwitch.VariableName, "true");
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(ServerRegistrationSwitch.VariableName, _originalSwitch);
    }

    private static ServerRegistrationService Build(Mock<ICertificateService> certificate) =>
        new(
            new AuthTokenStore(),
            Mock.Of<IDbContextFactory<AppDbContext>>(),
            Mock.Of<IUserProvisioningService>(),
            Mock.Of<IConnectivityStatus>(),
            certificate.Object
        );

    [Fact]
    public async Task Init_TwoCallersWhileAnAttemptIsRunning_ShareOneAttempt()
    {
        TaskCompletionSource finishCertificate = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        Mock<ICertificateService> certificate = new();
        certificate
            .Setup(c => c.RenewSslCertificate(It.IsAny<string?>(), It.IsAny<int>()))
            .Returns(finishCertificate.Task);
        ServerRegistrationService service = Build(certificate);

        Task first = service.Init();
        Task second = service.Init();
        finishCertificate.SetResult();
        await Task.WhenAll(first, second);

        certificate.Verify(
            c => c.RenewSslCertificate(It.IsAny<string?>(), It.IsAny<int>()),
            Times.Once
        );
    }

    [Fact]
    public async Task Init_ServerAssigned_IsRaisedBeforeTheCertificateStepFinishes()
    {
        TaskCompletionSource finishCertificate = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        Mock<ICertificateService> certificate = new();
        certificate
            .Setup(c => c.RenewSslCertificate(It.IsAny<string?>(), It.IsAny<int>()))
            .Returns(finishCertificate.Task);
        ServerRegistrationService service = Build(certificate);
        int assignedRaised = 0;
        service.ServerAssigned += () => assignedRaised++;

        Task init = service.Init();
        int raisedWhileCertificatePending = assignedRaised;
        bool initFinishedEarly = init.IsCompleted;
        finishCertificate.SetResult();
        await init;

        raisedWhileCertificatePending.Should().Be(1);
        initFinishedEarly.Should().BeFalse();
    }
}
