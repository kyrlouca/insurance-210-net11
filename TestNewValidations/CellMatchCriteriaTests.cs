namespace TestNewValidations;

using Shared.DataModels;
using System.IO;

public class CellMatchCriteriaTests
{
    [Fact]
    public void PreservesExactSignatureAndMemberOrder()
    {
        const string signature = "MET(mi655)|s2c_dim:VG(x80)|s2c_dim:AG(x17)";
        var criteria = CellMatchCriteria.Parse(signature);

        Assert.False(criteria.HasWildcard);
        Assert.Equal(signature, criteria.Signature);
        Assert.Equal("mi655", criteria.XbrlCode);
        Assert.Equal(new[] { "VG", "AG" }, criteria.AllowedDimensions);
        Assert.Equal(criteria.AllowedDimensions, criteria.MandatoryDimensions);
        Assert.Equal(new[] { "s2c_dim:VG(x80)", "s2c_dim:AG(x17)" }, criteria.ExplicitSignatures);
    }

    [Fact]
    public void SeparatesRequiredWildcardsExplicitMembersAndOptionalHierarchies()
    {
        var criteria = CellMatchCriteria.Parse(
            "MET(s2md_met:ei2426)|s2c_dim:MP(*)|s2c_dim:SU(s2c_MC:x168)|s2c_dim:VC(*?[481;1655;1])");

        Assert.True(criteria.HasWildcard);
        Assert.Equal("s2md_met:ei2426", criteria.XbrlCode);
        Assert.Equal(new[] { "MP", "SU", "VC" }, criteria.AllowedDimensions);
        Assert.Equal(new[] { "MP", "SU" }, criteria.MandatoryDimensions);
        Assert.Equal(new[] { "s2c_dim:SU(s2c_MC:x168)" }, criteria.ExplicitSignatures);
    }

    [Theory]
    [InlineData("MET(mi655)", false)]
    [InlineData("MET(mi655)|s2c_dim:VC(*?[481;1655;1])", true)]
    public void HandlesNoMandatoryDimensions(string signature, bool wildcard)
    {
        var criteria = CellMatchCriteria.Parse(signature);
        Assert.Equal(wildcard, criteria.HasWildcard);
        Assert.Empty(criteria.MandatoryDimensions);
        Assert.Empty(criteria.ExplicitSignatures);
    }

    [Fact]
    public void RequiredWildcardDoesNotRequireAnExplicitMember()
    {
        var criteria = CellMatchCriteria.Parse("MET(mi655)|s2c_dim:AG(*)");
        Assert.Equal("AG", Assert.Single(criteria.MandatoryDimensions));
        Assert.Empty(criteria.ExplicitSignatures);
    }

    [Theory]
    [InlineData("s2c_dim:AG(x18)")]
    [InlineData("s2c_dim:AG(*?)")]
    public void RejectsRepeatedDimensionCodes(string other)
    {
        var signature = $"MET(mi655)|s2c_dim:AG(x17)|{other}";
        var error = Assert.Throws<InvalidDataException>(() => CellMatchCriteria.Parse(signature));
        Assert.Contains("Duplicate dimension 'AG'", error.Message);
        Assert.Contains(signature, error.Message);
    }
}
