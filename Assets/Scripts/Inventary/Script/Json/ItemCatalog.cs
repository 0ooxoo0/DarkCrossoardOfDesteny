using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Каталог всех ItemData игры в Resources. Нужен рантайму (в т.ч. в билде),
/// чтобы восстанавливать инвентарь по itemId без AssetDatabase/FindObjectsOfTypeAll.
/// </summary>
[CreateAssetMenu(fileName = "ItemCatalog", menuName = "Inventory/Item Catalog")]
public class ItemCatalog : ScriptableObject
{
    public const string ResourcesPath = "Items/ItemCatalog";

    [SerializeField] private List<ItemData> items = new List<ItemData>();

    public IReadOnlyList<ItemData> Items => items;

    /// <summary>Загружает каталог из Resources; null, если ассет отсутствует.</summary>
    public static ItemCatalog Load()
    {
        return Resources.Load<ItemCatalog>(ResourcesPath);
    }

    public ItemData FindById(string itemId)
    {
        return InventoryStarterKit.FindItem(items, itemId);
    }
}
