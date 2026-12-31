namespace XbrlReader;

internal enum ProcessingStage
{
    Initialisation,
    ValidatingParameters,
    HandlingExistingDocuments,
    ReadingAndValidatingXbrl,
    CreatingDocument,
    CreatingLooseFacts,
    DecoratingFacts,
    CreatingCombinedSheets,
    CompletingDocument
}
