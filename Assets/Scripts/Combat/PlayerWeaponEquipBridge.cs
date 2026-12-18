using UnityEngine;

/// <summary>
/// Мост «экипировка из инвентаря → оружие в руках»: подписывается на события
/// Inventory и переключает WeaponManager.EquipWeapon/EquipUnarmed. Нужен в AutoMap,
/// где EquipmentSlot prefab не имеет ссылки на WeaponManager.
/// </summary>
[DisallowMultipleComponent]
public class PlayerWeaponEquipBridge : MonoBehaviour
{
    [SerializeField] private Inventory inventory;
    [SerializeField] private WeaponManager weaponManager;
    [SerializeField] private WeaponData unarmedWeapon;

    private bool subscribed;

    public Inventory Inventory => inventory;
    public WeaponManager WeaponManager => weaponManager;
    public WeaponData UnarmedWeapon => unarmedWeapon;

    public void Initialize(Inventory targetInventory, WeaponManager targetWeaponManager,
        WeaponData targetUnarmedWeapon = null)
    {
        Unsubscribe();
        inventory = targetInventory;
        weaponManager = targetWeaponManager;
        unarmedWeapon = targetUnarmedWeapon;
        Subscribe();
        SyncFromEquipment();
    }

    private void OnEnable()
    {
        Subscribe();
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    private void Subscribe()
    {
        if (subscribed || inventory == null) return;

        inventory.OnItemEquipped -= HandleEquipped;
        inventory.OnItemEquipped += HandleEquipped;
        inventory.OnItemUnequipped -= HandleUnequipped;
        inventory.OnItemUnequipped += HandleUnequipped;
        subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!subscribed || inventory == null)
        {
            subscribed = false;
            return;
        }

        inventory.OnItemEquipped -= HandleEquipped;
        inventory.OnItemUnequipped -= HandleUnequipped;
        subscribed = false;
    }

    /// <summary>Приводит оружие в руках в соответствие с надетым предметом слота Weapon.</summary>
    public void SyncFromEquipment()
    {
        if (inventory == null || weaponManager == null) return;

        InventorySlot equipped = inventory.GetEquipped(EquipmentSlotType.Weapon);
        ItemData item = equipped != null && !equipped.IsEmpty ? equipped.itemData : null;

        if (item != null && item.weaponData != null)
        {
            weaponManager.EquipWeapon(item.weaponData);
            return;
        }

        EquipUnarmed();
    }

    private void HandleEquipped(ItemData item, EquipmentSlotType slot)
    {
        if (slot != EquipmentSlotType.Weapon || weaponManager == null) return;
        if (item != null && item.weaponData != null)
            weaponManager.EquipWeapon(item.weaponData);
    }

    private void HandleUnequipped(ItemData item, EquipmentSlotType slot)
    {
        if (slot != EquipmentSlotType.Weapon || weaponManager == null) return;
        EquipUnarmed();
    }

    private void EquipUnarmed()
    {
        if (weaponManager == null) return;

        if (unarmedWeapon != null)
            weaponManager.EquipWeapon(unarmedWeapon);
        else
            weaponManager.EquipUnarmed();
    }
}
