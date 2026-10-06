namespace Compass.Application.Exceptions;

/// <summary>A requested resource does not exist. The message is safe to return to API callers.</summary>
public sealed class NotFoundException(string message) : Exception(message);
