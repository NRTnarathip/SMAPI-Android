using System;
using System.Collections.Generic;
using StardewModdingAPI.Framework.ModLoading.Rewriters;
using StardewValley;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.Facades;

/// <summary>Compatibility facade for <see cref="MenuWithInventory"/>; only used by SMAPI's assembly rewriting.</summary>
public class MenuWithInventoryFacade : MenuWithInventory, IRewriteFacade
{
    private Item heldItemValue;

    /// <summary>What to do with the held item if the menu closes before it can be put down.</summary>
    public ItemExitBehavior HeldItemExitBehavior;

    /// <summary>Whether the menu may close while the player holds an item.</summary>
    public bool AllowExitWithHeldItem
    {
        get => this.allowExitWithHeldItem;
        set => this.allowExitWithHeldItem = value;
    }

    private bool allowExitWithHeldItem;

    public Item heldItem
    {
        get => this.heldItemValue;
        set
        {
            value?.onDetachedFromParent();
            this.heldItemValue = value;
        }
    }

    public MenuWithInventoryFacade(
        InventoryMenu.highlightThisItem highlighterMethod = null,
        bool okButton = false,
        bool trashCan = false,
        int inventoryXOffset = 0,
        int inventoryYOffset = 0,
        int menuOffsetHack = 0,
        ItemExitBehavior heldItemExitBehavior = ItemExitBehavior.ReturnToPlayer,
        bool allowExitWithHeldItem = false)
        : base(highlighterMethod, okButton, trashCan)
    {
        this.HeldItemExitBehavior = heldItemExitBehavior;
        this.AllowExitWithHeldItem = allowExitWithHeldItem;
    }

    /// <inheritdoc />
    protected override void cleanupBeforeExit()
    {
        this.RescueHeldItemOnExit();
        base.cleanupBeforeExit();
    }

    public override void emergencyShutDown()
    {
        this.RescueHeldItemOnExit();
        base.emergencyShutDown();
    }

    public override bool readyToClose()
    {
        return !this.allowExitWithHeldItem || this.heldItem == null;
    }

    /// <summary>Return or discard the held item before the menu closes.</summary>
    protected void RescueHeldItemOnExit()
    {
        if (this.heldItem == null)
            return;

        switch (this.HeldItemExitBehavior)
        {
            case ItemExitBehavior.ReturnToPlayer:
                this.heldItem = Game1.player.addItemToInventory(this.heldItem);
                break;
            case ItemExitBehavior.ReturnToMenu:
                this.heldItem = this.inventory.tryToAddItem(this.heldItem);
                break;
            case ItemExitBehavior.Discard:
                this.heldItem = null;
                break;
        }

        this.DropHeldItem();
    }

    public virtual void DropHeldItem()
    {
        if (this.heldItem == null)
            return;

        Game1.playSound("throwDownITem");
        int dropDirection = Game1.player.FacingDirection;
        Console.WriteLine("On DropHeilItem");
        Console.WriteLine("this object: " + this);
        Console.WriteLine("this object class: " + this.GetType());

        Game1.createItemDebris(this.heldItem, Game1.player.getStandingPosition(), dropDirection);
        this.inventory.onAddItem?.Invoke(this.heldItem, Game1.player);
        this.heldItem = null;
    }
}
