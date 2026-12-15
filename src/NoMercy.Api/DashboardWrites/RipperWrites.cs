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

using NoMercy.NmSystem.Dto;
using NoMercy.OpticalMedia.Drives;
using NoMercy.OpticalMedia.Rip;
using NoMercy.OpticalMedia.Sources;
using NoMercy.Pages.Dashboard.Actions;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.Api.DashboardWrites;

public sealed class RipperWrites(
    IDriveMonitor driveMonitor,
    IDriveTray driveTray,
    IDiscRipPreparationService preparation,
    IJobDispatcher jobDispatcher
) : IRipperWrites
{
    public const string NoDrive = "Drive path is required";
    public const string NoTitle = "At least one title must be selected";

    public WriteResult<string> OpenTray(string drivePath) =>
        Tray(drivePath, driveTray.Open, "Drive opened.", "Failed to open drive");

    public WriteResult<string> CloseTray(string drivePath) =>
        Tray(drivePath, driveTray.Close, "Drive closed.", "Failed to close drive");

    public async Task<WriteResult<string>> Rip(RipChoice choice, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(choice.DrivePath))
            return WriteResult<string>.Refused(WriteStatus.BadRequest, NoDrive);

        DiscDrive? drive = FindDrive(choice.DrivePath);
        if (drive is null || !drive.HasDisc)
            return WriteResult<string>.Refused(WriteStatus.NotFound, $"No disc loaded in {choice.DrivePath}");

        if (choice.TitleIndices.Length == 0 && drive.DiscType != OpticalDiscType.Cd)
            return WriteResult<string>.Refused(WriteStatus.BadRequest, NoTitle);

        return await Dispatch(drive, choice, ct);
    }

    private async Task<WriteResult<string>> Dispatch(DiscDrive drive, RipChoice choice, CancellationToken ct)
    {
        RipRequest request = new(
            choice.DrivePath,
            choice.TitleIndices,
            null,
            null,
            choice.LibraryId,
            choice.FolderId,
            choice.EncodingProfileId,
            [],
            [],
            choice.RawOnly switch { true => RipMode.RipToRaw, false => RipMode.RipAndEncode }
        );
        DiscRipPreparationResult prepared = await preparation.PrepareAsync(drive, request, ct);
        if (!prepared.Success)
            return WriteResult<string>.Refused(WriteStatus.BadRequest, prepared.ErrorMessage!);

        DiscRipJob job = JobOf(prepared);
        jobDispatcher.Dispatch(job, job.QueueName, job.Priority);

        return WriteResult<string>.Done(job.JobId.ToString(), "Rip queued");
    }

    /// <summary>The rip job a prepared disc becomes; the old optical route builds it the same way.</summary>
    public static DiscRipJob JobOf(DiscRipPreparationResult prepared) =>
        new(
            prepared.EnrichedRequest!,
            prepared.OutputDir!,
            prepared.TargetFolderId,
            prepared.TargetLibraryId,
            prepared.TargetLibraryType
        );

    private static WriteResult<string> Tray(
        string drivePath,
        Func<string, bool> move,
        string done,
        string failed
    ) =>
        string.IsNullOrWhiteSpace(drivePath) switch
        {
            true => WriteResult<string>.Refused(WriteStatus.BadRequest, NoDrive),
            false => move(drivePath) switch
            {
                true => WriteResult<string>.Done(done, done),
                false => WriteResult<string>.Refused(WriteStatus.BadRequest, failed),
            },
        };

    private DiscDrive? FindDrive(string drivePath) =>
        driveMonitor
            .GetDrives()
            .FirstOrDefault(drive =>
                drive.Path.TrimEnd(Path.DirectorySeparatorChar)
                    .Equals(drivePath.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
            );
}
