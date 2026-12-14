using Microsoft.Xna.Framework;
using StardewModdingAPI.Enums;
using StardewModdingAPI.Framework;
using StardewValley;

namespace StardewModdingAPI.Android.Loading;

/// <summary>Runs the save loader one step per frame and reports load-stage changes.</summary>
internal static class SaveLoadCoordinator
{
    private static Monitor Monitor = null!;

    /// <summary>Whether the loaded save has been parsed.</summary>
    public static bool SaveParsed => Context.LoadStage is LoadStage.SaveParsed;

    /// <summary>Start stepping the save loader on each game update.</summary>
    internal static void Begin()
    {
        Monitor = (Monitor)SCore.Instance.SMAPIMonitor;
        Monitor.Log("Game loader with AndroidSaveLoader currentLoader.MoveNext()", Monitor.ContextLogLevel);
        Threading.GameUpdateDispatcher.Subscribe(Step);
    }

    /// <summary>Advance the save loader by one step.</summary>
    /// <param name="gameTime">The current game timing state.</param>
    /// <returns>Whether the save loader still needs more frames.</returns>
    private static bool Step(GameTime gameTime)
    {
        Game1.game1.UpdateTitleScreenDuringLoadingMode();
        var core = SCore.Instance;

        int? step = Game1.currentLoader?.Current;
        switch (step)
        {
            case 20 when (!SaveParsed && SaveGame.loaded != null):
                core.OnLoadStageChanged(LoadStage.SaveParsed);
                break;

            case 36:
                core.OnLoadStageChanged(LoadStage.SaveLoadedBasicInfo);
                break;

            case 50:
                core.OnLoadStageChanged(LoadStage.SaveLoadedLocations);
                break;

            default:
                if (Game1.gameMode == Game1.playingGameMode)
                    core.OnLoadStageChanged(LoadStage.Preloaded);
                break;
        }

        if (step is not null)
            return true;

        Monitor.Log("Game loader done.", Monitor.ContextLogLevel);
        Threading.GameUpdateDispatcher.Unsubscribe(Step);
        return false;
    }
}
