namespace XbrlReader;

public sealed class XbrlValidationException(string message, Exception? innerException = null)
    : Exception(message, innerException);
