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


namespace ASC.Core.Common.Tests;

/// <summary>
/// <c>GeolocationHelper.GetIPGeolocationFromHttpContextAsync</c> reads the client address from the <c>HttpContext</c>
/// of the request, which is not thread-safe. A listing maps its entries on several workers that share one scope
/// (<c>FolderContentDtoHelper</c>), and each of them asks for the tenant quota and, through it, for that address. The
/// first read of the connection after a feature was set rebuilds a cache inside the context; two such reads at the
/// same moment either left one caller without the connection feature (a <c>NullReferenceException</c> in
/// <c>DefaultConnectionInfo.RemoteIpAddress</c>, a 500 for the listing) or replaced the feature with an empty one,
/// which loses the address for the rest of the request.
/// </summary>
public class GeolocationHelperConcurrentReadTests
{
    private const int Readers = 8;
    private const int Rounds = 20_000;

    [Fact]
    public void GetIPGeolocationFromHttpContextAsync_ReadersOfOneScopeAtTheSameMoment_NoneFailsAndTheAddressStays()
    {
        // Arrange: a loopback address needs no lookup, so the helper works without a database and a cache
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpConnectionFeature>(new HttpConnectionFeature { RemoteIpAddress = IPAddress.Loopback });
        var helper = new GeolocationHelper(null, NullLogger<GeolocationHelper>.Instance, new HttpContextAccessor { HttpContext = context }, null);

        var cancellationToken = TestContext.Current.CancellationToken;
        var failures = new ConcurrentQueue<Exception>();
        using var start = new Barrier(Readers + 1);
        using var finish = new Barrier(Readers + 1);
        var stop = false;

        var readers = Enumerable.Range(0, Readers).Select(_ => new Thread(() =>
        {
            try
            {
                while (true)
                {
                    start.SignalAndWait(cancellationToken);
                    if (Volatile.Read(ref stop))
                    {
                        return;
                    }

                    // The address is read before the first await, so the task is complete when the call returns
                    var read = helper.GetIPGeolocationFromHttpContextAsync();
                    if (read.Exception != null)
                    {
                        failures.Enqueue(read.Exception.InnerException ?? read.Exception);
                    }

                    finish.SignalAndWait(cancellationToken);
                }
            }
            catch (OperationCanceledException)
            {
                // the test run was cancelled: the reader ends with it
            }
        })
        { IsBackground = true }).ToList();
        readers.ForEach(reader => reader.Start());

        // Act: every round sets a feature, as a middleware does, and lets all readers go at once
        for (var round = 0; round < Rounds && failures.IsEmpty; round++)
        {
            context.Features.Set(new FeatureOfAMiddleware());
            start.SignalAndWait(cancellationToken);
            finish.SignalAndWait(cancellationToken);
        }

        Volatile.Write(ref stop, true);
        start.SignalAndWait(cancellationToken);
        readers.ForEach(reader => reader.Join());

        // Assert
        failures.Should().BeEmpty();
        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Loopback);
    }

    private sealed class FeatureOfAMiddleware;
}
