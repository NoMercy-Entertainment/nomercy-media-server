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

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Services;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Queries.Storage;
using NoMercy.NmSystem.Auth;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Storage;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The storage driver writes the dashboard runs; the old driver routes call them and keep their words.</summary>
public sealed class DriverWrites(
    DriverEdits driverEdits,
    DriverQueries driverQueries,
    IStorageFactory storageFactory
) : IDriverWrites
{
    private const string NotFoundText = "Driver not found";
    private const string SystemEditText = "Cannot edit the built-in system local driver.";

    public IReadOnlyList<string> Types() => DriverTypeMetadata.AllUserCreatable;

    public async Task<IReadOnlyList<DriverView>> List(CancellationToken ct) =>
        [.. (await driverQueries.List(ct)).Select(View)];

    public async Task<DriverView?> Find(Ulid id, CancellationToken ct) =>
        await driverQueries.Find(id, ct) switch
        {
            { } driver => View(driver),
            _ => null,
        };

    public async Task<WriteResult<DriverView>> Create(DriverInput input, CancellationToken ct)
    {
        string type = (input.Type ?? string.Empty).Trim().ToLowerInvariant();
        if (Invalid(type, input.Type, input.Config) is { } invalid)
            return invalid;

        if (string.IsNullOrWhiteSpace(input.Name))
            return Refused(WriteStatus.BadRequest, "name is required.");

        if (await driverQueries.NameExists(input.Name))
            return Refused(WriteStatus.Conflict, $"A driver named '{input.Name}' already exists.");

        Driver driver = await Insert(input, type);
        return WriteResult<DriverView>.Done(View(driver), "Driver created");
    }

    private static WriteResult<DriverView>? Invalid(string type, string? requested, JObject? config)
    {
        if (!DriverTypeMetadata.AllUserCreatable.Contains(type))
            return InvalidType(requested);

        return DriverTypeMetadata.ValidateConfig(type, config) switch
        {
            { } error => Refused(WriteStatus.BadRequest, error),
            _ => null,
        };
    }

    private async Task<Driver> Insert(DriverInput input, string type)
    {
        Ulid id = Ulid.NewUlid();
        JObject? config = input.Config;
        if (input.Secret is { } secret && HasMeaningfulCredentials(secret))
            config = WithCredentialsRef(config, StoreCredentials(id, secret));

        Driver driver = new()
        {
            Id = id,
            Name = input.Name!.Trim(),
            Type = type,
            Config = Serialized(config),
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        };

        await driverEdits.CreateAsync(driver);
        return driver;
    }

    public async Task<WriteResult<DriverView>> Update(
        Ulid id,
        DriverInput input,
        CancellationToken ct
    )
    {
        Driver? driver = await driverQueries.ByIdWithFolders(id);
        if (driver is null)
            return Refused(WriteStatus.NotFound, NotFoundText);

        if (id == Driver.SystemLocalDriverId)
            return Refused(WriteStatus.Conflict, SystemEditText);

        if (await ApplyNameAndType(driver, input) is { } rejected)
            return rejected;

        if (ApplyConfig(driver, input) is { } invalid)
            return invalid;

        driver.UpdatedAt = DateTimeOffset.UtcNow;
        await driverEdits.UpdateAsync(driver);
        InvalidateCachedStorage(driver);
        return WriteResult<DriverView>.Done(View(driver), "Driver updated");
    }

    private static WriteResult<DriverView>? ApplyConfig(Driver driver, DriverInput input)
    {
        bool hasSecret = input.Secret is { } secret && HasMeaningfulCredentials(secret);
        JObject? config = input.Config;
        if (hasSecret)
            config ??= ParseConfigJson(driver.Config);

        if (
            config is not null
            && DriverTypeMetadata.ValidateConfig(driver.Type, config) is { } error
        )
            return Refused(WriteStatus.BadRequest, error);

        if (hasSecret && input.Secret is { } stored)
            config = WithCredentialsRef(config, StoreCredentials(driver.Id, stored));

        if (config is not null)
            driver.Config = JsonConvert.SerializeObject(config);

        return null;
    }

    public async Task<WriteResult<DriverView>> UpdateCredentials(
        Ulid id,
        DriverSecret secret,
        CancellationToken ct
    )
    {
        Driver? driver = await driverQueries.ByIdWithFolders(id);
        if (driver is null)
            return Refused(WriteStatus.NotFound, NotFoundText);

        if (!HasMeaningfulCredentials(secret))
            return Refused(
                WriteStatus.BadRequest,
                "access_key and secret_key are both required and must be non-empty."
            );

        if (id == Driver.SystemLocalDriverId)
            return Refused(WriteStatus.Conflict, SystemEditText);

        driver.Config = Serialized(
            WithCredentialsRef(ParseConfigJson(driver.Config), StoreCredentials(id, secret))
        );
        driver.UpdatedAt = DateTimeOffset.UtcNow;
        await driverEdits.UpdateAsync(driver);
        InvalidateCachedStorage(driver);
        return WriteResult<DriverView>.Done(View(driver), "Credentials stored");
    }

    public async Task<WriteResult<bool>> Delete(Ulid id, CancellationToken ct)
    {
        if (id == Driver.SystemLocalDriverId)
            return WriteResult<bool>.Refused(WriteStatus.Conflict, "Cannot delete system driver");

        if (await driverQueries.ByIdWithFolders(id) is not { } driver)
            return WriteResult<bool>.Refused(WriteStatus.NotFound, NotFoundText);

        int folders = await driverQueries.LibraryFolderCount(id);
        if (folders > 0)
            return WriteResult<bool>.Refused(
                WriteStatus.Conflict,
                $"Cannot delete driver '{driver.Name}': {folders} folder(s) are still in use by a library. Remove them from their libraries first."
            );

        CredentialManager.RemoveCredentials($"driver:{id}");
        await driverEdits.DeleteAsync(driver);
        return WriteResult<bool>.Done(true, "Driver deleted");
    }

    private async Task<WriteResult<DriverView>?> ApplyNameAndType(Driver driver, DriverInput input)
    {
        if (input.Name is not null)
        {
            string name = input.Name.Trim();
            if (string.IsNullOrEmpty(name))
                return Refused(WriteStatus.BadRequest, "name cannot be empty.");

            if (await driverQueries.NameExists(name, excludeId: driver.Id))
                return Refused(WriteStatus.Conflict, $"A driver named '{name}' already exists.");

            driver.Name = name;
        }

        if (input.Type is null)
            return null;

        string type = input.Type.Trim().ToLowerInvariant();
        if (!DriverTypeMetadata.AllUserCreatable.Contains(type))
            return InvalidType(input.Type);

        driver.Type = type;
        return null;
    }

    private static WriteResult<DriverView> InvalidType(string? requested) =>
        Refused(
            WriteStatus.BadRequest,
            $"Invalid type '{requested}'. Allowed values: {string.Join(", ", DriverTypeMetadata.AllUserCreatable)}."
        );

    private static WriteResult<DriverView> Refused(WriteStatus status, string message) =>
        WriteResult<DriverView>.Refused(status, message);

    private static string? Serialized(JObject? config) =>
        config switch
        {
            not null => JsonConvert.SerializeObject(config),
            _ => null,
        };

    private static string StoreCredentials(Ulid driverId, DriverSecret secret)
    {
        string credRef = $"driver:{driverId}";
        CredentialManager.SetCredentials(
            target: credRef,
            username: secret.AccessKey,
            password: secret.SecretKey,
            apiKey: string.Empty
        );
        return credRef;
    }

    private static JObject WithCredentialsRef(JObject? config, string credRef)
    {
        config ??= new();
        config["credentialsRef"] = credRef;
        return config;
    }

    private void InvalidateCachedStorage(Driver driver)
    {
        foreach (Ulid folderId in driver.Folders.Select(folder => folder.Id).ToList())
            storageFactory.Invalidate(folderId);
    }

    /// <summary>True when the block carries values to write; a form re-sends a blank block on every edit.</summary>
    public static bool HasMeaningfulCredentials(DriverSecret secret) =>
        !string.IsNullOrWhiteSpace(secret.AccessKey)
        && !string.IsNullOrWhiteSpace(secret.SecretKey);

    public static JObject? ParseConfigJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JObject.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The driver as shown. The stored secret decides "credentials configured", not the key in the config.</summary>
    public static DriverView View(Driver driver) =>
        View(
            new DriverRow(
                driver.Id,
                driver.Name,
                driver.Type,
                driver.Config,
                driver.Folders.Count,
                driver.CreatedAt,
                driver.UpdatedAt
            )
        );

    public static DriverView View(DriverRow driver)
    {
        JObject? config = ParseConfigJson(driver.Config);
        bool configured = CredentialsStored(config);
        config?.Remove("credentialsRef");
        return new(
            driver.Id,
            driver.Name,
            driver.Type,
            config switch
            {
                { HasValues: true } => config,
                _ => null,
            },
            configured,
            driver.Id == Driver.SystemLocalDriverId,
            driver.FolderCount,
            driver.CreatedAt,
            driver.UpdatedAt
        );
    }

    private static bool CredentialsStored(JObject? config)
    {
        if (
            config?["credentialsRef"]?.Value<string>() is not { } credRef
            || string.IsNullOrWhiteSpace(credRef)
        )
            return false;

        UserPass? stored = CredentialManager.Credential(credRef);
        return stored is not null
            && !string.IsNullOrEmpty(stored.Username)
            && !string.IsNullOrEmpty(stored.Password);
    }
}
