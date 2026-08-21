using System.Text.Json.Serialization;

namespace GroceryShopping.Infrastructure.Groceries;

public class TodoistDue
{
    [JsonPropertyName("date")]
    public DateOnly Date { get; set; }
}
