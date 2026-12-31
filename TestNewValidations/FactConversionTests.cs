namespace TestNewValidations;

using Dapper;
using Mapster;
using Shared.DataModels;
using System.Data;

public class FactConversionTests
{
    [Theory]
    [InlineData("N", "-12.25", -12.25)]
    [InlineData("M", "1234.50", 1234.5)]
    [InlineData("P", "0.125", 0.125)]
    [InlineData("I", "-42", -42)]
    public void ConvertsNumbers(string type, string text, double expected)
    {
        var fact = new TemplateSheetFact { DataTypeUse = type, TextValue = text };
        fact.ConvertTextValue();
        Assert.Equal(expected, fact.NumericValue);
        Assert.False(fact.IsConversionError);
    }

    [Theory]
    [InlineData("D", "invalid")]
    [InlineData("I", "1.5")]
    [InlineData("M", "invalid")]
    public void FlagsInvalidValues(string type, string text)
    {
        var fact = new TemplateSheetFact { DataTypeUse = type, TextValue = text };
        fact.ConvertTextValue();
        Assert.True(fact.IsConversionError);
        Assert.False(fact.IsEmpty);
    }

    [Fact]
    public void BlankInputIsEmptyWithoutConversionError()
    {
        var fact = new TemplateSheetFact { DataTypeUse = "D", TextValue = " " };
        fact.ConvertTextValue();
        Assert.True(fact.IsEmpty);
        Assert.False(fact.IsConversionError);
        Assert.Equal(new System.DateTime(1999, 12, 31), fact.DateTimeValue);
    }

    [Fact]
    public void BooleanConversionIgnoresCaseAndSpaces()
    {
        var fact = new TemplateSheetFact { DataTypeUse = "B", TextValue = " True " };
        fact.ConvertTextValue();
        Assert.True(fact.BooleanValue);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    [InlineData(1600)]
    [InlineData(2026)]
    public void DateSurvivesFactReadCloneAndDtoMapping(int? year)
    {
        DateTime? expected = year.HasValue ? new DateTime(year.Value, 1, 1) : null;
        using var table = new DataTable();
        table.Columns.Add(nameof(TemplateSheetFact.DateTimeValue), typeof(DateTime));
        table.Rows.Add((object?)expected ?? DBNull.Value);
        using var reader = table.CreateDataReader();

        var fact = reader.Parse<TemplateSheetFact>().Single();
        var copy = fact.Adapt<TemplateSheetFact>();
        var dto = copy.Adapt<TemplateSheetFactDto>();

        Assert.Equal(expected, fact.DateTimeValue);
        Assert.Equal(expected, copy.DateTimeValue);
        Assert.Equal(expected, dto.DateTimeValue);
    }
}
