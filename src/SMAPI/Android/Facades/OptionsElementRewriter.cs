using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Microsoft.Xna.Framework.Graphics;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.Facades;

/// <summary>Dispatches <see cref="OptionsElement.draw"/> calls that include a context argument.</summary>
public static class OptionsElementRewriter
{
    private static readonly Type OptionsElementType = typeof(OptionsElement);
    private static readonly Dictionary<string, MethodInfo?> DrawMethods = new();
    private static readonly Type[] DrawParameters = [typeof(SpriteBatch), typeof(int), typeof(int), typeof(IClickableMenu)];
    private static readonly ThreadLocal<int> drawDepth = new(() => 0);

    /// <summary>Draw an options element, passing the context to overrides that accept it.</summary>
    public static void draw(this OptionsElement element, SpriteBatch b, int slotX, int slotY, IClickableMenu? context = null)
    {
        var type = element.GetType();
        if (type.FullName == OptionsElementType.FullName)
        {
            element.draw(b, slotX, slotY);
            return;
        }

        if (!DrawMethods.TryGetValue(type.FullName!, out var drawMethod))
        {
            drawMethod = type.GetMethod("draw", BindingFlags.Public | BindingFlags.Instance, null, DrawParameters, null);
            DrawMethods.Add(type.FullName!, drawMethod);
        }

        if (drawMethod == null)
            return;

        // guard against an override that calls back into this method
        if (drawDepth.Value == 0)
        {
            drawDepth.Value++;
            try
            {
                drawMethod.Invoke(element, [b, slotX, slotY, context]);
                return;
            }
            finally
            {
                drawDepth.Value--;
            }
        }

        element.draw(b, slotX, slotY);
    }
}
