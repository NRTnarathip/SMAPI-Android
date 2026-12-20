#if SMAPI_FOR_ANDROID
using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Events;
using StardewModdingAPI.Framework.Reflection;
using StardewModdingAPI.Android.Loading;
using StardewValley;
using StardewValley.Mods;

namespace StardewModdingAPI.Framework;

// Android-only SCore members kept in a partial file so upstream SCore.cs merges stay clean.
internal partial class SCore
{
    /// <summary>Simplifies access to private game code.</summary>
    public Reflector GetReflector => this.Reflection;

    /// <summary>Get the mod registry for the Android mod loader.</summary>
    public ModRegistry GetModRegistry() => this.ModRegistry;

    /// <summary>Get SMAPI's own monitor for the Android UI.</summary>
    public IMonitor SMAPIMonitor => this.LogManager.Monitor;

    /// <summary>Raised when the game finishes a render step in the draw loop.</summary>
    public delegate void OnRenderedStepDelegate(RenderSteps step, SpriteBatch spriteBatch, RenderTarget2D? renderTarget);

    /// <summary>Raised when the game finishes a render step in the draw loop.</summary>
    public static event OnRenderedStepDelegate? OnRenderedStepEvent;

    /// <summary>Raise the <see cref="OnRenderedStepEvent"/> event.</summary>
    internal static void RaiseRenderedStep(RenderSteps step, SpriteBatch spriteBatch, RenderTarget2D? renderTarget)
    {
        SCore.OnRenderedStepEvent?.Invoke(step, spriteBatch, renderTarget);
    }

    /// <summary>Wait for the Android mod loader to finish loading mods before running the game update loop.</summary>
    private void OnGameUpdateForModLoader(GameTime gameTime, Action runGameUpdate)
    {
        try
        {
            switch (ModLoadCoordinator.State)
            {
                case ModLoadCoordinator.ModLoadState.Starting:
                    ModLoadCoordinator.RunPendingModEntries();
                    break;

                case ModLoadCoordinator.ModLoadState.AwaitingConfirmation:
                    Console.WriteLine("AndroidModLoader set status to LoadedConfirm");
                    ModLoadCoordinator.State = ModLoadCoordinator.ModLoadState.Confirmed;
                    SGameRunner.Instance.OnGameUpdating = this.OnGameUpdateForContentLoaderAndroid;
                    break;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
        }
    }

    /// <summary>Wait for the Android content loader to finish before running the normal game update loop.</summary>
    private void OnGameUpdateForContentLoaderAndroid(GameTime gameTime, Action runGameUpdate)
    {
        try
        {
            switch (ContentLoadCoordinator.State)
            {
                case ContentLoadCoordinator.ContentLoadState.None:
                case ContentLoadCoordinator.ContentLoadState.Loading:
                    ContentLoadCoordinator.Advance();
                    break;

                case ContentLoadCoordinator.ContentLoadState.Loaded:
                    Console.WriteLine("AndroidContentLoader set status to Loaded");
                    break;
            }

            if (Game1.activeClickableMenu != null)
            {
                // keep the log overlay up until the title menu is actually ready: mods like
                // Content Patcher parse their content packs on the first update tick, which can
                // freeze the game thread on the title menu's white intro frame (VersionOverlay
                // hides the overlay once the title buttons are available)
                SGameRunner.Instance.OnGameUpdating = this.OnGameUpdating;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
        }
    }
}
#endif
