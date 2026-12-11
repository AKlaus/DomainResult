namespace DomainResults.Common;

/// <summary>
///		Provides the validation messages of a result, keyed by member name
/// </summary>
public interface IValidationErrorsProvider
{
	/// <summary>
	///		Validation messages keyed by member name, empty for a result without validation results
	/// </summary>
	/// <remarks>
	///		A message without a member name has the key <see cref="string.Empty"/>. A message with several member names appears under each of them.
	/// </remarks>
	IReadOnlyDictionary<string, IReadOnlyCollection<string>> ValidationErrors { get; }
}
