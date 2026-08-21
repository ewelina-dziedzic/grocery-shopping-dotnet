namespace GroceryShopping.Lambda.Shop.IntegrationTests;

public class FunctionTests
{
    [Test]
    [Ignore("Only for an easy debugging")]
    public async Task Handler_ShouldSucceed()
    {
        var function = new Function();

        await function.Handler(new ShopInput
        {
            DaysAhead = 4,
        });

        Assert.Pass();
    }
}