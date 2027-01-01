namespace Shared.DataModels;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Mapster;
using Shared.GeneralUtils;
using Shared.Various;

public partial class TemplateSheetFact
{
    public int FactId { get; set; }
    public int TemplateSheetId { get; set; }
    public string Row { get; set; } = "";
    public string Col { get; set; } = "";
    public string? Zet { get; set; }
    public string? RowForeign { get; set; }
    
    public int InternalRow { get; set; }
    public int InternalCol { get; set; }
    public string DataPointSignature { get; set; } = "";
    public string? DataPointSignatureFilled { get; set; }
    public string? OpenRowSignature { get; set; }
    public string? Unit { get; set; }
    public int Decimals { get; set; }
    public double NumericValue { get; set; }
    public DateTime? DateTimeValue { get; set; }
    public bool BooleanValue { get; set; }
    public string TextValue { get; set; } = "";
    public string? DPS { get; set; }
    public int CellID { get; set; }
    public string? FieldOrigin { get; set; }
    public int TableID { get; set; }        
    public bool IsRowKey { get; set; }
    public bool IsShaded { get; set; }
    public string XBRLCode { get; set; }= "";
    public string DataType { get; set; }    = "";
    public string DataTypeUse { get; set; }      = "";
    public string? SheetCode { get; set; }
    public bool IsEmpty { get; set; }
    public bool IsConversionError { get; set; }
    public string? ZetValues { get; set; }
    public string CurrencyDim { get; set; } = "";

    
    public int MetricID { get; set; }
    public string ContextId { get; set; } = "";
    public int ContextNumberId { get; set; }
    
    public string? Signature { get; set; }
    public string? RowSignature { get; set; }
    public int InstanceId { get; set; }        
    public string? TableCodeDerived { get; set; }

        
    public static TemplateSheetFact CreateKeyFact(
        TemplateSheetFact source, string column, string textValue, bool isEmpty)
    {
        var key = source.Adapt<TemplateSheetFact>();
        key.IsEmpty = isEmpty;
        key.Col = column;
        key.TextValue = textValue;
        key.NumericValue = 0;
        key.ContextId = "";
        key.ContextNumberId = 0;
        key.XBRLCode = "";
        key.DataTypeUse = textValue.Contains("s2c_dim:", StringComparison.Ordinal) ? "E" : "S";
        key.FieldOrigin = "K";
        key.CellID = 0;
        return key;
    }

    public TemplateSheetFact UpdateFactDetails(string xbrlCode, List<string> ctxLines) {

        DataPointSignature = BuildFactSignature(xbrlCode,  ctxLines);            

        DataPointSignatureFilled = DataPointSignature;
        if (TextValue.Trim().Length > 1200)
        {
            TextValue = RegexUtils.TruncateString(TextValue, 1200);
        }

        ConvertTextValue();
        return this;
    }

    public static string BuildFactSignature(string xbrlCode, List<string> ctxLines) =>
        BuildFactSignature(xbrlCode, string.Join("|", ctxLines.Order()));

    // Context signatures from the reader already contain sorted dimensions.
    public static string BuildFactSignature(string xbrlCode, string? contextSignature) =>
        string.IsNullOrWhiteSpace(contextSignature)
            ? $"MET({xbrlCode})"
            : $"MET({xbrlCode})|{contextSignature}";

    [GeneratedRegex(@"^s2c_dim:(\w\w)\(")]
    private static partial Regex DimensionCodeRegex();

    public void AssignDimensionSignatures(TableDimensions dimensions)
    {
        List<string> rows = [];
        List<string> zets = [];
        List<string> currencies = [];

        foreach (var part in DataPointSignature.Split('|', StringSplitOptions.RemoveEmptyEntries).Order())
        {
            var match = DimensionCodeRegex().Match(part);
            if (!match.Success)
                continue;

            var code = match.Groups[1].Value;
            if (dimensions.YDims.Contains(code))
                rows.Add(part);

            if (dimensions.ZDims.Contains(code))
            {
                zets.Add(part);
                if (code is "OC" or "CU")
                    currencies.Add(part);
            }
        }

        RowSignature = Join(rows);
        ZetValues = Join(zets);
        CurrencyDim = Join(currencies);

        static string Join(List<string> parts) =>
            parts.Count == 0 ? "" : StringRoutines.JoinStringCreate(parts, "|");
    }

    public void ConvertTextValue()
    {
        DateTimeValue = new DateTime(1999, 12, 31);            
        if (string.IsNullOrWhiteSpace(TextValue))
        {
            //if spaces it is NOT an error, it was left blank by the user
            IsEmpty = true;
            IsConversionError = false;
            return;
        }

        
        switch (DataTypeUse)
        {
            case "S":
            case "E":
                //text value is already in textValue field
                break;
            case "B":
                BooleanValue = TextValue.Trim().ToUpper() == "TRUE";
                break;
            case "D":
                try
                {
                    DateTimeValue = DateTime.Parse(TextValue);
                }
                catch (System.Exception)
                {
                    IsConversionError = true;
                }
                break;
            case "N": //not sure about this
            case "M":
            case "P": //this is a decimal fraction but who cares
                try
                {
                    var nfi = new CultureInfo("en-US", false).NumberFormat;
                    NumericValue = Convert.ToDouble(TextValue, nfi);
                }
                catch (System.Exception)
                {
                    IsConversionError = true;
                }
                break;
            case "I":
                try
                {
                    NumericValue = Convert.ToInt32(TextValue);
                }
                catch (System.Exception)
                {
                    IsConversionError = true;
                }
                break;
            default:
                break;
        }

    }


}
