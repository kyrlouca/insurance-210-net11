namespace XbrlReader;
using Dapper;
using Microsoft.Data.SqlClient;
using System.Diagnostics;
using System;
using System.Collections.Generic;
using System.Linq;
using Serilog;
using Shared.GeneralUtils;
using Shared.Various;
using Shared.SharedHost;

using Shared.SpecialRoutines;
using Shared.HostParameters;
using Shared.DataModels;
using Shared.SQLFunctions;


public partial class FactsDecorator(
    IParameterHandler getParameters,
    ILogger logger,
    ISqlFunctions sqlFunctions) : IFactsDecorator
{    
    //_testingTableId = 69; //"S.06.02.01.01"
    
    private int _testingTableId = 0;

    private readonly IParameterHandler _parameterHandler = getParameters;
    ParameterData _parameterData = new();
    private readonly ILogger _logger = logger;
    private readonly ISqlFunctions _SqlFunctions = sqlFunctions;
    private int _documentId = 0;
    
    private DocInstance _document = new();


    
    public int _moduleId = 0;
    
    public List<MTable> ModuleTables { get; private set; } = new List<MTable>();


    record SheetInfoType(int TableId, int TemplateSheetId, string SheetCode, string SheetCodeZet, string SheetName);

    // Assign matching facts to sheets for each filing and generate Y keys for open rows.
    // MissingFieldException S.6.0 tables
    public int DecorateFactsAndAssignToSheets(int documentId, List<string> filings, FactInserter inserter)
    {
        //fack99 decorate
        var total = Stopwatch.StartNew();
        var log = _logger.ForContext("DocumentId", documentId);
        log.Information("Starting decoration for document {DocumentId}", documentId);
        _documentId = documentId;
        //_filings = filings;
        _parameterData = _parameterHandler.GetParameterData();

        var document = _SqlFunctions.SelectDocInstance(documentId);
        if (document is null)
        {
            var message = $"Cannot find DocInstance for: docId:{_documentId}, fundId:{_parameterData.FundId} year:{_parameterData.ApplicableYear} quarter:{_parameterData.ApplicableQuarter} ";
            log.Error("{DocumentError}", message);
            return 1;
        }
        _document = document;
        
        _moduleId = _document.ModuleId;

        ////////////////////////////////////////////////////////////////////
        var stage = Stopwatch.StartNew();

        ////////// Cleanup if you want to omit the loading of facts from the XBRL
        var deletedSheets = DeleteExistingSheets();
        log.Information("Deleted {SheetCount} existing sheets in {CleanupMs:N1} ms", deletedSheets, stage.Elapsed.TotalMilliseconds);
        stage.Restart();

        //ModuleTablesFiled = GetFiledModuleTables();
        ModuleTables = _SqlFunctions.SelectTablesInModule280(_moduleId)
            .Where(tab => tab.TableCode.StartsWith("S"))
            .OrderBy(tab => tab.TableCode)
            .ToList();


        if (filings.Count > 0)
        {
            ModuleTables = ModuleTables.Where(table => filings.Contains(table.XbrlFilingIndicatorCode)).ToList();
        }

        // REVIEW: This assignment is immediately overwritten.
        _testingTableId = 0;
        // REVIEW: This second reset also forces the development filter below to stay off.
        _testingTableId = 0;
        // REVIEW: The preceding reset prevents this filter from running.
        if (_parameterData.IsDevelop && _testingTableId > 0)
        {
            ModuleTables = ModuleTables.Where(mt => mt.TableID == _testingTableId).ToList();
        }
        // REVIEW: The constant comparison disables this entire development block.
        if (_parameterData.IsDevelop && 1 == 2)
        {
            var tlist = new[] { 175 };
            ModuleTables = ModuleTables.Where(mt => tlist.Contains(mt.TableID)).ToList();
        }

        
        log.Information("Selected {TableCount} module tables in {ModuleMs:N1} ms", ModuleTables.Count, stage.Elapsed.TotalMilliseconds);
        foreach (var table in ModuleTables)
        {
            var tableTimer = Stopwatch.StartNew();
            var tableLog = log.ForContext("TableId", table.TableID).ForContext("TableCode", table.TableCode);
            //tableLog.Information("Processing {TableCode} (ID {TableId})", table.TableCode, table.TableID);

            table.IsOpenTable = _SqlFunctions.IsOpenTable(table.TableID);

            //*********** Select the facts for a template and update their tableId, zetvalues, RowSignatures and currencyDimValue
            //UPDATE their row and col (from the corresponding cell which has the row and col in 2.8 )     and Signature       
            var tableFactsCount = UpdateTableFactsWithCellRowCols(table, tableLog, inserter);
            if (tableFactsCount == 0)
            {
                tableLog.Information("{TableCode} had no successfully assigned facts after {TableMs:N1} ms", table.TableCode, tableTimer.Elapsed.TotalMilliseconds);
                continue;
            }
            stage.Restart();
            //*********** Create one  sheet per zet             
            //fact.ZetValues is a string concatenating the Facts' zet dims
            //facts with the same zet values(concatenated as a string) should be assigned to the same sheet
            var zetValues = GetDistinctZetValues(table.TableID);



            List<SheetInfoType> sheetsInfo = CreateSheetForEachZet(table, zetValues);
            
            foreach (var sheet in sheetsInfo)
            {
                var zets = sheet.SheetCodeZet.Split("|");
                var zetsList = zets.Where(z => !string.IsNullOrWhiteSpace(z));
                foreach (var zet in zetsList)
                {
                    var dimDom= DimDom.GetParts(zet);
                    var dim = _SqlFunctions.SelectMDimension(dimDom.Dim);
                    if (dim is null)
                    {
                        continue;
                    }
                    var member = _SqlFunctions.SelectMMember(dimDom.DomAndValXbrlCode);
                    if (member is null)
                    {
                        continue;
                    }
                    var domain = _SqlFunctions.SelectMDomain(member.DomainID);
                    if (domain is null)
                    {
                        continue;
                    }                    

                    var sheetZet = new TemplateSheetInstanceDimDataModel()
                    {
                        TemplateSheetId = sheet.TemplateSheetId,
                        MemberId = member.MemberID,
                        MemberLabel = member.MemberLabel,
                        MemberXBRLCode = member.MemberXBRLCode,
                        DomainCode = domain.DomainCode ?? "",
                        DomainLabel = domain.DomainLabel ?? "",
                        DimensionCode = dim.DimensionCode ?? "",
                        DimensionLabel = dim.DimensionLabel ?? ""
                    };
                    
                    var cnt= _SqlFunctions.CreateTemplateSheetDim(sheetZet);
                }
            }
            var creationMs = stage.Elapsed.TotalMilliseconds;
            stage.Restart();



            //*********** Assign facts to sheets and update fact row, col, etc
            foreach (var sheetInfo in sheetsInfo)
            {
                AssignFactsToSheet280(table.TableID, sheetInfo);
            }
            var assignmentMs = stage.Elapsed.TotalMilliseconds;
            stage.Restart();
            //**********  if the table is open, update the rows
            if (table.IsOpenTable)
            {
                UpdateRowsForOpenTable(table.TableID);
            }

            var rowsMs = stage.Elapsed.TotalMilliseconds;
            stage.Restart();
            CreateYFactsForOpenTable280(sheetsInfo);
            tableLog.Information(
                "{TableCode} - {TableId}: {SheetCount} sheets time: {TableSeconds:N3} s",
                table.TableCode, table.TableID, sheetsInfo.Count, tableTimer.Elapsed.TotalSeconds);

        }
        //***********  update foreing keys
        stage.Restart();
        UpdateForeignKeysOfChildTablesNN();

        log.Information("Document {DocumentId} decoration finished in {TotalSeconds:N3} s including {ForeignKeyMs:N1} ms for foreign keys",
            documentId, total.Elapsed.TotalSeconds, stage.Elapsed.TotalMilliseconds);
        return 0;

    }

    
    
    private List<string> GetDistinctZetValues(int tableId)
    {
        using var connectionInsurance = new SqlConnection(_parameterData.SystemConnectionString);
        const string sqlSelect = "select distinct ZetValues from TemplateSheetFact where InstanceId=@_documentId and TableID=@tableId";
        var zetValues = connectionInsurance.Query<string>(sqlSelect, new { _documentId, tableId }).ToList();
        return zetValues;
    }

    private void UpdateRowsForOpenTable(int tableId)
    {
        const string sql = """
            ;WITH RankedFacts AS (
                SELECT [Row], DENSE_RANK() OVER (
                    PARTITION BY TemplateSheetId ORDER BY RowSignature
                ) AS RowNumber
                FROM dbo.TemplateSheetFact
                WHERE InstanceId = @DocumentId AND TableID = @TableId
                  AND TemplateSheetId IS NOT NULL AND DATALENGTH(RowSignature) > 0
            )
            UPDATE RankedFacts
            SET [Row] = CONCAT('R', CASE WHEN RowNumber < 10000
                THEN RIGHT('0000' + CONVERT(varchar(20), RowNumber), 4)
                ELSE CONVERT(varchar(20), RowNumber) END);

            SELECT s.TemplateSheetId
            FROM dbo.TemplateSheetInstance AS s
            WHERE s.InstanceId = @DocumentId AND s.TableID = @TableId
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.TemplateSheetFact AS f
                  WHERE f.TemplateSheetId = s.TemplateSheetId
                    AND f.InstanceId = @DocumentId AND f.TableID = @TableId
                    AND DATALENGTH(f.RowSignature) > 0
              );
            """;

        using var connection = new SqlConnection(_parameterData.SystemConnectionString);
        var emptySheets = connection.Query<int>(sql, new { DocumentId = _documentId, TableId = tableId });
        foreach (var sheetId in emptySheets)
            _logger.Warning("No row signatures for sheet {SheetId}", sheetId);
    }

    private int DeleteExistingSheets()
    {
        using var connectionInsurance = new SqlConnection(_parameterData.SystemConnectionString);

        const string sqlFacts = "update TemplateSheetFact set TemplateSheetId=null,cellId=0 where InstanceId =@_documentId and TemplateSheetId is not null";
        const string sqlSheets = "delete  from TemplateSheetInstance where InstanceId = @_documentId";
        const string sqlKeyFacts = "delete from TemplateSheetFact  where InstanceId =@_documentId and (fieldOrigin='K' OR fieldOrigin='D')";

        var factsReset = connectionInsurance.Execute(sqlFacts, new { _documentId });
        var sheetsDeleted = connectionInsurance.Execute(sqlSheets, new { _documentId });
        var generatedFactsDeleted = connectionInsurance.Execute(sqlKeyFacts, new { _documentId });

        _logger.Information(
            "Document {DocumentId}: reset {FactsReset} facts, deleted {SheetsDeleted} sheets and {GeneratedFactsDeleted} generated facts",
            _documentId, factsReset, sheetsDeleted, generatedFactsDeleted);

        return sheetsDeleted;
    }

    private List<SheetInfoType> CreateSheetForEachZet(MTable? table, List<string> FactZetValuesList)
    {
        //all the facts assigned to the sheet will have the same Zet values (except for county/currency)
        //concatenate the zets and assign it to SheetZetCode

        if (table == null)
        {
            return new List<SheetInfoType>();
        }
        var sheetInfo = new List<SheetInfoType>();

        //create sheets for each template due to page zets (more than one)
        //the tabsheetname will be used to group sheets togther in merge
        var zetCount = 1;
        foreach (var FactZetValue in FactZetValuesList)
        {

            var sheetCode = string.IsNullOrEmpty(FactZetValue)
                    ? table.TableCode
                    : $"{table.TableCode}__{FactZetValue}";

            var sheetName = $"{table.TableCode}__{zetCount:d2}";

            TemplateSheetInstance sheet;
            try
            {
                sheet = _SqlFunctions.CreateTemplateSheet(_documentId, sheetCode, FactZetValue, sheetName, FactZetValue, table);
            }
            catch (SqlException ex)
            {
                throw new InvalidOperationException($"Failed to create sheet '{sheetCode}' for table '{table.TableCode}' in document {_documentId}.", ex);
            }

            _logger.Debug("Created sheet {SheetName} with ID {SheetId}", sheetName, sheet.TemplateSheetId);
            sheetInfo.Add(new SheetInfoType(sheet.TableID, sheet.TemplateSheetId, sheetCode, FactZetValue, sheetName));
            zetCount++;
        }

        return sheetInfo;
    }


    private sealed record YKeyDefinition(int OrdinateId, string Col, string Dimension, int? DefaultMemberId)
    {
        public static YKeyDefinition FromOrdinate(TableAxisOrdinateInfoModel ordinate) =>
            new(ordinate.OrdinateID, ordinate.Col, DimDom.GetParts(ordinate.Signature).Dim,
                ordinate.OptionalKey ? CellDim.ParseHierarchy(ordinate.Signature).HierarchyDefaultMember : null);
    }

    private int CreateYFactsForOpenTable280(List<SheetInfoType> sheetsInfo)
    {
        var defaultLabels = new Dictionary<int, string>();

        string GetDefaultLabel(int memberId)
        {
            if (!defaultLabels.TryGetValue(memberId, out var label))
            {
                label = _SqlFunctions.SelectMMember(memberId)?.MemberLabel ?? "";
                defaultLabels.Add(memberId, label);
            }
            return label;
        }

        foreach (var sheetInfo in sheetsInfo)
        {
            var keys = _SqlFunctions.SelectTableAxisOrdinateInfo(sheetInfo.TableId)
                .Where(ord => ord.AxisOrientation == "Y" && (ord.IsRowKey || ord.OptionalKey) && ord.IsOpenAxis)
                .Select(YKeyDefinition.FromOrdinate)
                .ToList();

            if (keys.Count == 0)
                continue;

            var data = _SqlFunctions.LoadSheetRowData(_documentId, sheetInfo.TemplateSheetId);
            var keyFacts = data.Facts.SelectMany(fact =>
                CreateYFactsForRow280(fact, data.ContextLines[fact.ContextNumberId], keys, GetDefaultLabel));
            _SqlFunctions.BulkInsertYKeyFacts(sheetInfo.TemplateSheetId, keyFacts);
        }
        return 1;
    }

    private static IEnumerable<TemplateSheetFact> CreateYFactsForRow280(
        TemplateSheetFact rowFact,
        IEnumerable<ContextLine> contextLines,
        List<YKeyDefinition> keys,
        Func<int, string> getDefaultLabel)
    {
        foreach (var key in keys)
        {
            var line = contextLines.FirstOrDefault(cl => cl.Dimension == key.Dimension);
            if (line is null)
            {
                if (key.DefaultMemberId is not int memberId)
                    throw new Exception($"Ordinate is NULL and it is NOT optional: ordinateId:{key.OrdinateId} ");

                yield return TemplateSheetFact.CreateKeyFact(rowFact, key.Col, getDefaultLabel(memberId), true);
                continue;
            }

            var textValue = line.IsNil ? "" : line.IsExplicit ? line.Signature : line.DomainValue;
            var isEmpty = key.DefaultMemberId.HasValue && line.DomainValue.Trim() == "None";
            yield return TemplateSheetFact.CreateKeyFact(rowFact, key.Col, textValue, isEmpty);
        }
    }


    private int UpdateTableFactsWithCellRowCols(MTable table, ILogger tableLog, FactInserter inserter)
    {
        //****
        //each table has tablecells (with row and col)
        //select the facts which match each cell signature (zdims,ydims,and xbrlcode)
        //assign them  the row(if closed), col of the cell
        //fact dims are found on their contexts (but they do not have row or column)
        //y and z dims are found on the table axis ordinates OR on the table itself 
        var metadata = Stopwatch.StartNew();
        var exact = new Stopwatch();
        var wildcard = new Stopwatch();
        var duplicates = new Stopwatch();
        var signatures = new Stopwatch();
        var updates = new Stopwatch();
        var count = 0;
        var tableCells = _SqlFunctions.SelectTableCells(table.TableID);
        var allTableDims = _SqlFunctions.SelectTableAxisOrdinateInfo(table.TableID);

        var yDims = allTableDims
           .Where(ord => ord.AxisOrientation == "Y" && (ord.IsRowKey || ord.OptionalKey) && ord.IsOpenAxis)
           .Select(dd => DimDom.GetParts(dd.Signature).Dim).ToHashSet(StringComparer.Ordinal);

        var zDims = allTableDims
            .Where(ord => ord.AxisOrientation == "Z")
            .Select(dd => DimDom.GetParts(dd.Signature).Dim).ToHashSet(StringComparer.Ordinal);

        var dimensions = new TableDimensions(yDims, zDims);

        //*********************************************************************************
        //for each cell of this table, select the fact and update the talbeId,zet, and row/col        
        tableCells = tableCells.Where(cell => !string.IsNullOrEmpty(cell.DatapointSignature)).ToList();
        metadata.Stop();
        foreach (var tableCell in tableCells)
        {
            var cellSignature = tableCell.DatapointSignature;

            var cellRowCol = DimUtils.ParseCellRowColNew(tableCell.BusinessCode);
            if (!cellRowCol.IsValid)
            {
                var cellMessage = $"Invalid MTableCell :cellId:{tableCell.CellID} , businessCode:{tableCell.BusinessCode}";
                _logger.Error(cellMessage);
                throw new Exception(cellMessage);                
            }

            //*******************************************************
            //The most important Procedure is to select the FACT which are associated with the cell
            //depending on the cell's dims (explicit  dims, wild dims, optional dims)                
            //the fact's dims are on the context line . I still use fact.Signature which may have to change
            //Some facts may be associated with two cells. In this case, create a new fact
            //*******************************************************
            var criteria = CellMatchCriteria.Parse(cellSignature);
            var matching = criteria.HasWildcard ? wildcard : exact;
            matching.Start();
            var cellFacts = _SqlFunctions.SelectFactsForCell(_documentId, criteria);
            matching.Stop();
            
            foreach (var cellFact in cellFacts)
            {

                if (cellFact.TableID > 0)
                {
                    //this fact is already assigned to another table (two cells with same signature)
                    //therefore create a new fact and assign it to this table (factId= newFactId)
                    duplicates.Start();
                    cellFact!.FieldOrigin = "D";
                    var duplicateId = inserter.TryInsert(cellFact, tableCell.CellID);
                    duplicates.Stop();
                    if (duplicateId is not int newFactId)
                        continue;

                    cellFact.FactId = newFactId;
                }


                signatures.Start();
                cellFact.AssignDimensionSignatures(dimensions);
                signatures.Stop();
                cellFact.TableID = table.TableID;
                cellFact.Col = cellRowCol.Col;
                cellFact.Row = cellRowCol.Row;
                cellFact.CellID = tableCell.CellID;
                updates.Start();
                var succeeded = UpdateCellFact(cellFact);
                updates.Stop();
                inserter.RecordCellUpdate(succeeded);
                if (!succeeded)
                    continue;

                count++;
                Console.Write(".");
            }
            //tableFacts.AddRange(cellFacts);
        }
        //tableLog.Information(
        //    "{TableCode} {CellCount} cells | ms: meta {MetadataMs:N0} exact {ExactMs:N0} wild {WildcardMs:N0} dup {DuplicateMs:N0}",
        //    table.TableCode, tableCells.Count, metadata.Elapsed.TotalMilliseconds,
        //    exact.Elapsed.TotalMilliseconds, wildcard.Elapsed.TotalMilliseconds, duplicates.Elapsed.TotalMilliseconds);
        if (count > 0)
            Console.WriteLine();

        return count;
    }

    private bool UpdateCellFact(TemplateSheetFact fact)
    {
        using var connectionInsurance = new SqlConnection(_parameterData.SystemConnectionString);
        const string sqlUpdate = """
            UPDATE dbo.TemplateSheetFact
            SET TableID = @TableID, RowSignature = @RowSignature, ZetValues = @ZetValues,
                CurrencyDim = @CurrencyDim, Col = @Col, [Row] = @Row, CellID = @CellID
            WHERE FactId = @FactId;
            SELECT @@ROWCOUNT;
            """;

        try
        {
            if (connectionInsurance.QuerySingle<int>(sqlUpdate, fact) == 1)
                return true;

            _logger.Error("No fact updated for document {DocumentId}, fact {FactId}, table {TableId}, row {Row}, column {Col}",
                _documentId, fact.FactId, fact.TableID, fact.Row, fact.Col);
            return false;
        }
        catch (SqlException ex) when (FactInserter.IsRowError(ex))
        {
            _logger.Error(ex, "Failed cell update for document {DocumentId}, fact {FactId}, table {TableId}, row {Row}, column {Col}",
                _documentId, fact.FactId, fact.TableID, fact.Row, fact.Col);
            return false;
        }
    }

    private int AssignFactsToSheet280(int tableId, SheetInfoType sh)
    {
        using var connection = new SqlConnection(_parameterData.SystemConnectionString);

        const string sql = """
            UPDATE TemplateSheetFact
            SET
                TemplateSheetId = @TemplateSheetId
            WHERE
                InstanceId = @DocumentId
                AND TableID = @TableId
                AND ZetValues = @ZetValues
                AND TemplateSheetId IS NULL
            """;

        return connection.Execute(sql, new
        {
            TemplateSheetId = sh.TemplateSheetId,
            DocumentId = _documentId,
            TableId = tableId,
            ZetValues = sh.SheetCodeZet
        });
    }


    

    
    private int AssignFactToSheet(int factId, int templateSheetId, int cellId, string zet, string row, string col, string rowSignature, string zetValues, string currencyDim)
    {
        //zetvalues has all the zet and zet has the zet for currency or country which do NOT change page

        using var connectionInsurance = new SqlConnection(_parameterData.SystemConnectionString);
        const string sqlUpdateFact = """
            UPDATE TemplateSheetFact
            SET
              TemplateSheetId=@TemplateSheetId, cellId=@cellId, Zet=@zet, Row= @row, Col=@col, RowSignature= @rowSignature,zetValues=@zetValues ,CurrencyDim=@CurrencyDim
            WHERE
              FactId= @FactId AND TemplateSheetId IS NULL
            """;
        var x = connectionInsurance.Execute(sqlUpdateFact, new { factId, templateSheetId, cellId, zet, row, col, rowSignature, zetValues, currencyDim });
        return x;
    }


    private void UpdateForeignKeysOfChildTablesNN()
    {
        //we need to update sheets with the SAME zet.
        //the ZET is on the sheet but it can also be on the fact

        using var connectionLocal = new SqlConnection(_parameterData.SystemConnectionString);
        using var connectionEiopa = new SqlConnection(_parameterData.EiopaConnectionString);

        const string sqlKyrTables = "select * from mTableKyrKeys tk where tk.FK_TableCode is not null";
        var kyrTables = connectionEiopa.Query<MTableKyrKeys>(sqlKyrTables);//S.06.02.01.01       
        
        foreach (var kyrTable in kyrTables)
        {
            var childSheets = _SqlFunctions.SelectTemplateSheetByTableCodeAllZets(_documentId, kyrTable.TableCode);
            foreach (var childSeet in childSheets)
            {
                var masterSheet = _SqlFunctions.SelectTemplateSheetBySheetCodeZet(_documentId, kyrTable.FK_TableCode, childSeet.SheetCodeZet); //master is S.06.02
                if (masterSheet is null)
                {
                    continue;
                }
                _logger.Debug("Updating foreign keys for {SheetName}", masterSheet.SheetTabName);
                var masterFacts = _SqlFunctions.SelectFactsByCol(_documentId, kyrTable.FK_TableCode, childSeet.SheetCodeZet, kyrTable.FK_TableCol);
                //find the single fact in each row  to get the Foreign key value 'ISIN/CAN...'
                var childFactsWithForeignKey = _SqlFunctions.SelectFactsByCol(_documentId, kyrTable.TableCode, childSeet.SheetCodeZet, kyrTable.TableCol);
                foreach (var childRowKeyFact in childFactsWithForeignKey)
                {
                    //one fact in each row has the key also present in the master table
                    //find the fact in the master table                     
                    var masterFact = masterFacts.FirstOrDefault(fct => fct.TextValue.Trim().Equals(childRowKeyFact.TextValue.Trim()));
                    if (masterFact is null)
                    {                        
                        _logger.Error($"Could NOT find Master fact for :{childRowKeyFact.TextValue}");
                        continue;
                    }

                    const string sqlUpdCHildFacts = """
                        update TemplateSheetFact set RowForeign = @RowForeign
                        where InstanceId= @documentId and TemplateSheetId=@TemplateSheetId and Row=@Row;
                        """;

                    connectionLocal.Execute(sqlUpdCHildFacts, new { documentId = _documentId, TemplateSheetId = childSeet.TemplateSheetId, Row = childRowKeyFact.Row, RowForeign = masterFact.Row });
                }
            }






        }

    }


}
