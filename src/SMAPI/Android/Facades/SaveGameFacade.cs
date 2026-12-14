using System.IO;
using System.Xml.Serialization;
using StardewModdingAPI.Framework.ModLoading.Rewriters;
using StardewValley;
using StardewValley.SaveSerialization;

namespace StardewModdingAPI.Android.Facades;

/// <summary>Compatibility facade for <see cref="SaveGame"/>; only used by SMAPI's assembly rewriting.</summary>
public class SaveGameFacade : SaveGame, IRewriteFacade
{
    public static void ensureFolderStructureExists()
    {
        string folderName = FilterFileName(Game1.GetSaveGameName()) + "_" + Game1.uniqueIDForThisGame;
        Directory.CreateDirectory(Path.Combine(StardewValley.Program.GetSavesFolder(), folderName));
    }

    // Android uses the generated XmlSerializer instead of runtime serialization,
    // so the setters are intentionally no-ops.
    public static XmlSerializer serializer
    {
        get => SaveSerializer.GetSerializer(typeof(SaveGame));
        set { }
    }

    public static XmlSerializer farmerSerializer
    {
        get => SaveSerializer.GetSerializer(typeof(Farmer));
        set { }
    }
}
