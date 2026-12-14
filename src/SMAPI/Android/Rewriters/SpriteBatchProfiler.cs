using System;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace StardewModdingAPI.Android.Rewriters;

/// <summary>Measures <c>SpriteBatcher.DrawBatch</c> time and keeps an optional faster implementation available.</summary>
[HarmonyPatch]
internal static class SpriteBatchProfiler
{
    private static readonly Stopwatch drawTimer = new();
    private static readonly Type SpriteBatcherType = AccessTools.TypeByName("Microsoft.Xna.Framework.Graphics.SpriteBatcher");
    private static readonly Type SpriteBatchItemType = AccessTools.TypeByName("Microsoft.Xna.Framework.Graphics.SpriteBatchItem");
    private static readonly MethodInfo FlushVertexArrayMethod = AccessTools.Method(SpriteBatcherType, "FlushVertexArray");

    private static FieldInfo batchItemCountField = null!;
    private static FieldInfo batchItemListField = null!;
    private static FieldInfo itemTextureField = null!;
    private static FieldInfo itemVertexTopLeftField = null!;
    private static FieldInfo itemVertexTopRightField = null!;
    private static FieldInfo itemVertexBottomLeftField = null!;
    private static FieldInfo itemVertexBottomRightField = null!;

    private static object? currentBatcher;
    private static GraphicsDevice? currentGraphicsDevice;

    /// <summary>Patch <c>SpriteBatcher.DrawBatch</c> for timing.</summary>
    public static void Register(Harmony harmony)
    {
        batchItemCountField = AccessTools.Field(SpriteBatcherType, "_batchItemCount");
        batchItemListField = AccessTools.Field(SpriteBatcherType, "_batchItemList");
        itemTextureField = AccessTools.Field(SpriteBatchItemType, "Texture");
        itemVertexTopLeftField = AccessTools.Field(SpriteBatchItemType, "vertexTL");
        itemVertexTopRightField = AccessTools.Field(SpriteBatchItemType, "vertexTR");
        itemVertexBottomLeftField = AccessTools.Field(SpriteBatchItemType, "vertexBL");
        itemVertexBottomRightField = AccessTools.Field(SpriteBatchItemType, "vertexBR");

        harmony.Patch(
            original: AccessTools.Method(SpriteBatcherType, "DrawBatch"),
            prefix: new HarmonyMethod(typeof(SpriteBatchProfiler), nameof(PrefixDrawBatch)),
            postfix: new HarmonyMethod(typeof(SpriteBatchProfiler), nameof(PostfixDrawBatch))
        );
    }

    private static int BatchItemCount
    {
        get => (int)batchItemCountField.GetValue(currentBatcher)!;
        set => batchItemCountField.SetValue(currentBatcher, value);
    }

    private static object[] BatchItemList
    {
        get => (object[])batchItemListField.GetValue(currentBatcher)!;
        set => batchItemListField.SetValue(currentBatcher, value);
    }

    private static unsafe void DrawBatchOptimized(SpriteSortMode sortMode, Effect? effect)
    {
        if (effect != null && effect.IsDisposed)
            throw new ObjectDisposedException("effect");

        if (BatchItemCount == 0)
            return;

        var batchItems = BatchItemList;
        if ((uint)(sortMode - 2) <= 2u)
            Array.Sort(batchItems, 0, BatchItemCount);

        int batchIndex = 0;
        int batchCount = BatchItemCount;
        currentGraphicsDevice ??= AccessTools.Field(SpriteBatcherType, "_device").GetValue(currentBatcher) as GraphicsDevice;

        while (batchCount > 0)
        {
            int startIndex = 0;
            int index = 0;
            Texture2D? texture = null;
            int batchesToProcess = Math.Min(batchCount, 5461);
            var vertexArray = (VertexPositionColorTexture[])AccessTools.Field(SpriteBatcherType, "_vertexArray").GetValue(currentBatcher)!;

            fixed (VertexPositionColorTexture* vertexArrayFixed = vertexArray)
            {
                var vertexArrayPointer = vertexArrayFixed;
                int processed = 0;
                while (processed < batchesToProcess)
                {
                    object item = batchItems[batchIndex];
                    var itemTexture = (Texture2D)itemTextureField.GetValue(item)!;
                    if (itemTexture != texture)
                    {
                        FlushVertexArray(startIndex, index, effect, texture);
                        texture = itemTexture;
                        startIndex = index = 0;
                        vertexArrayPointer = vertexArrayFixed;
                        currentGraphicsDevice!.Textures[0] = texture;
                    }

                    *vertexArrayPointer = (VertexPositionColorTexture)itemVertexTopLeftField.GetValue(item)!;
                    vertexArrayPointer[1] = (VertexPositionColorTexture)itemVertexTopRightField.GetValue(item)!;
                    vertexArrayPointer[2] = (VertexPositionColorTexture)itemVertexBottomLeftField.GetValue(item)!;
                    vertexArrayPointer[3] = (VertexPositionColorTexture)itemVertexBottomRightField.GetValue(item)!;
                    itemTextureField.SetValue(item, null);

                    processed++;
                    batchIndex++;
                    index += 4;
                    vertexArrayPointer += 4;
                }
            }

            FlushVertexArray(startIndex, index, effect, texture);
            batchCount -= batchesToProcess;
        }

        BatchItemCount = 0;
    }

    private static void FlushVertexArray(int start, int end, Effect? effect, Texture? texture)
    {
        FlushVertexArrayMethod.Invoke(currentBatcher, [start, end, effect, texture]);
    }

    private static bool PrefixDrawBatch(object __instance, SpriteSortMode sortMode, Effect? effect)
    {
        currentBatcher = __instance;
        drawTimer.Restart();

        // the optimized path is kept for future profiling; enable it explicitly if needed
        return true;
    }

    private static void PostfixDrawBatch(SpriteBatch __instance, SpriteSortMode sortMode, Effect? effect)
    {
        drawTimer.Stop();
        if (drawTimer.Elapsed.TotalMilliseconds >= 1)
            Console.WriteLine($"Warn!! Draw Batch: {drawTimer.Elapsed.TotalMilliseconds}ms");
    }
}
