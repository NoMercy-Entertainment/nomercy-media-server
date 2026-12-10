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

using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace NoMercy.Database.Models.Users;

[PrimaryKey(nameof(Id))]
[Index(nameof(DeviceId), IsUnique = true)]
public class Device : Timestamps
{
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    [JsonProperty("id")]
    public Ulid Id { get; set; } = Ulid.NewUlid();

    [JsonProperty("device_id")]
    public string DeviceId { get; set; } = string.Empty;

    [JsonProperty("browser")]
    public string Browser { get; set; } = string.Empty;

    [JsonProperty("os")]
    public string Os { get; set; } = string.Empty;

    [Column("Device")]
    [JsonProperty("model")]
    public string Model { get; set; } = string.Empty;

    [JsonProperty("type")]
    public string Type { get; set; } = null!;

    [JsonProperty("name")]
    public string Name { get; set; } = string.Empty;

    [JsonProperty("custom_name")]
    public string? CustomName { get; set; }

    [JsonProperty("version")]
    public string Version { get; set; } = string.Empty;

    [JsonProperty("ip")]
    public string Ip { get; set; } = string.Empty;

    [JsonProperty("activity_logs")]
    public virtual ICollection<ActivityLog> ActivityLogs { get; set; } = [];

    [JsonProperty("is_active")]
    public bool IsActive { get; set; }

    public const int DefaultVolumePercent = 50;

    [JsonProperty("volume_percent")]
    public int? VolumePercent { get; set; }

    [JsonProperty("fingerprint")]
    public string? Fingerprint { get; set; }

    [JsonProperty("owner_user_id")]
    public Guid? OwnerUserId { get; set; }

    [JsonProperty("lan_ip")]
    public string? LanIp { get; set; }

    [JsonProperty("lan_port")]
    public int? LanPort { get; set; }

    [JsonProperty("ws_connected_at")]
    public DateTime? WsConnectedAt { get; set; }

    [JsonProperty("mdns_seen_at")]
    public DateTime? MdnsSeenAt { get; set; }

    [Column(TypeName = "TEXT")]
    [JsonProperty("capabilities_json")]
    public string? CapabilitiesJson { get; set; }

    // The device.hello capabilities as typed columns. Type stays one release for old clients.
    [JsonProperty("kind")]
    public string? Kind { get; set; }

    [JsonProperty("kinds")]
    public List<string> Kinds { get; set; } = [];

    [JsonProperty("screen")]
    public bool? Screen { get; set; }

    [JsonProperty("input")]
    public List<string> Input { get; set; } = [];

    [JsonProperty("audio_codecs")]
    public List<string> AudioCodecs { get; set; } = [];

    [JsonProperty("audio_channels")]
    public int? AudioChannels { get; set; }

    [JsonProperty("video_max_height")]
    public int? VideoMaxHeight { get; set; }

    [JsonProperty("hdr")]
    public List<string> Hdr { get; set; } = [];

    [JsonProperty("video_codecs")]
    public List<string> VideoCodecs { get; set; } = [];

    [JsonProperty("cast_target")]
    public bool? CastTarget { get; set; }

    /// <summary>Written by /realtime only (hello, last disconnect); null for a client that never sent device.hello.</summary>
    [JsonProperty("last_seen")]
    public DateTime? LastSeen { get; set; }

    public virtual User? OwnerUser { get; set; }
}
