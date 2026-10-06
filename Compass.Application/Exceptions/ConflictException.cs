namespace Compass.Application.Exceptions;

/// <summary>The request conflicts with the current state. The message is safe to return to API callers.</summary>
public sealed class ConflictException(string message) : Exception(message);
