using Microsoft.Xna.Framework.Input;

namespace Microsoft.Xna.Framework
{
    /// <summary>Shim for the keyboard event arguments that Android's MonoGame build omits.</summary>
    /// <remarks>The namespace and type name must match MonoGame's API so rewritten mod references resolve.</remarks>
    public struct InputKeyEventArgs
    {
        /// <summary>The key that was pressed or released.</summary>
        public readonly Keys Key;

        public InputKeyEventArgs(Keys key = Keys.None)
        {
            this.Key = key;
        }
    }
}
