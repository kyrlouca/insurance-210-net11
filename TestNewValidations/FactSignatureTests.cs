namespace TestNewValidations;

using Shared.DataModels;

public class FactSignatureTests
{
    [Fact]
    public void BothOverloadsAgreeWithoutChangingInput()
    {
        List<string> lines = ["VG(x80)", "AG(x17)"];
        const string expected = "MET(mi655)|AG(x17)|VG(x80)";

        Assert.Equal(expected, TemplateSheetFact.BuildFactSignature("mi655", lines));
        Assert.Equal(expected, TemplateSheetFact.BuildFactSignature("mi655", "AG(x17)|VG(x80)"));
        Assert.Equal(new[] { "VG(x80)", "AG(x17)" }, lines);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void MissingDimensionsProduceOnlyTheMetric(string? signature)
    {
        Assert.Equal("MET(mi655)", TemplateSheetFact.BuildFactSignature("mi655", signature));
        Assert.Equal("MET(mi655)", TemplateSheetFact.BuildFactSignature("mi655", new List<string>()));
    }
}
