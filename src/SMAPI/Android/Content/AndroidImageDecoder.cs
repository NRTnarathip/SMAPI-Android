#if SMAPI_FOR_ANDROID
using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SkiaSharp;
using StardewModdingAPI.Framework.Content;

namespace StardewModdingAPI.Android.Content;

/// <summary>Fast PNG decoding for Android: decode directly to premultiplied RGBA8888 and copy once into XNA <see cref="Color"/> pixels.</summary>
internal static class AndroidImageDecoder
{
    /*********
    ** Fields
    *********/
    /// <summary>The stream buffer size used when reading mod image files (reduces FUSE read syscalls on Android).</summary>
    private const int StreamBufferSize = 64 * 1024;


    /*********
    ** Public methods
    *********/
    /// <summary>Load an unpacked image file into raw pixel data.</summary>
    /// <param name="file">The image file to load.</param>
    /// <param name="forRawData">Whether the data is being loaded for a mod-visible <see cref="IRawTextureData"/> (true) or a <see cref="Texture2D"/> (false).</param>
    public static RawTextureData LoadRawImageData(FileInfo file, bool forRawData)
    {
        RawTextureData cached = RawImageCache.GetOrDecode(file, () => Decode(file));

        // mod-visible raw data can be mutated by mods, so don't hand out the cached array
        return forRawData
            ? new RawTextureData(cached.Width, cached.Height, (Microsoft.Xna.Framework.Color[])cached.Data.Clone())
            : cached;
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Decode an image file from disk.</summary>
    /// <param name="file">The image file to decode.</param>
    private static RawTextureData Decode(FileInfo file)
    {
        using FileStream stream = new(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, StreamBufferSize);
        using SKCodec? codec = SKCodec.Create(stream);
        if (codec is null)
            throw new InvalidDataException($"Failed to load {file.FullName}. This doesn't seem to be a valid PNG image.");

        int width = codec.Info.Width;
        int height = codec.Info.Height;
        if (width <= 0 || height <= 0)
            throw new InvalidDataException($"Failed to load {file.FullName}. This doesn't seem to be a valid PNG image.");

        // XNA Color is packed as A<<24 | B<<16 | G<<8 | R (bytes R,G,B,A on little-endian), so premultiplied
        // RGBA8888 pixel data can be copied directly with no per-pixel conversion.
        SKImageInfo targetInfo = new(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using SKBitmap bitmap = new(targetInfo);
        SKCodecResult result = codec.GetPixels(targetInfo, bitmap.GetPixels());
        if (result != SKCodecResult.Success)
            return LoadLegacy(file); // fall back for unusual PNGs / partial files

        var pixels = GC.AllocateUninitializedArray<Color>(width * height);
        CopyPixels(bitmap, pixels);
        return new RawTextureData(width, height, pixels);
    }

    /// <summary>Copy decoded RGBA8888 premultiplied rows from a bitmap into the target pixel array.</summary>
    private static unsafe void CopyPixels(SKBitmap bitmap, Color[] pixels)
    {
        int width = bitmap.Width;
        int height = bitmap.Height;
        int rowBytes = bitmap.RowBytes;
        int rowSize = width * sizeof(Color);
        byte* src = (byte*)bitmap.GetPixels().ToPointer();

        fixed (Color* dstStart = pixels)
        {
            byte* dst = (byte*)dstStart;
            if (rowBytes == rowSize)
            {
                long totalBytes = (long)rowBytes * height;
                Buffer.MemoryCopy(src, dst, totalBytes, totalBytes);
                return;
            }

            for (int y = 0; y < height; y++)
            {
                Buffer.MemoryCopy(src, dst, rowSize, rowSize);
                src += rowBytes;
                dst += rowSize;
            }
        }
    }

    /// <summary>Fallback to the original Skia decode path if the fast path can't decode the file.</summary>
    private static RawTextureData LoadLegacy(FileInfo file)
    {
        using FileStream stream = File.OpenRead(file.FullName);
        using SKBitmap? bitmap = SKBitmap.Decode(stream);
        if (bitmap is null)
            throw new InvalidDataException($"Failed to load {file.FullName}. This doesn't seem to be a valid PNG image.");

        SKPMColor[] rawPixels = SKPMColor.PreMultiply(bitmap.Pixels);
        var pixels = GC.AllocateUninitializedArray<Color>(rawPixels.Length);
        for (int i = 0; i < pixels.Length; i++)
        {
            SKPMColor pixel = rawPixels[i];
            pixels[i] = pixel.Alpha == 0
                ? Color.Transparent
                : new Color(r: pixel.Red, g: pixel.Green, b: pixel.Blue, alpha: pixel.Alpha);
        }

        return new RawTextureData(bitmap.Width, bitmap.Height, pixels);
    }
}
#endif
