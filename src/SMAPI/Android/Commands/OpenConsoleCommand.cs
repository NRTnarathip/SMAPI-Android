#if SMAPI_FOR_ANDROID
using StardewModdingAPI.Android.UI;
using StardewModdingAPI.Framework.Commands;

namespace StardewModdingAPI.Android.Commands;

/// <summary>Android-only console command to open the SMAPI log overlay viewer.</summary>
internal sealed class OpenConsoleCommand : IInternalCommand
{
    /// <inheritdoc />
    public string Name { get; } = "openconsole";

    /// <inheritdoc />
    public string Description { get; } =
        """
        Opens the SMAPI log overlay (same as the title-screen log button).

        Usage: openconsole
        Use the close button (top right) to close it.
        """;

    /// <inheritdoc />
    public void HandleCommand(string[] args, IMonitor monitor)
    {
        LoadingOverlay.OpenLogViewer();
        monitor.Log("openconsole: opened the SMAPI log viewer.", LogLevel.Info);
    }
}
#endif
