namespace Shared.SQLFunctions;

using System.Data;
using Microsoft.Data.SqlClient;
using Shared.DataModels;

public partial class SqlFunctions
{
    public void BulkInsertYKeyFacts(int templateSheetId, IEnumerable<TemplateSheetFact> facts)
    {
        const int batchSize = 5000;
        using var keys = facts.GetEnumerator();
        if (!keys.MoveNext())
            return;

        using var batch = CreateKeyFactTable();
        using var connection = new SqlConnection(_parameterData.SystemConnectionString);
        connection.Open();
        // Disposing an uncommitted transaction rolls back every batch for this sheet.
        using var transaction = connection.BeginTransaction();
        const SqlBulkCopyOptions options = SqlBulkCopyOptions.CheckConstraints |
            SqlBulkCopyOptions.KeepNulls | SqlBulkCopyOptions.FireTriggers;
        using var writer = new SqlBulkCopy(connection, options, transaction)
        {
            DestinationTableName = "dbo.TemplateSheetFact",
            BatchSize = batchSize,
            BulkCopyTimeout = 120
        };
        foreach (DataColumn column in batch.Columns)
            writer.ColumnMappings.Add(column.ColumnName, column.ColumnName);

        try
        {
            do
            {
                var key = keys.Current;
                if (key.FieldOrigin != "K" || key.TemplateSheetId != templateSheetId)
                    throw new ArgumentException("Expected a Y key for the specified sheet.", nameof(facts));

                var dto = MapFactForInsert(key, isLooseFact: false);
                batch.Rows.Add(
                    dto.InstanceId, dto.TemplateSheetId, dto.Row, dto.Col, dto.Zet, dto.CellID,
                    dto.FieldOrigin, dto.TableID, dto.DataPointSignature, dto.Unit, dto.Decimals,
                    dto.NumericValue, dto.BooleanValue, dto.DateTimeValue, dto.TextValue, dto.DPS,
                    dto.IsRowKey, dto.IsShaded, dto.XBRLCode, dto.DataType, dto.DataPointSignatureFilled,
                    dto.InternalRow, dto.InternalCol, dto.DataTypeUse, dto.IsEmpty, dto.IsConversionError,
                    dto.ZetValues, dto.OpenRowSignature, dto.CurrencyDim, dto.MetricID, dto.ContextId,
                    dto.ContextNumberId, dto.RowSignature);

                if (batch.Rows.Count == batchSize)
                {
                    writer.WriteToServer(batch);
                    batch.Clear();
                }
            } while (keys.MoveNext());

            if (batch.Rows.Count > 0)
                writer.WriteToServer(batch);

            transaction.Commit();
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to insert Y keys for sheet {SheetId}", templateSheetId);
            throw;
        }
    }

    // Match the 33 insert columns, including database casing. SQL Server generates FactId.
    private static DataTable CreateKeyFactTable()
    {
        var table = new DataTable();
        table.Columns.Add("InstanceId", typeof(int));
        table.Columns.Add("TemplateSheetId", typeof(int));
        table.Columns.Add("Row", typeof(string));
        table.Columns.Add("Col", typeof(string));
        table.Columns.Add("Zet", typeof(string));
        table.Columns.Add("CellID", typeof(int));
        table.Columns.Add("FieldOrigin", typeof(string));
        table.Columns.Add("TableID", typeof(int));
        table.Columns.Add("DataPointSignature", typeof(string));
        table.Columns.Add("Unit", typeof(string));
        table.Columns.Add("Decimals", typeof(int));
        table.Columns.Add("NumericValue", typeof(decimal));
        table.Columns.Add("BooleanValue", typeof(bool));
        table.Columns.Add("DateTimeValue", typeof(DateTime));
        table.Columns.Add("TextValue", typeof(string));
        table.Columns.Add("DPS", typeof(string));
        table.Columns.Add("IsRowKey", typeof(bool));
        table.Columns.Add("IsShaded", typeof(bool));
        table.Columns.Add("XBRLCode", typeof(string));
        table.Columns.Add("DataType", typeof(string));
        table.Columns.Add("DataPointSignatureFilled", typeof(string));
        table.Columns.Add("InternalRow", typeof(int));
        table.Columns.Add("internalCol", typeof(int));
        table.Columns.Add("DataTypeUse", typeof(string));
        table.Columns.Add("IsEmpty", typeof(bool));
        table.Columns.Add("IsConversionError", typeof(bool));
        table.Columns.Add("ZetValues", typeof(string));
        table.Columns.Add("OpenRowSignature", typeof(string));
        table.Columns.Add("CurrencyDim", typeof(string));
        table.Columns.Add("MetricID", typeof(int));
        table.Columns.Add("contextId", typeof(string));
        table.Columns.Add("ContextNumberId", typeof(int));
        table.Columns.Add("RowSignature", typeof(string));
        return table;
    }
}
