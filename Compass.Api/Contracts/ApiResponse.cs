namespace Compass.Api.Contracts;

/// <summary>Standard envelope for every Compass API response. HTTP status codes still carry the outcome.</summary>
public sealed class ApiResponse<T>
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? Exception { get; init; }
    public T? Data { get; init; }

    public static ApiResponse<T> Ok(T? data, string message = "Operation completed successfully.") =>
        new() { Success = true, Message = message, Data = data };

    public static ApiResponse<T> Fail(string message = "Operation failed.", T? data = default) =>
        new() { Success = false, Message = message, Data = data };
}
