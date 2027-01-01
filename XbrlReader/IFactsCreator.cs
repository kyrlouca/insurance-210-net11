using Shared.DataModels;
using System.Xml.Linq;

namespace XbrlReader;

public sealed record ValidatedXbrlDocument(XElement Root, DocInstance Instance);

public interface IFactsCreator
{
    (bool success, string message) HandleExistingDocuments();
    ValidatedXbrlDocument ReadAndValidateDocument();
    List<string> CreateLooseFacts(int documentId, ValidatedXbrlDocument document, FactInserter inserter);
}
