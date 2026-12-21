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

namespace ASC.Tests.Common.ApiFactories;

/// <summary>
/// Writes every request of the test process with the test that sent it, when <c>DOCSPACE_TEST_REQUEST_TRACE</c> names
/// a file: it shows whether a slow test waits for the server or between its own requests. A line holds the test, the
/// second of the run the request started at, its milliseconds up to the response headers, the status, the method and
/// the path.
/// </summary>
internal sealed class RequestTrace(HttpMessageHandler inner, StreamWriter output) : DelegatingHandler(inner)
{
    private static readonly Stopwatch _run = Stopwatch.StartNew();
    private static readonly Lock _lock = new();
    private static readonly Lazy<StreamWriter?> _output = new(Open);

    /// <summary>The handler itself when no file is named.</summary>
    public static HttpMessageHandler Over(HttpMessageHandler handler)
    {
        return _output.Value is { } output ? new RequestTrace(handler, output) : handler;
    }

    public static void Flush()
    {
        if (_output.IsValueCreated && _output.Value is { } output)
        {
            lock (_lock)
            {
                Write(output.Flush);
            }
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var test = TestContext.Current.Test?.TestDisplayName ?? "-";
        var started = _run.Elapsed;
        var status = 0;

        try
        {
            var response = await base.SendAsync(request, cancellationToken);
            status = (int)response.StatusCode;

            return response;
        }
        finally
        {
            var line = string.Create(CultureInfo.InvariantCulture,
                $"{test}\t{started.TotalSeconds:F3}\t{(_run.Elapsed - started).TotalMilliseconds:F0}\t{status}\t{request.Method}\t{request.RequestUri?.AbsolutePath}");

            lock (_lock)
            {
                Write(() => output.WriteLine(line));
            }
        }
    }

    private static StreamWriter? Open()
    {
        var path = Environment.GetEnvironmentVariable("DOCSPACE_TEST_REQUEST_TRACE");

        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        try
        {
            return new StreamWriter(path, append: false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a file another run holds open, or one that cannot be written: the run goes on without the trace
            Console.Error.WriteLine($"The request trace is off: {e.Message}");

            return null;
        }
    }

    // a write that fails (a full disk) loses lines of the trace, never a request of a test
    private static void Write(Action write)
    {
        try
        {
            write();
        }
        catch (IOException e)
        {
            Console.Error.WriteLine($"The request trace lost a line: {e.Message}");
        }
    }
}
