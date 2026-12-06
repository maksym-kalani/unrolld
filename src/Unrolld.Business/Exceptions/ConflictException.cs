namespace Unrolld.Business.Exceptions;

public class ConflictException(string message, Exception? innerException = null) : Exception(message, innerException);
