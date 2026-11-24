namespace ErgApp.Infrastructure.Persistence.Documents;

public sealed class InvalidWorkoutDocumentException : Exception
{
    public InvalidWorkoutDocumentException()
    {
    }

    public InvalidWorkoutDocumentException(string message)
        : base(message)
    {
    }

    public InvalidWorkoutDocumentException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
