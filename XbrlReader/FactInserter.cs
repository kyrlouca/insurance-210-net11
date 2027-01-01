namespace XbrlReader;

using Microsoft.Data.SqlClient;
using Serilog;
using Shared.DataModels;
using Shared.SQLFunctions;

// One instance per import, shared by source facts and duplicate cell facts.
public sealed class FactInserter(ISqlFunctions sql, ILogger logger)
{
    public int Attempted { get; private set; }
    public int Failed { get; private set; }

    public int? TryInsert(TemplateSheetFact fact, int? targetCellId = null)
    {
        Attempted++;
        try
        {
            return sql.CreateTemplateSheetFact(fact, isLooseFact: true);
        }
        catch (SqlException ex) when (IsRowError(ex))
        {
            Failed++;
            logger.Error(ex,
                "Document {DocumentId} skipped fact {XbrlCode} | Context {ContextId} | Target cell {CellId} | Signature {Signature}",
                fact.InstanceId, fact.XBRLCode, fact.ContextId, targetCellId, fact.DataPointSignature);
            return null;
        }
    }

    internal int CellUpdates { get; private set; }
    internal int FailedCellUpdates { get; private set; }

    internal void RecordCellUpdate(bool succeeded)
    {
        CellUpdates++;
        if (!succeeded)
            FailedCellUpdates++;
    }

    internal static bool IsRowError(SqlException exception)
    {
        var rowError = false;
        foreach (SqlError error in exception.Errors)
        {
            // SQL Server can append "The statement has been terminated".
            if (error.Number == 3621)
                continue;

            // Conversion, null/constraint violations, duplicate keys, overflow and truncation.
            if (error.Class >= 20 || error.Number is not
                (241 or 242 or 245 or 515 or 547 or 2601 or 2627 or 2628 or 8114 or 8115 or 8152))
                return false;

            rowError = true;
        }
        return rowError;
    }
}
