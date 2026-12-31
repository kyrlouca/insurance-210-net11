namespace TestNewValidations;

using Shared.SpecialRoutines;
using System.IO;

public class DimDomTests
{
    [Fact]
    public void AllowsEmptyAndDistinctDimensions()
    {
        DimDom.EnsureUniqueDimensions([], "empty");
        DimDom.EnsureUniqueDimensions(["AG", "FN", "VG"], "first");
        DimDom.EnsureUniqueDimensions(["AG"], "second");
    }

    [Theory]
    [InlineData("s2c_dim:AG(s2c_VM:x17)")]
    [InlineData("s2c_dim:AG(s2c_VM:x20)")]
    [InlineData("s2c_dim:AG(ID:123)")]
    public void RejectsRepeatedDimensionRegardlessOfMember(string secondSignature)
    {
        var first = DimDom.GetParts("s2c_dim:AG(s2c_VM:x17)");
        var second = DimDom.GetParts(secondSignature);

        var error = Assert.Throws<InvalidDataException>(() =>
            DimDom.EnsureUniqueDimensions([first.Dim, "VG", second.Dim], "XBRL context 'c42'"));

        Assert.Contains("AG", error.Message);
        Assert.Contains("c42", error.Message);
    }
}
