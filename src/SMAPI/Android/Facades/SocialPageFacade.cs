using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Framework.ModLoading.Rewriters;
using StardewValley;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.Facades;

/// <summary>Compatibility facade for <see cref="SocialPage"/>; only used by SMAPI's assembly rewriting.</summary>
public class SocialPageFacade : SocialPage, IRewriteFacade
{
    public SocialPageFacade(int x, int y, int width, int height)
        : base(x, y, width, height) { }

    /// <summary>Draw the heart sprite for an NPC's row.</summary>
    /// <param name="b">The sprite batch being drawn.</param>
    /// <param name="npcIndex">The NPC index in <see cref="SocialPage.sprites"/>.</param>
    /// <param name="entry">The NPC's cached social data.</param>
    /// <param name="hearts">The heart index being drawn, starting at 0.</param>
    /// <param name="isDating">Whether the player is dating this NPC.</param>
    /// <param name="isCurrentSpouse">Whether the player is married to this NPC.</param>
    public void drawNPCSlotHeart(SpriteBatch b, int npcIndex, SocialEntry entry, int hearts, bool isDating, bool isCurrentSpouse)
    {
        bool isLockedHeart = entry.IsDatable && !isDating && !isCurrentSpouse && hearts >= 8;
        int heartX = hearts < entry.HeartLevel || isLockedHeart ? 211 : 218;
        Color heartTint = hearts < 10 && isLockedHeart ? Color.Black * 0.35f : Color.White;

        bool isOverflowHeart = hearts >= 10;
        var position = new Vector2(
            this.xPositionOnScreen + 320 - 4 + (isOverflowHeart ? hearts - 10 : hearts) * 32,
            this.sprites[npcIndex].bounds.Y + 64 - (isOverflowHeart ? 0 : 28)
        );

        b.Draw(Game1.mouseCursors, position, new Rectangle(heartX, 428, 7, 6), heartTint, 0f, Vector2.Zero, 4f, SpriteEffects.None, 0.88f);
    }
}
