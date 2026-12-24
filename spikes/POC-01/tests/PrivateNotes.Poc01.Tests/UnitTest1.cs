using PrivateNotes.Poc01.Domain;

namespace PrivateNotes.Poc01.Tests;

public class ProductInfoTests
{
    [Fact]
    public void ProductInfo_IdentifiesSpike()
    {
        Assert.Equal("Private Notes", ProductInfo.Name);
        Assert.Equal("POC-01", ProductInfo.SpikeId);
    }
}
