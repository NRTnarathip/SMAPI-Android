using System.Threading.Channels;

namespace StardewModdingAPI.Android.Input;

/// <summary>Queues console commands typed through the Android keyboard UI.</summary>
public static class ConsoleCommandQueue
{
    /// <summary>Pending console lines. Keeps only the newest line and blocks readers with zero CPU while empty.</summary>
    private static readonly Channel<string> queue = Channel.CreateBounded<string>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest }
    );

    /// <summary>Queue a console command line.</summary>
    /// <param name="line">The line to queue.</param>
    public static void Enqueue(string line)
    {
        queue.Writer.TryWrite(line ?? "");
    }

    /// <summary>Block until a console command line is available.</summary>
    public static string TakeNext()
    {
        return queue.Reader.ReadAsync().AsTask().GetAwaiter().GetResult();
    }
}
