namespace Shared.SQLFunctions;

using Dapper;
using Microsoft.Data.SqlClient;

public partial class SqlFunctions
{
    public int CreateCombinedFacts(int documentId, int sheetId)
    {
        const string copyChildFacts = """
            INSERT INTO dbo.TemplateSheetFact
                (InstanceId, TemplateSheetId, [Row], RowForeign, Col, TextValue, NumericValue, DateTimeValue, CurrencyDim)
            SELECT f.InstanceId, @sheetId, f.[Row], f.RowForeign, f.Col, f.TextValue, f.NumericValue, f.DateTimeValue, ''
            FROM dbo.TemplateSheetFact f
            JOIN dbo.TemplateSheetInstance s ON s.TemplateSheetId = f.TemplateSheetId AND s.InstanceId = f.InstanceId
            WHERE s.InstanceId = @documentId AND s.TableCode = 'S.06.02.01.01' AND f.[Row] <> '';
            """;

        // Each source table has one sheet per document. Join each child key to its master facts only once.
        const string copyRelatedFacts = """
            WITH ChildKeys AS (
                SELECT f.InstanceId, f.[Row], f.RowForeign
                FROM dbo.TemplateSheetFact f
                JOIN dbo.TemplateSheetInstance s ON s.TemplateSheetId = f.TemplateSheetId AND s.InstanceId = f.InstanceId
                WHERE s.InstanceId = @documentId AND s.TableCode = 'S.06.02.01.01'
                  AND f.Col = 'C0001' AND f.[Row] <> ''
            ),
            MasterFacts AS (
                SELECT f.InstanceId, f.[Row], f.Col, f.TextValue, f.NumericValue, f.DateTimeValue
                FROM dbo.TemplateSheetFact f
                JOIN dbo.TemplateSheetInstance s ON s.TemplateSheetId = f.TemplateSheetId AND s.InstanceId = f.InstanceId
                WHERE s.InstanceId = @documentId AND s.TableCode = 'S.06.02.01.02'
            )
            INSERT INTO dbo.TemplateSheetFact
                (InstanceId, TemplateSheetId, [Row], Col, TextValue, NumericValue, DateTimeValue, CurrencyDim)
            SELECT c.InstanceId, @sheetId, c.[Row], COALESCE(m.Col, 'CXXXX'), m.TextValue, m.NumericValue, m.DateTimeValue, ''
            FROM ChildKeys c
            LEFT JOIN MasterFacts m ON m.InstanceId = c.InstanceId AND m.[Row] = c.RowForeign;
            """;

        using var connection = new SqlConnection(_parameterData.SystemConnectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction();
        var parameters = new { documentId, sheetId };
        var childCount = connection.Execute(copyChildFacts, parameters, transaction, commandTimeout: 120);
        var relatedCount = connection.Execute(copyRelatedFacts, parameters, transaction, commandTimeout: 120);
        transaction.Commit();
        return childCount + relatedCount;
    }
}
