using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace Mediator.Api.Services;

/// <summary>
/// Validates and normalizes profile photos: whitelist content type, 2 MB cap,
/// decode-dimension cap (decompression-bomb guard: a tiny file can declare a
/// huge canvas), center-crop to a 256×256 webp. Re-encoding also strips EXIF
/// (geolocation). Throws InvalidOperationException with a wire-ready error code.
/// </summary>
public static class AvatarProcessor
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int MaxDimension = 8192;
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

        // Buffer once: Identify consumes the stream, and IFormFile streams
        // aren't reliably seekable. ≤2 MB by the check above.
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer);

        ImageInfo info;
        try
        {
            buffer.Position = 0;
            info = await Image.IdentifyAsync(buffer);
        }
        catch (ImageFormatException)
        {
            throw new InvalidOperationException("avatar_bad_type");
        }

        // Reject before the full decode allocates width×height×4 bytes.
        if (info.Width > MaxDimension || info.Height > MaxDimension)
            throw new InvalidOperationException("avatar_too_large");

        buffer.Position = 0;
        Image image;
        try
        {
            image = await Image.LoadAsync(buffer);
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
