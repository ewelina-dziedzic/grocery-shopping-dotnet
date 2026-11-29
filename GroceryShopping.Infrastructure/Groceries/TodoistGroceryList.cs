using System.Text.RegularExpressions;

using GroceryShopping.Core;
using GroceryShopping.Core.Model;
using GroceryShopping.Infrastructure.Network;

using Microsoft.Extensions.Options;

namespace GroceryShopping.Infrastructure.Groceries;

public class TodoistGroceryList(IHttpNamedClient httpClient, IOptions<TodoistOptions> todoistOptions) : IGroceryList
{
    private readonly TodoistOptions _todoistOptions = todoistOptions.Value;

    public async Task LoadAsync(IEnumerable<ShoppingListItem> shoppingList)
    {
        // Include all open tasks when loading so we do not create duplicates of future-dated items.
        var groceryItems = (await GetAllGroceryTasksAsync()).Select(groceryItem => groceryItem.Name.Trim()).ToHashSet();

        foreach (var shoppingListItem in shoppingList)
        {
            if (groceryItems.Contains(shoppingListItem.Name.Trim()))
            {
                continue;
            }

            var content = shoppingListItem.Quantity == 1
                ? shoppingListItem.Name
                : $"{shoppingListItem.Quantity}x {shoppingListItem.Name}";

            var task = new TodoistCreateTask(
                content,
                shoppingListItem.NeededForDate?.ToString("yyyy-MM-dd"),
                shoppingListItem.StoreLink,
                _todoistOptions.ProjectId);

            await httpClient.PostAsync(
                HttpClientName.Todoist,
                $"/api/v1/tasks",
                task);
        }
    }

    public async Task<IReadOnlyCollection<GroceryItem>> GetGroceryListAsync(int daysAhead)
    {
        var maxDueDate = DateOnly.FromDateTime(DateTime.Today.AddDays(daysAhead));
        var result = new List<GroceryItem>();

        foreach (var task in await GetOpenTasksAsync())
        {
            if (task.Labels.Any())
            {
                continue;
            }

            if (task.Due != null && task.Due.Date > maxDueDate)
            {
                continue;
            }

            result.Add(ToGroceryItem(task));
        }

        return result;
    }

    public async Task CompleteAsync(IEnumerable<GroceryItem> groceryItems)
    {
        foreach (var groceryItem in groceryItems)
        {
            await httpClient.PostAsync(HttpClientName.Todoist, $"/api/v1/tasks/{groceryItem.TaskId}/close");
        }
    }

    private static GroceryItem ToGroceryItem(TodoistReadTask task)
    {
        var productName = task.Content;
        var productWithQuantity = Regex.Match(productName, @"^([0-9]+)x (.*?)$");
        if (productWithQuantity.Success)
        {
            return new GroceryItem(
                productWithQuantity.Groups[2].Value,
                int.Parse(productWithQuantity.Groups[1].Value),
                task.Id);
        }

        return new GroceryItem(productName, 1, task.Id);
    }

    private async Task<IReadOnlyCollection<GroceryItem>> GetAllGroceryTasksAsync()
    {
        var result = new List<GroceryItem>();

        foreach (var task in await GetOpenTasksAsync())
        {
            if (task.Labels.Any())
            {
                continue;
            }

            result.Add(ToGroceryItem(task));
        }

        return result;
    }

    private async Task<IReadOnlyCollection<TodoistReadTask>> GetOpenTasksAsync()
    {
        // Todoist API v1 is cursor-paginated (default page size 50, max 200).
        // Without following next_cursor, grocery items beyond the first page are skipped.
        var allTasks = new List<TodoistReadTask>();
        string? cursor = null;

        do
        {
            var requestUri =
                $"/api/v1/tasks?project_id={_todoistOptions.ProjectId}&limit=200" +
                (string.IsNullOrEmpty(cursor) ? string.Empty : $"&cursor={Uri.EscapeDataString(cursor)}");

            var page = await httpClient.GetAsync<TodoistTasksResponse>(HttpClientName.Todoist, requestUri);
            if (page == null)
            {
                throw new InvalidOperationException("No tasks returned");
            }

            if (page.Results is { Length: > 0 })
            {
                allTasks.AddRange(page.Results);
            }

            cursor = page.NextCursor;
        }
        while (!string.IsNullOrEmpty(cursor));

        return allTasks;
    }
}
