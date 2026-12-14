using System;
using Microsoft.Xna.Framework.Input;

namespace StardewValley
{
    /// <summary>Shim for the game's key event arguments, which Android's build omits.</summary>
    /// <remarks>The namespace and type name must match the game's API so rewritten mod references resolve.</remarks>
    public class KeyEventArgs : EventArgs
    {
        private readonly Keys keyCode;

        public Keys KeyCode => this.keyCode;

        public KeyEventArgs(Keys keyCode)
        {
            this.keyCode = keyCode;
        }
    }
}
