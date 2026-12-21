namespace DocQa.Application.Rag;

public static class Cost
{
    public static decimal Usd(long tokensIn, long tokensOut, decimal pricePerMillionIn, decimal pricePerMillionOut)
        => (tokensIn * pricePerMillionIn + tokensOut * pricePerMillionOut) / 1_000_000m;
}
