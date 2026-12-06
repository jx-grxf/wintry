namespace Wintry.Tests;

public sealed class HeightfieldTests
{
    [Fact]
    public void DepositKeepsAreaUntilFull()
    {
        var field = new Heightfield(0, 300, 0, 20);
        Assert.Equal(0, field.Deposit(150, 30));
        Assert.Equal(30, field.Total * Heightfield.BinWidth, 2);
    }

    [Fact]
    public void CornersStayLow()
    {
        var field = new Heightfield(0, 300, 0, 20);
        for (int i = 0; i < 200; i++)
            field.Deposit(1, 20);
        Assert.InRange(field.Heights[0], 0, 0.601f);
        Assert.All(field.Heights.ToArray(), h => Assert.InRange(h, 0, 20));
    }

    [Fact]
    public void ScoopOnlyTakesSnowAbovePointer()
    {
        var field = new Heightfield(0, 300, 100, 20);
        for (int i = 0; i < 400; i++)
            field.Deposit(150, 30);
        field.Relax();
        Assert.Equal(0, field.Scoop(150, 10, 1, 100 + field.HeightAt(150) + 5));
        Assert.True(field.Scoop(150, 10, 1, 100) > 0);
    }

    [Fact]
    public void ClearReturnsColumnsAndEmpties()
    {
        var field = new Heightfield(0, 90, 0, 10);
        for (int x = 10; x < 80; x += 3)
            field.Deposit(x, 9);
        Assert.NotEmpty(field.Clear());
        Assert.True(field.IsEmpty);
    }

    [Fact]
    public void OutsideDepositsSpillAndRelaxConservesMass()
    {
        var field = new Heightfield(-25, 30, -10, 12);
        Assert.Equal(9, field.Deposit(-25.5f, 9));
        Assert.Equal(9, field.Deposit(field.MaxX, 9));
        Assert.Equal(0, field.Total);
        for (int i = 0; i < 200; i++)
            field.Deposit(-17, 15);
        float mass = field.Total;
        for (int i = 0; i < 20; i++)
            field.Relax();
        Assert.Equal(mass, field.Heights.ToArray().Sum(), 3);
        field.Melt(30);
        Assert.Equal(0, field.Total);
    }
}
