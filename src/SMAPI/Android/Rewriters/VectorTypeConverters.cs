using System.ComponentModel;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Design;

namespace StardewModdingAPI.Android.Rewriters;

/// <summary>Registers type converters for the vector types that Android's MonoGame build lacks.</summary>
internal static class VectorTypeConverters
{
    /// <summary>Register the converters on the vector types.</summary>
    public static void Register()
    {
        TypeDescriptor.AddAttributes(typeof(Vector2), [new TypeConverterAttribute(typeof(Vector2TypeConverter))]);
        TypeDescriptor.AddAttributes(typeof(Vector3), [new TypeConverterAttribute(typeof(Vector3TypeConverter))]);
        TypeDescriptor.AddAttributes(typeof(Vector4), [new TypeConverterAttribute(typeof(Vector4TypeConverter))]);
    }
}
