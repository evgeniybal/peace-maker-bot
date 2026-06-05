using Mediator.Api.Services;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Mediator.Api.Tests;

public class AvatarProcessorTests
{
    private static MemoryStream Png(int w, int h)
    {
        using var img = new Image<Rgba32>(w, h);
        var ms = new MemoryStream();
        img.SaveAsPng(ms);
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public async Task Process_ResizesToSquareWebp()
    {
        using var input = Png(800, 600);
        var result = await AvatarProcessor.ProcessAsync(input, "image/png", input.Length);
        // RIFF....WEBP container magic
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(result, 0, 4));
        Assert.Equal("WEBP", System.Text.Encoding.ASCII.GetString(result, 8, 4));
        using var output = Image.Load(result);
        Assert.Equal(256, output.Width);
        Assert.Equal(256, output.Height);
    }

    [Fact]
    public async Task Process_RejectsDisallowedContentType()
    {
        using var input = Png(100, 100);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AvatarProcessor.ProcessAsync(input, "image/gif", input.Length));
        Assert.Equal("avatar_bad_type", ex.Message);
    }

    [Fact]
    public async Task Process_RejectsOversize()
    {
        using var input = Png(100, 100);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AvatarProcessor.ProcessAsync(input, "image/png", AvatarProcessor.MaxBytes + 1));
        Assert.Equal("avatar_too_large", ex.Message);
    }

    [Fact]
    public async Task Process_RejectsHugeDimensions()
    {
        // 8200×1 is tiny on disk but exceeds the decode-dimension cap —
        // guards against decompression bombs (huge WxH in a small file).
        using var input = Png(AvatarProcessor.MaxDimension + 8, 1);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AvatarProcessor.ProcessAsync(input, "image/png", input.Length));
        Assert.Equal("avatar_too_large", ex.Message);
    }

    [Fact]
    public async Task Process_RejectsGarbageBytes()
    {
        using var input = new MemoryStream("это не картинка"u8.ToArray());
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AvatarProcessor.ProcessAsync(input, "image/png", input.Length));
        Assert.Equal("avatar_bad_type", ex.Message);
    }
}
