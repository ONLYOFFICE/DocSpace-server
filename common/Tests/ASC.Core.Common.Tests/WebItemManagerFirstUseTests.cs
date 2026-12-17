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
/// <c>WebItemManager</c> loads its items on the first call. A caller that arrives while another caller is finishing
/// that load gets the loaded items too.
/// </summary>
public class WebItemManagerFirstUseTests
{
    private const int Managers = 20000;
    private const int Callers = 4;

    [Fact]
    public void GetItemsAll_CalledBySeveralThreadsOnAManagerNobodyHasUsed_GivesEveryCallerTheItems()
    {
        // Arrange
        using var services = new ServiceCollection().AddSingleton<IWebItem>(new Item()).BuildServiceProvider();
        var configuration = new ConfigurationBuilder().Build();
        var managers = new WebItemManager[Managers];
        for (var i = 0; i < Managers; i++)
        {
            managers[i] = new WebItemManager(services, configuration, NullLoggerFactory.Instance);
        }

        var failures = new ConcurrentQueue<string>();
        var turn = -1;
        var done = 0;

        // Each caller reaches the manager of a turn a little later than the previous one, and the step between them
        // changes with the turn, so over the turns the callers arrive at different moments of another caller's load.
        var callers = Enumerable.Range(0, Callers).Select(caller => new Thread(() =>
        {
            for (var i = 0; i < Managers; i++)
            {
                while (Volatile.Read(ref turn) != i)
                {
                    Thread.SpinWait(1);
                }

                Thread.SpinWait(caller * (i % 256));

                try
                {
                    var count = managers[i].GetItemsAll().Count;
                    if (count != 1)
                    {
                        failures.Enqueue($"turn {i}, caller {caller}: {count} items");
                    }
                }
                catch (Exception e)
                {
                    failures.Enqueue($"turn {i}, caller {caller}: {e.GetType().Name}");
                }

                Interlocked.Increment(ref done);
            }
        }) { IsBackground = true }).ToList();

        // Act
        callers.ForEach(t => t.Start());
        for (var i = 0; i < Managers; i++)
        {
            Volatile.Write(ref done, 0);
            Volatile.Write(ref turn, i);
            while (Volatile.Read(ref done) != Callers)
            {
                Thread.SpinWait(1);
            }
        }

        callers.ForEach(t => t.Join());

        // Assert
        failures.Should().BeEmpty();
    }

    private sealed class Item : IWebItem
    {
        public Guid ID { get; } = Guid.NewGuid();
        public string Name => "item";
        public string Description => "";
        public string StartURL => "";
        public string ApiURL => "";
        public string HelpURL => "";
        public string ProductClassName => "";
        public bool Visible => true;
        public WebItemContext Context => null!;
    }
}
