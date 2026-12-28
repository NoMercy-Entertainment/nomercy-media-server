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

using System.Text;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Composition;
using NoMercy.Storage;

namespace NoMercy.Encoder.Hardware;

/// <summary>
/// Persists <see cref="SpeedIndex"/> measurements to a single JSON file at
/// <see cref="EncoderOptions.SpeedIndexCachePath"/>. Corrupt / missing files
/// are logged and treated as "no cache" so the benchmark simply recalibrates.
/// </summary>
public class JsonSpeedIndexStore(
    EncoderOptions options,
    ILogger<JsonSpeedIndexStore> logger,
    IStorage storage
) : ISpeedIndexStore
{
    private DateTime? _lastCalibratedAt;
    private int? _loadedSchemaVersion;

    public DateTime? LastCalibratedAt => _lastCalibratedAt;

    public int? LoadedSchemaVersion => _loadedSchemaVersion;

    public SpeedIndex? Load()
    {
        string? path = options.SpeedIndexCachePath;
        if (string.IsNullOrWhiteSpace(path) || !storage.Exists(path))
            return null;

        try
        {
            string json = Encoding.UTF8.GetString(storage.Read(path));
            SpeedIndexDto? dto = JsonConvert.DeserializeObject<SpeedIndexDto>(json);
            if (dto is null)
                return null;

            Dictionary<SpeedKey, SpeedMeasurement> map = new();
            foreach (SpeedEntryDto entry in dto.Entries)
            {
                SpeedKey key = new(
                    entry.Codec,
                    entry.Encoder,
                    entry.Width,
                    entry.DeviceName,
                    entry.BitDepth ?? SpeedIndex.PlainBitDepth
                );
                map[key] = new(entry.Fps, entry.SpeedMultiplier, entry.MeasuredAt);
            }

            _lastCalibratedAt = dto.CalibratedAt;
            // SchemaVersion is optional in the on-disk shape so existing
            // caches written before the field was introduced load as null
            // and trip the version-mismatch invalidation in
            // HardwareBenchmark.NeedsRecalibration on the next boot.
            _loadedSchemaVersion = dto.SchemaVersion;
            return new(map) { Skipped = dto.Skipped ?? [] };
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Could not load SpeedIndex cache at {Path} — treating as empty",
                path
            );
            return null;
        }
    }

    public void Save(SpeedIndex index)
    {
        string? path = options.SpeedIndexCachePath;
        if (string.IsNullOrWhiteSpace(path))
        {
            logger.LogDebug("No SpeedIndexCachePath configured — skipping save");
            return;
        }

        try
        {
            storage.CreateDirectory(Path.GetDirectoryName(path)!);

            DateTime now = DateTime.UtcNow;
            SpeedIndexDto dto = new(
                CalibratedAt: now,
                SchemaVersion: HardwareBenchmark.BenchmarkSchemaVersion,
                // 8-bit last: an older server reads no bit depth and keeps the last entry of a size.
                Entries: index
                    .Measurements.OrderByDescending(measurement => measurement.Key.BitDepth)
                    .Select(kvp => new SpeedEntryDto(
                        Codec: kvp.Key.Codec,
                        Encoder: kvp.Key.Encoder,
                        Width: kvp.Key.Width,
                        DeviceName: kvp.Key.DeviceName,
                        Fps: kvp.Value.Fps,
                        SpeedMultiplier: kvp.Value.SpeedMultiplier,
                        MeasuredAt: kvp.Value.MeasuredAt,
                        BitDepth: kvp.Key.BitDepth
                    ))
                    .ToArray(),
                Skipped: index.Skipped
            );

            string tmp = path + ".tmp";
            storage.Write(
                tmp,
                Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(dto, Formatting.Indented))
            );
            if (storage.Exists(path))
                storage.Delete(path);
            storage.Move(tmp, path);

            _lastCalibratedAt = now;
            _loadedSchemaVersion = HardwareBenchmark.BenchmarkSchemaVersion;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not save SpeedIndex cache to {Path}", path);
        }
    }

    // SchemaVersion is nullable in the on-disk shape so caches written
    // before the field was introduced still parse — they load with
    // SchemaVersion = null and the recalibration check treats null as
    // "older than every shipped version" and fires a fresh benchmark.
    private sealed record SpeedIndexDto(
        DateTime CalibratedAt,
        SpeedEntryDto[] Entries,
        int? SchemaVersion = null,
        IReadOnlyList<SpeedKey>? Skipped = null
    );

    private sealed record SpeedEntryDto(
        VideoCodecType Codec,
        string Encoder,
        int Width,
        string? DeviceName,
        double Fps,
        double SpeedMultiplier,
        DateTime MeasuredAt,
        int? BitDepth = null
    );
}
