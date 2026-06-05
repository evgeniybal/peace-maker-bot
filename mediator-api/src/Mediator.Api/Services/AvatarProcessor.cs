using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace Mediator.Api.Services;

/// <summary>
/// Validates and normalizes profile photos: whitelist content type, 2 MB cap,
/// center-crop to a 256×256 webp. Re-encoding also strips EXIF (geolocation).
/// Throws InvalidOperationException with a wire-ready error code.
/// </summary>
public static class AvatarProcessor
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int Size = 256;
    private static readonly HashSet<string> AllowedTypes =
        ["image/jpeg", "image/png", "image/webp"];

    public static async Task<byte[]> ProcessAsync(
        Stream input, string contentType, long length)
    {
        if (!AllowedTypes.Contains(contentType))
            throw new InvalidOperationException("avatar_bad_type");
        if (length > MaxBytes)
            throw new InvalidOperationException("avatar_too_large");

        Image image;
        try
        {
            image = await Image.LoadAsync(input);
        }
        catch (ImageFormatException)
        {
            throw new InvalidOperationException("avatar_bad_type");
        }

        using (image)
        {
            image.Mutate(x => x.Resize(new ResizeOptions
            {
                Size = new SixLabors.ImageSharp.Size(Size, Size),
                Mode = ResizeMode.Crop,
            }));
            using var ms = new MemoryStream();
            await image.SaveAsWebpAsync(ms);
            return ms.ToArray();
        }
    }
}
