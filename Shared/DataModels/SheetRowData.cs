namespace Shared.DataModels;

public sealed record SheetRowData(
    IReadOnlyList<TemplateSheetFact> Facts,
    ILookup<int, ContextLine> ContextLines);
