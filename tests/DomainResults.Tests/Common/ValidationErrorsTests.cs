using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;

using DomainResults.Common;
using DomainResults.Common.Exceptions;

using Xunit;

namespace DomainResults.Tests.Common;

public class ValidationErrorsTests
{
	[Theory]
	[MemberData(nameof(ValidationResultCases))]
	public void Failed_ValidationResults_KeysMessagesByMember(ValidationResult[] validationResults, Dictionary<string, string[]> expectedValidationErrors, string[] expectedErrors)
	{
		// GIVEN validation results
		// WHEN a failed result is created from them
		var domainResult = DomainResult.Failed(validationResults);

		// THEN the messages are keyed by member
		Assert.Equal(DomainOperationStatus.Failed, domainResult.Status);
		Assert.Equal(expectedValidationErrors, ReadValidationErrors(domainResult));
		// and the errors keep the member names in brackets
		Assert.Equal(expectedErrors, domainResult.Errors);
	}
	public static TheoryData<ValidationResult[], Dictionary<string, string[]>, string[]> ValidationResultCases => new()
		{
			// One member, two members, and no member, which has the empty key
			{
				[new ValidationResult("1", ["a"]), new ValidationResult("2", ["a", "b"]), new ValidationResult("3")],
				new Dictionary<string, string[]> { ["a"] = ["1", "2"], ["b"] = ["2"], [""] = ["3"] },
				["1 (a)", "2 (a, b)", "3"]
			},
			// A null message and a null member name become empty text
			{
				[new ValidationResult(null), new ValidationResult("2", [null!])],
				new Dictionary<string, string[]> { [""] = ["", "2"] },
				["", "2 ()"]
			}
		};

	[Fact]
	public void Failed_Messages_HasNoValidationErrors()
	{
		// GIVEN a failed result with messages only
		var domainResult = DomainResult.Failed(["1", "2"]);

		// WHEN the validation errors are read
		var validationErrors = ReadValidationErrors(domainResult);

		// THEN there are none
		Assert.Empty(validationErrors);
	}

	[Theory]
	[MemberData(nameof(ConversionCases))]
	[SuppressMessage("Usage", "xUnit1026:Theory methods should use all of their parameters", Justification = "The conversion names the test case")]
	public void Conversion_Result_KeepsValidationErrors(string conversion, Func<IDomainResultBase> convertFunc, Dictionary<string, string[]> expectedValidationErrors)
	{
		// GIVEN a result, with or without validation errors
		// WHEN the conversion wraps or copies it
		var converted = convertFunc();

		// THEN the new result has the validation errors of the original
		Assert.Equal(expectedValidationErrors, ReadValidationErrors(converted));
	}
	public static TheoryData<string, Func<IDomainResultBase>, Dictionary<string, string[]>> ConversionCases => new()
		{
			{ "DomainResult<T>.Deconstruct()",				() => DeconstructedDetails(DomainResult.Failed<int>(ValidationResults)),	ExpectedValidationErrors },
			{ "IDomainResult<T>.Deconstruct()",				() => DeconstructedDetails(new ConsumerResultWithValidationErrors()),		ExpectedValidationErrors },
			{ "To<TOld, TNew>()",							() => DomainResult.Failed<int>(ValidationResults).To<int, long>(),			ExpectedValidationErrors },
			{ "ThrowIfNoSuccess()",							() => ThrownDomainResult(DomainResult.Failed(ValidationResults)),			ExpectedValidationErrors },
			{ "To<T>() of a consumer's result",				() => ((IDomainResult)new ConsumerResult()).To<int>(),						new Dictionary<string, string[]>() },
			{ "ThrowIfNoSuccess() of a consumer's result",	() => ThrownDomainResult(new ConsumerResult()),								new Dictionary<string, string[]>() }
		};

	#region Auxiliary methods [PRIVATE] -----------------------------------

	private static readonly ValidationResult[] ValidationResults = [new("1", ["a"])];
	private static readonly Dictionary<string, string[]> ExpectedValidationErrors = new() { ["a"] = ["1"] };

	private static IDomainResult DeconstructedDetails(IDomainResult<int> domainResult)
	{
		var (_, details) = domainResult;
		return details;
	}

	private static IDomainResult ThrownDomainResult(IDomainResult domainResult)
		=> Assert.Throws<DomainResultException>(() => domainResult.ThrowIfNoSuccess()).DomainResult;

	private static Dictionary<string, string[]> ReadValidationErrors(IDomainResultBase domainResult)
		=> ((IValidationErrorsProvider)domainResult).ValidationErrors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());

	/// <summary>
	///		A consumer's result type that does not provide validation errors
	/// </summary>
	private sealed class ConsumerResult : IDomainResult
	{
		public IReadOnlyCollection<string> Errors => ["1"];
		public bool IsSuccess => false;
		public DomainOperationStatus Status => DomainOperationStatus.Failed;
	}

	/// <summary>
	///		A consumer's result type with validation errors, which uses the default <see cref="IDomainResult{T}.Deconstruct"/>
	/// </summary>
	private sealed class ConsumerResultWithValidationErrors : IDomainResult<int>, IValidationErrorsProvider
	{
		public int Value => default;
		public IReadOnlyCollection<string> Errors => ["1 (a)"];
		public bool IsSuccess => false;
		public DomainOperationStatus Status => DomainOperationStatus.Failed;
		public IReadOnlyDictionary<string, IReadOnlyCollection<string>> ValidationErrors { get; }
			= new Dictionary<string, IReadOnlyCollection<string>> { ["a"] = ["1"] };
		public bool TryGetValue(out int value)
		{
			value = default;
			return false;
		}
	}

	#endregion // Auxiliary methods [PRIVATE] -----------------------------
}
