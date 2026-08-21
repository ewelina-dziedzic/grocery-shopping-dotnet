using GroceryShopping.Core.Model;

namespace GroceryShopping.Core;

public interface IGroceryList
{
    Task LoadAsync(IEnumerable<ShoppingListItem> shoppingList);

    Task<IReadOnlyCollection<GroceryItem>> GetGroceryListAsync(int daysAhead);

    Task CompleteAsync(IEnumerable<GroceryItem> groceryItems);
}