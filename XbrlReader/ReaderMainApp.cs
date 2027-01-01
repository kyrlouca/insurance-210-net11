namespace XbrlReader;
using Dapper;
using Microsoft.Data.SqlClient;
using Serilog;
using Shared.HostParameters;
using Shared.SharedHost;
using Shared.SQLFunctions;

public class ReaderMainApp : IReaderMainApp
{

    // Development only. Production always runs all four stages.
    private const bool RunHandleExistingDocuments = true;
    private const bool RunCreateLooseFacts = true;
    private const bool RunDecorateFacts = true;
    private const bool RunCombinedSheets = true;

    // Used when skipping loose fact creation in development.
    private const int DebugDocumentId = 314;
    private const bool UseDebugFilingIndicators = false;

    private readonly IParameterHandler _parameterHandler;
    private ParameterData _parameterData = new();
    private readonly ILogger _logger;
    private readonly ISqlFunctions _SqlFunctions;
    private readonly IFactsCreator _factsCreator;
    private readonly IFactsDecorator _factsDecorator;
    private readonly ICombinedS62Services _combinedS62Services;

    public ReaderMainApp(IParameterHandler getParameters, ILogger logger, ISqlFunctions sqlFunctions,
        IFactsCreator factsCreator,
        IFactsDecorator factsDecorator,
        ICombinedS62Services combinedS62Services
        )
    {
        _parameterHandler = getParameters;
        _logger = logger;
        _SqlFunctions = sqlFunctions;
        _factsCreator = factsCreator;
        _factsDecorator = factsDecorator;
        _combinedS62Services = combinedS62Services;
    }



    public int Run()
    {
        var stage = ProcessingStage.Initialisation;
        int? createdDocumentId = null;
        int? documentId = null;
        try
        {
            _parameterData = _parameterHandler.GetParameterData();
            Console.WriteLine($"Xbrl Reading and Loading file:{_parameterData.FileName}");

            stage = ProcessingStage.ValidatingParameters;
            if (!IsValidEiopaVersion())
            {
                //***this will be deleted after we establish the IsValidEiopaVersionDb is working correctly 
                var error = $"Invalid Eiopa Version:{_parameterData.EiopaVersion} for year:{_parameterData.ApplicableYear}, quarter:{_parameterData.ApplicableQuarter}";
                _logger.Warning("{Message}", error);
                TryCreateTransactionLog(MessageType.ERROR, error);
                return 1;
            }

            // The database check is advisory while taxonomy values are being populated.
            try
            {
                if (!IsValidEiopaVersionDb())
                    _logger.Warning("Database taxonomy missing or different from {Version} for fund {FundId}, year {Year}, quarter {Quarter}",
                        _parameterData.EiopaVersion, _parameterData.FundId, _parameterData.ApplicableYear, _parameterData.ApplicableQuarter);
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "Could not check database taxonomy for fund {FundId}, year {Year}, quarter {Quarter}",
                    _parameterData.FundId, _parameterData.ApplicableYear, _parameterData.ApplicableQuarter);
            }

            var develop = _parameterData.IsDevelop;
            if (develop && !RunCreateLooseFacts)
                documentId = DebugDocumentId;

            if (!develop || RunHandleExistingDocuments)
            {
                stage = ProcessingStage.HandlingExistingDocuments;
                var (success, message) = _factsCreator.HandleExistingDocuments();
                if (!success)
                {
                    // External consumers expect COMPLETE for a rejected replacement.
                    _logger.Information("{Message}", message);
                    TryCreateTransactionLog(MessageType.COMPLETE, message);
                    return 1;
                }
            }

            var inserter = new FactInserter(_SqlFunctions, _logger);
            List<string> filings = [];
            if (!develop || RunCreateLooseFacts)
            {
                stage = ProcessingStage.ReadingAndValidatingXbrl;
                var document = _factsCreator.ReadAndValidateDocument();

                stage = ProcessingStage.CreatingDocument;
                var id = _SqlFunctions.CreateDocInstance(document.Instance);
                if (id == 0)
                    throw new InvalidOperationException($"Cannot create document for fund {_parameterData.FundId}, year {_parameterData.ApplicableYear}, quarter {_parameterData.ApplicableQuarter}");

                createdDocumentId = id;
                documentId = id;
                stage = ProcessingStage.CreatingLooseFacts;
                filings = _factsCreator.CreateLooseFacts(id, document, inserter);
            }
            else if (develop && UseDebugFilingIndicators)
            {
                filings = DebugFilings();
            }

            var activeId = documentId.Value;
            if (!develop || RunDecorateFacts)
            {
                stage = ProcessingStage.DecoratingFacts;
                var result = _factsDecorator.DecorateFactsAndAssignToSheets(activeId, filings, inserter);
                if (result != 0)
                {
                    ReportFailure(new InvalidOperationException($"Fact decoration returned {result}."));
                    return result;
                }
            }

            if (inserter.Failed > 0 || inserter.FailedCellUpdates > 0)
            {
                var failures = new List<string>();
                if (inserter.Failed > 0)
                    failures.Add($"{inserter.Failed} out of {inserter.Attempted} fact inserts failed");
                if (inserter.FailedCellUpdates > 0)
                    failures.Add($"{inserter.FailedCellUpdates} out of {inserter.CellUpdates} cell updates failed");

                var summary = $"{string.Join("; ", failures)} for document {activeId}.";
                _logger.Warning("{Message}", summary);
                TryCreateTransactionLog(MessageType.INFO, summary);
            }

            if (!develop || RunCombinedSheets)
            {
                stage = ProcessingStage.CreatingCombinedSheets;
                _combinedS62Services.K_UpdateDocumentForeignKeys(activeId);
                Console.WriteLine("Create Sheet S.06.02.01.99");
                var sheetId = _combinedS62Services.CreateCombinedSheetOnly(activeId);
                if (sheetId == 0)
                    throw new InvalidOperationException($"Document: {activeId}. Combined Sheet NOT created");

                var facts = _combinedS62Services.CreateCombinedFacts(activeId, sheetId);
                Console.WriteLine($"\nFacts created:{facts} for S.06.02.01.99");
            }

            if (develop && !(RunHandleExistingDocuments && RunCreateLooseFacts && RunDecorateFacts && RunCombinedSheets))
            {
                _logger.Information("Partial development run finished for document {DocumentId}. Skipped final status update.", activeId);
                return 0;
            }

            stage = ProcessingStage.CompletingDocument;
            if (!_SqlFunctions.UpdateDocumentStatus(activeId, "L"))
                throw new InvalidOperationException($"Document {activeId} status could not be updated to L.");

            var completion = $"Xbrl Document Loaded Successfully:DocumentId= {activeId}";
            _SqlFunctions.CreateTransactionLog(MessageType.COMPLETE, completion);
            _logger.Information("{Message}", completion);
            return 0;
        }
        catch (Exception ex)
        {
            ReportFailure(ex);
            return 1;
        }

