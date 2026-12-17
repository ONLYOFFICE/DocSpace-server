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

namespace ASC.Core.Notify.Socket;

/// <summary>
/// The machine-key token a backend client sends when it connects to the socket hub ("ASC socketio:yyyyMMddHHmmss:hash"): an HMAC-SHA1
/// of the date and the key name, accepted while the date is within the trust interval of now. The same token
/// common/ASC.Socket.IO checked in app/middleware/authService.js, which accepted any date in the future.
/// </summary>
public static class SocketAuthToken
{
    public const string KeyName = "socketio";

    /// <summary>How old a token may be, or how far ahead the clock of its sender: 5 minutes.</summary>
    public static readonly TimeSpan TrustInterval = TimeSpan.FromMinutes(5);

    public static string Create(byte[] machineKey, DateTime utcNow, string keyName = KeyName)
    {
        var date = utcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        return $"ASC {keyName}:{date}:{Hash(machineKey, date, keyName)}";
    }

    /// <summary>
    /// True for a token made with <paramref name="machineKey"/> no further than <see cref="TrustInterval"/> from
    /// <paramref name="utcNow"/>. authService.js read the key name from the fifth character on, whatever the first
    /// four were, and compared the base64 hash exactly; so does this check.
    /// </summary>
    public static bool Validate(string token, byte[] machineKey, DateTime utcNow)
    {
        if (string.IsNullOrEmpty(token))
        {
            return false;
        }

        var parts = token.Split(':');
        if (parts.Length < 3 || parts[0].Length < 4)
        {
            return false;
        }

        var keyName = parts[0][4..];
        var date = parts[1];
        if (!DateTime.TryParseExact(date, "yyyyMMddHHmmss", CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var issued))
        {
            return false;
        }

        if ((utcNow - issued).Duration() > TrustInterval)
        {
            return false;
        }

        var expected = Encoding.ASCII.GetBytes(Hash(machineKey, date, keyName));
        return CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(parts[2]));
    }

    private static string Hash(byte[] machineKey, string date, string keyName)
    {
        using var hasher = new HMACSHA1(machineKey);
        return Convert.ToBase64String(hasher.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", date, keyName))));
    }
}

/// <summary>
/// The socket hub of this process, when the process serves the sockets itself (Web.Studio, the monolith): events go
/// to it directly instead of through the pub/sub channel.
/// </summary>
public interface ILocalSocketHub
{
    /// <summary>Emits what the hub method emits for the JSON body. False for a hub or method it does not serve.</summary>
    bool Dispatch(string hub, string method, ReadOnlySpan<byte> body);
}

/// <summary>
/// What the socket handshake decides without I/O, so a unit test reaches it; Web.Studio applies the decisions.
/// </summary>
public static class SocketHandshakeRules
{
    private const string BearerScheme = "Bearer ";

    /// <summary>
    /// The scopes an OAuth token opens a socket with, one is enough: those that let it read <c>GET api/2.0/files</c>,
    /// whose entries the events of the file and folder rooms carry.
    /// </summary>
    public static readonly IReadOnlyCollection<string> OAuthScopes =
    [
        AuthConstants.Claim_ScopeGlobalRead.Value,
        AuthConstants.Claim_ScopeGlobalWrite.Value,
        "files:read",
        "files:write"
    ];

    /// <summary>
    /// The token of a bearer Authorization header, null for another scheme. The scheme is compared without case: the
    /// client's SocketHelper sends "bearer", which the API's authentication does not take for a token.
    /// </summary>
    public static string GetBearerToken(string authorization) =>
        authorization is not null && authorization.StartsWith(BearerScheme, StringComparison.OrdinalIgnoreCase)
            ? authorization[BearerScheme.Length..].Trim()
            : null;

    /// <summary>
    /// When a socket opened with a token that expires at <paramref name="validTo"/> (UTC) ends: at that moment. Null when
    /// the token is over, which the API still accepts for its clock skew: it opens no socket.
    /// </summary>
    public static DateTime? GetSocketEnd(DateTime validTo, DateTime utcNow) => validTo > utcNow ? validTo : null;

    /// <summary>
    /// Whether the sign-in of a valid token's user was refused - the user is gone, disabled or not covered by the plan -
    /// and not left undecided by a failure (the database is down).
    /// </summary>
    public static bool IsRefusal(Exception signInFailure) => signInFailure is InvalidCredentialException or SecurityException or BillingException;

    /// <summary>Whether a token with <paramref name="scopes"/> opens a socket.</summary>
    public static bool ScopesAllow(IEnumerable<string> scopes) => scopes.Any(OAuthScopes.Contains);
}
