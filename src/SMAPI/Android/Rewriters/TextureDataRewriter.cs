using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mono.Cecil;
using Mono.Cecil.Cil;
using StardewModdingAPI.Framework;

namespace StardewModdingAPI.Android.Rewriters;

/// <summary>Fixes <see cref="Texture2D"/> data access for surfaces whose actual size differs from the requested size.</summary>
[HarmonyPatch]
public static class TextureDataRewriter
{
    private static readonly PropertyInfo TexelWidthProperty = AccessTools.Property(typeof(Texture2D), "TexelWidth");
    private static readonly PropertyInfo TexelHeightProperty = AccessTools.Property(typeof(Texture2D), "TexelHeight");
    private static readonly PropertyInfo ActualWidthProperty = AccessTools.Property(typeof(Texture2D), "ActualWidth");
    private static readonly PropertyInfo ActualHeightProperty = AccessTools.Property(typeof(Texture2D), "ActualHeight");
    private static readonly FieldInfo WidthField = AccessTools.Field(typeof(Texture2D), "width");
    private static readonly FieldInfo HeightField = AccessTools.Field(typeof(Texture2D), "height");

    /// <summary>The replacement for <c>Texture2D.GetData</c> calls in mod assemblies.</summary>
    public static readonly MethodInfo GetDataCroppedMethod = AccessTools.Method(typeof(TextureDataRewriter), nameof(GetDataCropped));

    /// <summary>Rewrite <c>GetData</c> calls to <see cref="GetDataCropped"/>.</summary>
    public static bool RewriteGetData(TypeRewriteCallback callback, MethodReference method, ModuleDefinition module, ILProcessor il, Instruction instruction)
    {
        if (method.FullName != "System.Void Microsoft.Xna.Framework.Graphics.Texture2D::GetData<Microsoft.Xna.Framework.Color>(!!0[])")
            return false;

        instruction.Operand = module.ImportReference(GetDataCroppedMethod);
        return true;
    }

    /// <summary>Read texture data, cropping to the texture's logical size.</summary>
    public static void GetDataCropped(this Texture2D texture, Color[] data)
    {
        try
        {
            if (texture.ActualWidth == texture.Width && texture.ActualHeight == texture.Height)
            {
                texture.GetData(data);
                return;
            }

            var sourcePixels = new Color[texture.ActualWidth * texture.ActualHeight];
            texture.GetData(sourcePixels);

            Crop(sourcePixels, data,
                texture.ActualWidth, texture.ActualHeight,
                texture.Width, texture.Height);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
        }
    }

    /// <summary>Copy a source pixel rectangle into a smaller destination buffer.</summary>
    private static void Crop(
        Color[] sourcePixels, Color[] destinationPixels,
        int sourceWidth, int sourceHeight,
        int destinationWidth, int destinationHeight)
    {
        // small textures are faster with a plain loop
        if (destinationWidth <= 32 && destinationHeight <= 32)
        {
            for (int y = 0; y < destinationHeight; y++)
            {
                for (int x = 0; x < destinationWidth; x++)
                    destinationPixels[y * destinationWidth + x] = sourcePixels[y * sourceWidth + x];
            }

            return;
        }

        if (destinationHeight > destinationWidth)
        {
            Parallel.For(0, destinationHeight, y =>
            {
                Array.Copy(sourcePixels, y * sourceWidth, destinationPixels, y * destinationWidth, destinationWidth);
            });
        }
        else if (destinationHeight < destinationWidth)
        {
            Parallel.For(0, destinationWidth, x =>
            {
                Array.Copy(sourcePixels, x * sourceHeight, destinationPixels, x * destinationHeight, destinationHeight);
            });
        }
        else
        {
            Array.Copy(sourcePixels, destinationPixels, destinationPixels.Length);
        }
    }

    /// <summary>Copy from another texture while preserving the source's actual size.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Texture2D), nameof(Texture2D.CopyFromTexture))]
    private static bool PrefixCopyFromTexture(Texture2D __instance, Texture2D other)
    {
        var sourcePixels = new Color[other.ActualWidth * other.ActualHeight];
        other.GetData(sourcePixels);

        WidthField.SetValue(__instance, other.Width);
        HeightField.SetValue(__instance, other.Height);

        ActualWidthProperty.SetValue(__instance, other.ActualWidth);
        ActualHeightProperty.SetValue(__instance, other.ActualHeight);

        TexelWidthProperty.SetValue(__instance, (float)TexelWidthProperty.GetValue(other)!);
        TexelHeightProperty.SetValue(__instance, (float)TexelHeightProperty.GetValue(other)!);

        __instance.SetData(sourcePixels);
        return false;
    }

    /// <summary>Return color data sized to the texture's actual dimensions.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Texture2D), "GetColorData")]
    private static bool PrefixGetColorData(ref Color[] __result, Texture2D __instance)
    {
        if (__instance.Format != SurfaceFormat.Color)
            return true;

        var pixels = new Color[__instance.ActualWidth * __instance.ActualHeight];
        __instance.GetData(pixels);
        __result = pixels;
        return false;
    }
}
