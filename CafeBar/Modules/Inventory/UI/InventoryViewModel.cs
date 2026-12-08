namespace CafeBar.Modules.Inventory.UI;

// объединяет вкладки раздела «Склад»
public class InventoryViewModel
{
    public InventoryViewModel()
    {
        Ingredients = new IngredientsViewModel();
        Suppliers = new SuppliersViewModel();
        Supplies = new SuppliesViewModel();
        WriteOffs = new WriteOffsViewModel();
        Stocktake = new StocktakeViewModel();

        // после проведения поступления, списания или инвентаризации остатки изменились
        Supplies.Posted += Ingredients.Reload;
        Supplies.Posted += Stocktake.Reload;
        WriteOffs.Changed += Ingredients.Reload;
        WriteOffs.Changed += Stocktake.Reload;
        Stocktake.Applied += Ingredients.Reload;
    }

    public IngredientsViewModel Ingredients { get; }

    public SuppliersViewModel Suppliers { get; }

    public SuppliesViewModel Supplies { get; }

    public WriteOffsViewModel WriteOffs { get; }

    public StocktakeViewModel Stocktake { get; }
}