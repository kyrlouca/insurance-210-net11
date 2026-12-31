namespace Shared.DataModels;

public sealed record TableDimensions(
    IReadOnlySet<string> YDims,
    IReadOnlySet<string> ZDims);
