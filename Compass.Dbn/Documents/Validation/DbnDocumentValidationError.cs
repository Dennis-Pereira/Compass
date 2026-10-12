namespace Compass.Dbn.Documents.Validation;

/// <summary>
/// One validation failure. Messages name the rule and location but never echo submitted values (which may be
/// business or personal data) and never contain exception details.
/// </summary>
public sealed record DbnDocumentValidationError(DbnDocumentValidationLayer Layer, string Code, string Message, string? Location);