        void ReportFailure(Exception ex)
        {
            var log = _logger.ForContext("CreatedDocumentId", createdDocumentId);
            if (ex is XbrlValidationException ||
                (stage == ProcessingStage.CreatingLooseFacts && ex is InvalidDataException))
                log.Warning("Document {DocumentId} | {Stage} | {Message}", documentId, stage, ex.Message);
            else
                log.Error(ex, "Document {DocumentId} failed during {Stage}", documentId, stage);

            TryCreateTransactionLog(MessageType.ERROR, ex.Message);
            if (createdDocumentId is int id)
                TryDeleteIncompleteDocument(id);
        }
    }

    private void TryDeleteIncompleteDocument(int documentId)
    {
        try
        {
            if (_SqlFunctions.DeleteIncompleteDocument(documentId))
                _logger.Information("Deleted incomplete document {DocumentId}", documentId);
            else
                _logger.Warning("Skipped cleanup of document {DocumentId}. It is missing, submitted or no longer processing.", documentId);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to clean up incomplete document {DocumentId}", documentId);
        }
    }

    private void TryCreateTransactionLog(MessageType type, string message)
    {
        try
        {
            _SqlFunctions.CreateTransactionLog(type, message);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to write {MessageType} transaction log for {Message}", type, message);
        }
    }

    private static List<string> DebugFilings() =>
    [
            "S.01.01",
            "S.01.02",
            "S.02.01",
            "S.05.01",
            "S.06.02",
            "S.06.04",
            "S.09.01",
            "S.14.02",
            "S.17.01",
            "S.17.03",
            "S.18.01",
            "S.19.01",
            "S.20.01",
            "S.21.01",
            "S.21.02",
            "S.21.03",
            "S.23.01",
            "S.23.02",
            "S.23.03",
            "S.23.04",
            "S.25.01",
            "S.26.01",
            "S.26.02",
            "S.26.04",
            "S.26.05",
            "S.26.06",
            "S.27.01",
            "S.28.01",
            "S.29.01",
            "S.29.02",
            "S.29.03",
            "S.29.04",
            "S.30.01",
            "S.30.02",
            "S.30.03",
            "S.30.04",
            "S.31.01",

    ];

    public record ValidEiopaVersion(string EiopaVersion, int ValidYear, List<int> ValidQuarters);

    private bool IsValidEiopaVersion()
    {
        var version = _parameterData.EiopaVersion;
        var year = _parameterData.ApplicableYear;
        var quarter = _parameterData.ApplicableQuarter;

        List<ValidEiopaVersion> versions =
                [
                    new("IU260", 2021, [4, 0]),
                new("IU260", 2022, [1, 2, 3]),

                new("IU270", 2022, [4,0]),
                new("IU270", 2023, [1, 2, 3]),

                new("IU280", 2023, [4,0]),
                new("IU280", 2024, [1, 2, 3]),

                new("IU282", 2024, [4,0]),
                new("IU282", 2025, [1, 2, 3]),

                new("IU282HOT", 2025, [4,0]),
                new("IU282HOT", 2026, [1, 2, 3]),
                new("IU210HOT", 2027, [1, 2, 3,4]),

            ];

        return versions.Any(v => v.EiopaVersion == version && v.ValidYear == year && v.ValidQuarters.Contains(quarter));
    }

    private bool IsValidEiopaVersionDb()
    {
        // Use the same reporting category as the XBRL reference-date check.
        const string sql = """
            SELECT s.Taxonomy
            FROM dbo.SubmissionReferenceDate AS s
            JOIN dbo.Fund AS f ON f.Wave = s.Category
            WHERE f.FundId = @FundId AND s.ReferenceYear = @year AND s.Quarter = @quarter
            """;
        using var connection = new SqlConnection(_parameterData.SystemConnectionString);
        var taxonomy = connection.QuerySingleOrDefault<string>(sql, new
        {
            _parameterData.FundId,
            year = _parameterData.ApplicableYear,
            quarter = _parameterData.ApplicableQuarter
        });

        return string.Equals(taxonomy?.Trim(), _parameterData.EiopaVersion, StringComparison.OrdinalIgnoreCase);
    }
}
