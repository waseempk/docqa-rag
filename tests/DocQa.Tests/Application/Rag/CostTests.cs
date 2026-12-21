using DocQa.Application.Rag;

namespace DocQa.Tests.Application.Rag;

public class CostTests
{
    [Fact]
    public void Prices_input_and_output_tokens_separately()
    {
        // 1,000,000 input tokens at $1 per million + 500,000 output tokens at $2 per million = $2.
        var cost = Cost.Usd(1_000_000, 500_000, 1m, 2m);

        Assert.Equal(2m, cost);
    }

    [Fact]
    public void Zero_tokens_cost_nothing()
    {
        Assert.Equal(0m, Cost.Usd(0, 0, 1m, 2m));
    }
}
