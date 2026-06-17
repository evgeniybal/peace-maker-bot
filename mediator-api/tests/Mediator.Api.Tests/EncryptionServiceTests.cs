using Mediator.Api.Services;
using Microsoft.Extensions.Configuration;

namespace Mediator.Api.Tests;

public class EncryptionServiceTests
{
    private static IEncryptionService CreateSut() =>
        new EncryptionService(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Encryption:Key"] = Convert.ToBase64String(new byte[32])
            }).Build());

    [Fact]
    public void Encrypt_ThenDecrypt_ReturnsOriginal()
    {
        var sut = CreateSut();
        var plaintext = "Я чувствую себя непонятым";
        Assert.Equal(plaintext, sut.Decrypt(sut.Encrypt(plaintext)));
    }

    [Fact]
    public void Encrypt_SamePlaintext_ProducesDifferentCiphertexts()
    {
        var sut = CreateSut();
        Assert.NotEqual(sut.Encrypt("test"), sut.Encrypt("test"));
    }
}
