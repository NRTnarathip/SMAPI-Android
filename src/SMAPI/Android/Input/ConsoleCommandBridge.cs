namespace StardewModdingAPI.Android.Input;

/// <summary>Entry point used by the mod-provided virtual keyboard to send console commands.</summary>
public static class ConsoleCommandBridge
{
    /// <summary>Queue a console command.</summary>
    /// <param name="command">The command text to run.</param>
    public static void Send(string command)
    {
        ConsoleCommandQueue.Enqueue(command);
    }
}
