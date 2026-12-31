namespace Shared.DataModels;

using System.Text.RegularExpressions;
using Shared.SpecialRoutines;

public sealed partial record CellMatchCriteria(
    string Signature,
    string XbrlCode,
    IReadOnlyList<string> AllowedDimensions,
    IReadOnlyList<string> MandatoryDimensions,
    IReadOnlyList<string> ExplicitSignatures)
{
    public bool HasWildcard { get; } = Signature.Contains("(*", StringComparison.Ordinal);

    [GeneratedRegex(@"^MET\((.*?)\)")]
    private static partial Regex MetricPattern();

    [GeneratedRegex(@"^s2c_dim:(\w\w)\(.*?\)")]
    private static partial Regex DimensionPattern();

    public static CellMatchCriteria Parse(string signature)
    {
        var parts = signature.Split('|');
        var metric = MetricPattern().Match(parts[0]).Groups[1].Value;
        List<string> allowed = [];
        List<string> mandatory = [];
        List<string> explicitValues = [];

        for (var i = 1; i < parts.Length; i++)
        {
            var part = parts[i];
            var code = DimensionPattern().Match(part).Groups[1].Value;
            allowed.Add(code);

            // Optional dimensions are allowed but never required, including hierarchy wildcards.
            if (part.Contains('?'))
                continue;

            mandatory.Add(code);
            if (!part.Contains('*'))
                explicitValues.Add(part);
        }

        // Unrecognized tokens keep the reader's empty-code fallback.
        DimDom.EnsureUniqueDimensions(allowed.Where(code => code.Length != 0), $"cell signature '{signature}'");
        return new(signature, metric, allowed, mandatory, explicitValues);
    }
}
