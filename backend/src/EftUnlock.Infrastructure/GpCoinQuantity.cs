namespace EftUnlock.Infrastructure;

public static class GpCoinQuantity
{
    // Structured items.data.items key referenced by barter requiredItems.item.
    public const string ItemId = "5d235b4d86f7742e017bc88a";

    public static decimal Normalize(string itemId, decimal quantity) =>
        itemId == ItemId ? decimal.Ceiling(quantity) : quantity;

    public static decimal? Normalize(string itemId, decimal? quantity) =>
        quantity is null ? null : Normalize(itemId, quantity.Value);
}
