#if SMAPI_FOR_ANDROID
using System.IO;
using StardewModdingAPI.Android.ModLoading;

namespace StardewModdingAPI.Framework.ModLoading;

// Android-only members kept in a partial file so upstream AssemblyLoader.cs merges stay clean.
internal partial class AssemblyLoader
{
    /// <summary>The cache of rewritten mod assemblies, so the rewrite pass only runs when its inputs change.</summary>
    private RewrittenAssemblyCache Cache { get; }

    /// <summary>Parse a cached rewritten assembly instead of the original, if the cache has a valid entry.</summary>
    /// <param name="file">The original assembly file.</param>
    /// <param name="assemblyBytes">The original assembly bytes.</param>
    /// <param name="readStream">The stream to parse; replaced with the cached rewritten assembly when available.</param>
    private void TryUseRewriteCache(FileInfo file, byte[] assemblyBytes, ref Stream readStream)
    {
        if (!this.Cache.TryUseCachedAssembly(file, assemblyBytes, out byte[]? cachedAssembly, out byte[]? cachedSymbols))
            return;

        readStream = this.TrackForDisposal(new MemoryStream(cachedAssembly!));
        if (cachedSymbols is not null)
            this.SymbolReaderProvider.TryAddSymbolData(file.Name, () => this.TrackForDisposal(new MemoryStream(cachedSymbols)));
    }
}
#endif
