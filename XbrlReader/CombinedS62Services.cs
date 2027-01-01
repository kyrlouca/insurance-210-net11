using Microsoft.Data.SqlClient;
using Shared.DataModels;
using Shared.SQLFunctions;

namespace XbrlReader;

public class CombinedS62Services(ISqlFunctions sqlFunctions) : ICombinedS62Services
{
    private readonly ISqlFunctions _SqlFunctions = sqlFunctions;
    const int combinedTabelId = 100001;
    const string combinedTableCode = "S.06.02.01.99";

    public int CreateCombinedSheetOnly(int documentId)
    {
        //a new sheet will be created -- tableId=100001,tableCode="S.06.02.01.99"

        var sheet = _SqlFunctions.SelectTemplateSheetsByTableId(documentId, combinedTabelId).FirstOrDefault();
        if (sheet != null)
        {
            _SqlFunctions.DeleteFactsTemplateSheet(sheet.TemplateSheetId);
            var y = _SqlFunctions.DeleteTemplateSheet(sheet.TemplateSheetId);
        }

        var newSheet = new TemplateSheetInstanceDataModel()
        {
            InstanceId = documentId,
            TableID = combinedTabelId,
            TableCode = combinedTableCode,
            SheetCode = combinedTableCode,
            SheetCodeZet = combinedTableCode,
            DateCreated = DateTime.Now,
            IsOpenTable = true,
        };
        int sheetId;
        try
        {
            sheetId = _SqlFunctions.CreateTemplateSheet(newSheet);
        }
        catch (SqlException ex)
        {
            throw new InvalidOperationException($"Failed to create combined sheet '{combinedTableCode}' for document {documentId}.", ex);
        }

        Console.WriteLine($"Sheet Created:{sheetId} sheetcode:{combinedTableCode}");
        return sheetId;
    }

    public int CreateCombinedFacts(int documentId, int sheetId)
    {
        try
        {
            return _SqlFunctions.CreateCombinedFacts(documentId, sheetId);
        }
        catch (SqlException ex)
        {
            throw new InvalidOperationException($"Failed to create combined facts for sheet {sheetId}, document {documentId}.", ex);
        }
    }

    public int K_UpdateDocumentForeignKeys(int documentId)
    {
        Console.WriteLine($"---------- DocumentID:{documentId}");
        var kyrTables = _SqlFunctions.K_SelectKyrTables()
            .Where(k => k.TableCode.Trim() == "S.06.02.01.01")
            .Where(k => k.FK_TableCode.Trim() == "S.06.02.01.02")
            .ToList();
        var sheets = _SqlFunctions.SelectTemplateSheets(documentId);
        foreach (var kyrTable in kyrTables)
        {
            var mainSheet = sheets.FirstOrDefault(sheet => sheet.TableCode.Trim() == kyrTable.TableCode.Trim());
            var relatedSheet = sheets.FirstOrDefault(sheet => sheet.TableCode.Trim() == kyrTable.FK_TableCode.Trim());
            if (mainSheet is null || relatedSheet is null)
            {
                continue;
            }

            Console.WriteLine($"sheet:{mainSheet.SheetCode}");
            //find the fact in each row, with Column = mainCol
            var mainKeyRowFacts = _SqlFunctions.K_SelectFactsByCol(documentId, mainSheet.TableCode, kyrTable.TableCol.Trim());
            //find the fact in each row, with column =fk_Col
            var total = 0;
            var relatedRowFacts = _SqlFunctions.K_SelectFactsByCol(documentId, relatedSheet?.TableCode ?? "", kyrTable.FK_TableCol.Trim());
            foreach (var mainRowFact in mainKeyRowFacts)
            {

                var relatedFact = relatedRowFacts.FirstOrDefault(fact => fact.TextValue.Trim() == mainRowFact.TextValue.Trim());

                if (relatedFact is not null)
                {
                    //update all main facts in this row with FK_ROW
                    var relatedRow = relatedFact.Row;
                    if (relatedRow is not null)
                    {
                        Console.Write(".");
                        var count = _SqlFunctions.K_UpdateForeignKeys(mainRowFact.TemplateSheetId, mainRowFact.Row, relatedRow);
                        total += count;
                    }
                }

            }
            Console.WriteLine($"Updated Facts:{total}");


        }


        //272

        return 0;
    }
}
