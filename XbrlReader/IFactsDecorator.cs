using Shared.DataModels;

namespace XbrlReader
{
    public interface IFactsDecorator
    {
                List<MTable> ModuleTables { get; }


        int DecorateFactsAndAssignToSheets(int documentId, List<string> filings, FactInserter inserter);
        
    }
}