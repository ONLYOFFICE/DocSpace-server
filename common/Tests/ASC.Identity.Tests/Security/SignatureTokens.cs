using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

using ASC.Security.Cryptography;

using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace ASC.Identity.Tests.Security;

/// <summary>Signatures built the way the portal API builds them (<c>IdentityClient.GenerateJwtTokenAsync</c>).</summary>
internal static class SignatureTokens
{
    public const string MachineKey = "identity-tests-machine-key";
    /// <summary>Differs in its last four bytes: MachinePseudoKeys derives the signing key from those alone.</summary>
    public const string OtherMachineKey = "identity-tests-machine-key-2";

    public const string TenantUrl = "https://portal.example";

    public static readonly Guid UserId = Guid.Parse("66faa6e4-f133-11ea-b126-00ffeec8b4ef");

    public static MachinePseudoKeys Keys(string machineKey = MachineKey)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["core:machinekey"] = machineKey })
            .Build();

        return new MachinePseudoKeys(configuration);
    }

    public static Dictionary<string, string> Claims(bool isAdmin = false, bool isGuest = false, bool isPublic = true, Guid? userId = null, int tenantId = 7)
    {
        return new Dictionary<string, string>
        {
            ["sub"] = (userId ?? UserId).ToString(),
            ["user_id"] = (userId ?? UserId).ToString(),
            ["user_name"] = "Test User",
            ["user_email"] = "user@example.com",
            ["tenant_id"] = tenantId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["tenant_url"] = TenantUrl,
            ["is_admin"] = isAdmin.ToString().ToLower(),
            ["is_guest"] = isGuest.ToString().ToLower(),
            ["is_public"] = isPublic.ToString().ToLower()
        };
    }

    public static string Create(
        Dictionary<string, string>? claims = null,
        DateTime? expires = null,
        string machineKey = MachineKey,
        string algorithm = SecurityAlgorithms.HmacSha256,
        bool withExpiry = true)
    {
        var key = new SymmetricSecurityKey(Keys(machineKey).GetMachineConstant(256));

        var token = new JwtSecurityToken(
            issuer: TenantUrl,
            audience: TenantUrl,
            claims: (claims ?? Claims()).Select(c => new Claim(c.Key, c.Value)),
            expires: withExpiry ? expires ?? DateTime.UtcNow.AddMinutes(5) : null,
            signingCredentials: new SigningCredentials(key, algorithm));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// <summary>The same header and payload with no signature and <c>alg</c> "none".</summary>
    public static string Unsigned()
    {
        var token = new JwtSecurityToken(
            issuer: TenantUrl,
            audience: TenantUrl,
            claims: Claims(isAdmin: true).Select(c => new Claim(c.Key, c.Value)),
            expires: DateTime.UtcNow.AddMinutes(5));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
