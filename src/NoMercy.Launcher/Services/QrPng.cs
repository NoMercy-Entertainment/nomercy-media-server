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

using QRCoder;

namespace NoMercy.Launcher.Services;

/// <summary>The sign-in QR code, drawn the way the server's setup page draws it.</summary>
public static class QrPng
{
    public static byte[] Create(string url)
    {
        using QRCodeGenerator generator = new();
        using QRCodeData data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.L);
        using PngByteQRCode code = new(data);
        return code.GetGraphic(8);
    }
}
