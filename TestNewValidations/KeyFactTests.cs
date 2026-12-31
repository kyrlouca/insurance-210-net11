namespace TestNewValidations;

using Shared.DataModels;

public class KeyFactTests
{
    [Theory]
    [InlineData("s2c_dim:AG(x17)", false, "E")]
    [InlineData("xyz", false, "S")]
    [InlineData("", false, "S")]
    [InlineData("Default", true, "S")]
    [InlineData("None", true, "S")]
    public void CreatesIndependentKeyAndKeepsSourceMetadata(string text, bool empty, string type)
    {
        var source = new TemplateSheetFact
        {
            TemplateSheetId = 42, Row = "R0001", Col = "C0020", TextValue = "source",
            CellID = 123, ContextNumberId = 7, ContextId = "c7", XBRLCode = "mi655",
            NumericValue = 55, IsEmpty = !empty, RowSignature = "row", CurrencyDim = "EUR"
        };

        var key = TemplateSheetFact.CreateKeyFact(source, "C0001", text, empty);

        Assert.NotSame(source, key);
        Assert.Equal("C0020", source.Col);
        Assert.Equal("source", source.TextValue);
        Assert.Equal(7, source.ContextNumberId);
        Assert.Equal(42, key.TemplateSheetId);
        Assert.Equal("R0001", key.Row);
        Assert.Equal("row", key.RowSignature);
        Assert.Equal("EUR", key.CurrencyDim);
        Assert.Null(key.DateTimeValue);
        Assert.Equal("K", key.FieldOrigin);
        Assert.Equal("C0001", key.Col);
        Assert.Equal(text, key.TextValue);
        Assert.Equal(empty, key.IsEmpty);
        Assert.Equal(type, key.DataTypeUse);
        Assert.Equal(0, key.CellID);
        Assert.Equal(0, key.NumericValue);
        Assert.Equal(0, key.ContextNumberId);
        Assert.Empty(key.ContextId);
        Assert.Empty(key.XBRLCode);
    }
}
