namespace Compass.Dbn.Documents.Validation;

public sealed record DbnDocumentValidationResult(IReadOnlyList<DbnDocumentValidationError> Errors)
{
    public static DbnDocumentValidationResult Valid { get; } = new([]);

    public bool IsValid => Errors.Count == 0;
}
