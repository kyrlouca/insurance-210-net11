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

    [Fact]
    public void AssignsSortedSignaturesWithOverlappingAxesAndRepeatedDimensions()
    {
        const string signature = "MET(mi655)|s2c_dim:VG(x80)|s2c_dim:OC(x2)|s2c_dim:AG(x1)|s2c_dim:CU(EUR)|s2c_dim:AG(x1)|s2c_dim:ZZ(x3)";
        var fact = new TemplateSheetFact { DataPointSignature = signature };
        var dimensions = new TableDimensions(
            new HashSet<string> { "VG", "AG" },
            new HashSet<string> { "VG", "CU", "OC" });

        fact.AssignDimensionSignatures(dimensions);

        Assert.Equal("s2c_dim:AG(x1)|s2c_dim:AG(x1)|s2c_dim:VG(x80)", fact.RowSignature);
        Assert.Equal("s2c_dim:CU(EUR)|s2c_dim:OC(x2)|s2c_dim:VG(x80)", fact.ZetValues);
        Assert.Equal("s2c_dim:CU(EUR)|s2c_dim:OC(x2)", fact.CurrencyDim);
        Assert.Equal(signature, fact.DataPointSignature);
    }

    [Theory]
    [InlineData("")]
    [InlineData("MET(mi655)")]
    [InlineData("MET(mi655)||s2c_dim:CU(EUR)|s2c_dim:OC(x2)")]
    public void ClearsPreviousAssignmentsWhenNoTableDimensionsMatch(string signature)
    {
        var fact = new TemplateSheetFact
        {
            DataPointSignature = signature,
            RowSignature = "previous",
            ZetValues = "previous",
            CurrencyDim = "previous"
        };

        fact.AssignDimensionSignatures(new TableDimensions(
            new HashSet<string> { "AG" }, new HashSet<string> { "VG" }));

        Assert.Equal("", fact.RowSignature);
        Assert.Equal("", fact.ZetValues);
        Assert.Equal("", fact.CurrencyDim);
    }
}
