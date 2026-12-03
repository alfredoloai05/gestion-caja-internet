using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Caja;

public sealed class Privacy : IAccountSecurity
{
    private readonly byte[] dataKey;
    private readonly byte[] indexKey;
    internal SymmetricSecurityKey SigningKey { get; }
    internal SymmetricSecurityKey WrappingKey { get; }
    private readonly PasswordHasher<string> hasher = new();
    private readonly string dummyHash;

    public Privacy(IConfiguration configuration)
    {
        var configured = configuration["Security:MasterKey"]
            ?? throw new InvalidOperationException("Configura Security__MasterKey con 32 bytes en Base64.");
        var root = Convert.FromBase64String(configured);
        if (root.Length != 32) throw new InvalidOperationException("Security__MasterKey debe contener 32 bytes.");
        byte[] Derive(string purpose) => HMACSHA256.HashData(root, Encoding.UTF8.GetBytes("caja/v1/" + purpose));
        dataKey = Derive("data");
        indexKey = Derive("blind-index");
        SigningKey = new SymmetricSecurityKey(Derive("signature"));
        WrappingKey = new SymmetricSecurityKey(Derive("key-wrap"));
        CryptographicOperations.ZeroMemory(root);
        dummyHash = HashPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
    }

    public string Encrypt(string value)
    {
        byte[] input = Encoding.UTF8.GetBytes(value);
        byte[] result = new byte[12 + 16 + input.Length];
        RandomNumberGenerator.Fill(result.AsSpan(0, 12));
        using var aes = new AesGcm(dataKey, 16);
        aes.Encrypt(result.AsSpan(0, 12), input, result.AsSpan(28), result.AsSpan(12, 16));
        return Convert.ToBase64String(result);
    }

    public string Decrypt(string value)
    {
        var data = Convert.FromBase64String(value);
        var clear = new byte[data.Length - 28];
        using var aes = new AesGcm(dataKey, 16);
        aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), clear);
        return Encoding.UTF8.GetString(clear);
    }

    public string BlindIndex(string value) =>
        Convert.ToHexString(HMACSHA256.HashData(indexKey, Encoding.UTF8.GetBytes(value.Trim().ToUpperInvariant())));

    internal string HashPassword(string password) => Encrypt(hasher.HashPassword("", password));
    bool IAccountSecurity.MatchesPassword(string? encryptedHash, string password) =>
        hasher.VerifyHashedPassword("", Decrypt(encryptedHash ?? dummyHash), password) != PasswordVerificationResult.Failed;

    string IAccountSecurity.HashPassword(string password) => HashPassword(password);

    string IAccountSecurity.Issue(int userId, string role, Guid session, DateTime expires) =>
        Issue(userId, role, session, expires);

    internal const string Issuer = "caja-internet";
    internal const string Audience = "caja-web";
    internal string Issue(int userId, string role, Guid session, DateTime expiresAt)
    {
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Expires = expiresAt,
            Claims = new Dictionary<string, object> { ["sub"] = userId.ToString(), ["role"] = role, ["sid"] = session.ToString() },
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
            EncryptingCredentials = new EncryptingCredentials(WrappingKey, SecurityAlgorithms.Aes256KW, SecurityAlgorithms.Aes256CbcHmacSha512)
        });
    }
}
