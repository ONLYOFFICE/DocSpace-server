// Copyright (C) Ascensio System SIA, 2009-2026
//
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
//
// This program is distributed WITHOUT ANY WARRANTY, without even the implied
// warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. For
// details, see the GNU AGPL at: https://www.gnu.org/licenses/agpl-3.0.html
//
// You can contact Ascensio System SIA by email at info@onlyoffice.com
// or by postal mail at 20A-6 Ernesta Birznieka-Upisha Street, Riga,
// LV-1050, Latvia, European Union.
//
// The interactive user interfaces in modified versions of the Program
// are required to display Appropriate Legal Notices in accordance with
// Section 5 of the GNU AGPL version 3.
//
// No trademark rights are granted under this License.
//
// All non-code elements of the Product, including illustrations,
// icon sets, and technical writing content, are licensed under the
// Creative Commons Attribution-ShareAlike 4.0 International License:
// https://creativecommons.org/licenses/by-sa/4.0/legalcode
//
// This license applies only to such non-code elements and does not
// modify or replace the licensing terms applicable to the Program's
// source code, which remains licensed under the GNU Affero General
// Public License v3.
//
// SPDX-License-Identifier: AGPL-3.0-only

namespace ASC.Data.Backup.Core.Tests;

/// <summary>
/// The accounting service numbers its sessions as int64, so the backup request event carries the billing session id
/// as a long. The field was an int before: during a rolling update a request written by one version is read by the
/// other, and the protobuf encoding of field 10 has to be the same for both while the id fits an int.
/// </summary>
public class BackupRequestIntegrationEventTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(42)]
    [InlineData(int.MaxValue)]
    public void SessionIdField_AsIntAndAsLong_IsWrittenTheSameAndReadByTheOther(int sessionId)
    {
        var asInt = Write(new SessionIdAsInt { SessionId = sessionId });
        var asLong = Write(new SessionIdAsLong { SessionId = sessionId });

        asLong.Should().Equal(asInt);
        Read<SessionIdAsLong>(asInt).SessionId.Should().Be(sessionId);
        Read<SessionIdAsInt>(asLong).SessionId.Should().Be(sessionId);
    }

    [Fact]
    public void BackupRequest_SessionIdAboveTheIntRange_IsCarriedWhole()
    {
        var serializer = new ProtobufSerializer();
        var request = new BackupRequestIntegrationEvent(BackupStorageType.Documents, 1, Guid.NewGuid(), [], billingSessionId: 2147483648L);

        var read = serializer.Deserialize<BackupRequestIntegrationEvent>(serializer.Serialize(request));

        read.BillingSessionId.Should().Be(2147483648L);
    }

    private static byte[] Write<T>(T item)
    {
        using var stream = new MemoryStream();
        Serializer.Serialize(stream, item);

        return stream.ToArray();
    }

    private static T Read<T>(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);

        return Serializer.Deserialize<T>(stream);
    }

    // The field of the event before and after it was widened, alone: what protobuf-net writes for it does not depend on
    // the rest of the contract.
    [ProtoContract]
    public sealed class SessionIdAsInt
    {
        [ProtoMember(10)]
        public int SessionId { get; set; }
    }

    [ProtoContract]
    public sealed class SessionIdAsLong
    {
        [ProtoMember(10)]
        public long SessionId { get; set; }
    }
}
