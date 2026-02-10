using System.Security.Cryptography;

namespace Fabric.Imprimatur.Hashing;

public static class SecretHasher
{
    private const int SaltSize = 32;        // 256-bit salt
    private const int HashSize = 64;        // 512-bit hash
    private const int Iterations = 100_000; // OWASP minimum for PBKDF2-SHA256

    public static (string hash, string salt) HashSecret(string plaintextSecret)
    {
        var saltBytes = RandomNumberGenerator.GetBytes(SaltSize);
        var hashBytes = Rfc2898DeriveBytes.Pbkdf2(
            plaintextSecret,
            saltBytes,
            Iterations,
            HashAlgorithmName.SHA256,
            HashSize);

        return (
            Convert.ToBase64String(hashBytes),
            Convert.ToBase64String(saltBytes));
    }

    public static bool VerifySecret(string plaintextSecret, string storedHash, string storedSalt)
    {
        var saltBytes = Convert.FromBase64String(storedSalt);
        var hashBytes = Rfc2898DeriveBytes.Pbkdf2(
            plaintextSecret,
            saltBytes,
            Iterations,
            HashAlgorithmName.SHA256,
            HashSize);

        return CryptographicOperations.FixedTimeEquals(
            hashBytes,
            Convert.FromBase64String(storedHash));
    }
}
