#if SMAPI_FOR_ANDROID
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using StardewModdingAPI.Framework.Content;

namespace StardewModdingAPI.Android.Content;

/// <summary>A size-bounded, idle-expiring cache of decoded raw image data shared across content managers.</summary>
/// <remarks>SMAPI's content managers keep separate asset caches, so the same mod image is decoded once per manager.
/// This cache shares only the immutable decoded pixel array; each content manager still creates its own Texture2D.</remarks>
internal static class RawImageCache
{
    /*********
    ** Fields
    *********/
    /// <summary>The maximum total size of cached pixel data.</summary>
    private const long MaxBytes = 64L * 1024 * 1024;

    /// <summary>How long an unused entry is kept before it's dropped.</summary>
    private const long EntryTtlMilliseconds = 45_000;

    /// <summary>How often the cleanup timer checks for expired entries.</summary>
    private const int CleanupIntervalMilliseconds = 15_000;

    /// <summary>Guards all cache state.</summary>
    private static readonly object Lock = new();

    /// <summary>The cached entries indexed by source file identity.</summary>
    private static readonly Dictionary<CacheKey, LinkedListNode<Entry>> Entries = new();

    /// <summary>The entries ordered by last use (first = most recently used, last = least recently used).</summary>
    private static readonly LinkedList<Entry> Lru = new();

    /// <summary>The total size of all cached pixel arrays in bytes.</summary>
    private static long TotalBytes;

    /// <summary>The timer which cleans up expired entries, or <c>null</c> when the cache is empty.</summary>
    private static Timer? CleanupTimer;


    /*********
    ** Public methods
    *********/
    /// <summary>Get the decoded image from the cache, or decode and cache it if missing.</summary>
    /// <param name="file">The image file to load.</param>
    /// <param name="load">Decodes the file when the cache misses.</param>
    public static RawTextureData GetOrDecode(FileInfo file, Func<RawTextureData> load)
    {
        file.Refresh();
        var key = new CacheKey(Path: file.FullName, Length: file.Length, LastWriteTicks: file.LastWriteTimeUtc.Ticks);

        lock (RawImageCache.Lock)
        {
            if (RawImageCache.Entries.TryGetValue(key, out LinkedListNode<Entry>? cached))
            {
                RawImageCache.Touch(cached);
                return cached.Value.Value;
            }
        }

        RawTextureData decoded = load();
        long bytes = (long)decoded.Width * decoded.Height * sizeof(int); // sizeof(Microsoft.Xna.Framework.Color) == 4
        if (bytes <= MaxBytes)
        {
            lock (RawImageCache.Lock)
            {
                if (RawImageCache.Entries.TryGetValue(key, out LinkedListNode<Entry>? existing))
                {
                    // another thread decoded the same file first
                    RawImageCache.Touch(existing);
                    return existing.Value.Value;
                }

                LinkedListNode<Entry> node = new(new Entry(key, decoded, bytes));
                RawImageCache.Entries[key] = node;
                RawImageCache.Lru.AddFirst(node);
                RawImageCache.TotalBytes += bytes;
                RawImageCache.EvictOverBudget();
                RawImageCache.EnsureCleanupTimer();
            }
        }

        return decoded;
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Mark an entry as recently used and move it to the front of the LRU list.</summary>
    private static void Touch(LinkedListNode<Entry> node)
    {
        node.Value.LastUseTick = Environment.TickCount64;
        RawImageCache.Lru.Remove(node);
        RawImageCache.Lru.AddFirst(node);
    }

    /// <summary>Evict least recently used entries until the cache fits its size budget.</summary>
    private static void EvictOverBudget()
    {
        while (RawImageCache.TotalBytes > MaxBytes && RawImageCache.Lru.Last is { } tail)
            RawImageCache.RemoveNode(tail);
    }

    /// <summary>Drop entries which haven't been used for the configured time-to-live.</summary>
    private static void CleanupExpired()
    {
        long now = Environment.TickCount64;
        lock (RawImageCache.Lock)
        {
            while (RawImageCache.Lru.Last is { } tail && now - tail.Value.LastUseTick > EntryTtlMilliseconds)
                RawImageCache.RemoveNode(tail);

            if (RawImageCache.Lru.Count == 0)
            {
                RawImageCache.CleanupTimer?.Dispose();
                RawImageCache.CleanupTimer = null;
            }
        }
    }

    /// <summary>Remove a node from all cache structures.</summary>
    private static void RemoveNode(LinkedListNode<Entry> node)
    {
        RawImageCache.Lru.Remove(node);
        RawImageCache.Entries.Remove(node.Value.Key);
        RawImageCache.TotalBytes -= node.Value.Bytes;
    }

    /// <summary>Start the cleanup timer if it isn't running.</summary>
    private static void EnsureCleanupTimer()
    {
        if (RawImageCache.CleanupTimer is not null)
            return;

        RawImageCache.CleanupTimer = new Timer(_ => RawImageCache.CleanupExpired(), null, CleanupIntervalMilliseconds, CleanupIntervalMilliseconds);
    }


    /*********
    ** Nested types
    *********/
    /// <summary>Identifies a specific version of an image file.</summary>
    private readonly record struct CacheKey(string Path, long Length, long LastWriteTicks);

    /// <summary>A cached decoded image.</summary>
    private sealed class Entry
    {
        public Entry(CacheKey key, RawTextureData value, long bytes)
        {
            this.Key = key;
            this.Value = value;
            this.Bytes = bytes;
            this.LastUseTick = Environment.TickCount64;
        }

        public CacheKey Key { get; }

        public RawTextureData Value { get; }

        public long Bytes { get; }

        public long LastUseTick { get; set; }
    }
}
#endif
