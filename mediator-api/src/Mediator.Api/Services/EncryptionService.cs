using System.Security.Cryptography;
using System.Text;

namespace Mediator.Api.Services;

public class EncryptionService : IEncryptionService
{
    private readonly byte[] _key;

    public EncryptionService(IConfiguration config)
    {
        _key = Convert.FromBase64String(config["Encryption:Key"]
            ?? throw new InvalidOperationException("Encryption:Key is not configured."));
        if (_key.Length is not 16 and not 24 and not 32)
            throw new InvalidOperationException("Encryption:Key must decode to 16, 24, or 32 bytes.");
    }

    public string Encrypt(string plaintext)
    {
        using var aes = Aes.Create();
        aes.Key = _key;
        aes.GenerateIV();
        using var enc = aes.CreateEncryptor();
        var plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
        var cipher = enc.TransformFinalBlock(plaintextBytes, 0, plaintextBytes.Length);
        var result = new byte[16 + cipher.Length];
        aes.IV.CopyTo(result, 0);
        cipher.CopyTo(result, 16);
        return Convert.ToBase64String(result);
    }

    public string Decrypt(string ciphertext)
    {
        var data = Convert.FromBase64String(ciphertext);
        using var aes = Aes.Create();
        aes.Key = _key;
        aes.IV = data[..16];
        using var dec = aes.CreateDecryptor();
        return Encoding.UTF8.GetString(dec.TransformFinalBlock(data, 16, data.Length - 16));
    }
}
