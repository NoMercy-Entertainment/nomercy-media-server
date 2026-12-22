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
using NoMercy.Database.Models.Users;

namespace NoMercy.Tests.Database;

public class UserWireShapeTests
{
    [Fact]
    public void AUser_StillSendsAnEmptyNotificationList()
    {
        JObject wire = JObject.Parse(JsonConvert.SerializeObject(new User()));

        JToken? notifications = wire["notification_user"];

        Assert.NotNull(notifications);
        Assert.Equal(JTokenType.Array, notifications.Type);
        Assert.Empty(notifications);
    }
}
