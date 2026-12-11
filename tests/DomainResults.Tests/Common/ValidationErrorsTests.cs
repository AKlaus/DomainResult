using System.ComponentModel.DataAnnotations;

using DomainResults.Common;
using DomainResults.Common.Exceptions;

using Xunit;

namespace DomainResults.Tests.Common;

public class ValidationErrorsTests
{
	[Fact]
	public void Failed_ValidationResults_GroupsMessagesByMember()
	{
		// GIVEN validation results with one member, two members, and no member
		var validationResults = new[]
			{
				new ValidationResult("1", ["a"]),
				new ValidationResult("2", ["a", "b"]),
				new ValidationResult("3")
			};

		// WHEN a failed result is created from them
		var domainResult = DomainResult.Failed(validationResults);

		// THEN the messages are keyed by member, and the message without a member has an empty key
		Assert.Equal(DomainOperationStatus.Failed, domainResult.Status);
		Assert.Equal(new Dictionary<string, string[]> { ["a"] = ["1", "2"], ["b"] = ["2"], [""] = ["3"] }, ReadValidationErrors(domainResult));
		// and the errors keep the member names in brackets
		Assert.Equal(["1 (a)", "2 (a, b)", "3"], domainResult.Errors);
	}

	[Fact]
	public void Failed_NullMessageAndNullMemberName_KeepsThemAsEmptyText()
	{
		// GIVEN validation results with a null message, and with a null member name
		var domainResult = DomainResult.Failed([new ValidationResult(null), new ValidationResult("2", [null!])]);

		// WHEN the validation errors are read
		var validationErrors = ReadValidationErrors(domainResult);

		// THEN the null message and the null member name become empty text
		Assert.Equal(new Dictionary<string, string[]> { [""] = ["", "2"] }, validationErrors);
		Assert.Equal(["", "2 ()"], domainResult.Errors);
	}

	[Theory]
	[MemberData(nameof(ShapeCases))]
	public void Failed_ValidationResultsInEachShape_HasValidationErrors(Func<IEnumerable<ValidationResult>, IDomainResultBase> failedFunc)
	{
		// GIVEN a validation result of a member
		var validationResults = new[] { new ValidationResult("1", ["a"]) };

		// WHEN a failed result of the shape is created from it
		var domainResult = failedFunc(validationResults);

		// THEN the result has the message keyed by the member
		Assert.Equal(DomainOperationStatus.Failed, domainResult.Status);
		Assert.Equal(new Dictionary<string, string[]> { ["a"] = ["1"] }, ReadValidationErrors(domainResult));
	}
	public static TheoryData<Func<IEnumerable<ValidationResult>, IDomainResultBase>> ShapeCases => new()
		{
			v => IDomainResult.Failed(v),
			v => IDomainResult<int>.Failed(v),
			v => IDomainResult.Failed<int>(v).Item2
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
	[MemberData(nameof(ConsumerResultCases))]
	public void ToAndDomainResultException_ConsumerResult_HasNoValidationErrors(Func<IDomainResult, IDomainResultBase> convertFunc)
	{
		// GIVEN a consumer's result type that does not provide validation errors
		IDomainResult domainResult = new ConsumerResult();

		// WHEN the result is wrapped or copied
		var converted = convertFunc(domainResult);

		// THEN the new result has no validation errors
		Assert.Empty(ReadValidationErrors(converted));
	}
	public static TheoryData<Func<IDomainResult, IDomainResultBase>> ConsumerResultCases => new()
		{
			r => r.To<int>(),
			r => new DomainResultException(r).DomainResult
		};

	[Fact]
	public void Deconstruct_ValidationErrors_KeepsValidationErrors()
	{
		// GIVEN a failed result with a value type and validation results
		IDomainResult<int> domainResult = DomainResult.Failed<int>([new ValidationResult("1", ["a"])]);

		// WHEN it is deconstructed
		var (_, details) = domainResult;

		// THEN the details keep the validation errors
		Assert.Equal(ReadValidationErrors(domainResult), ReadValidationErrors(details));
	}

	[Fact]
	public void Deconstruct_ConsumerResultWithValidationErrors_KeepsValidationErrors()
	{
		// GIVEN a consumer's result type with validation errors, which uses the default 'Deconstruct'
		IDomainResult<int> domainResult = new ConsumerResultWithValidationErrors();

		// WHEN it is deconstructed
		var (_, details) = domainResult;

		// THEN the details keep the validation errors
		Assert.Equal(ReadValidationErrors(domainResult), ReadValidationErrors(details));
	}

	[Fact]
	public void To_ValidationErrors_KeepsValidationErrors()
	{
		// GIVEN a failed result with a value type and validation results
		var domainResult = DomainResult.Failed<int>([new ValidationResult("1", ["a"])]);

		// WHEN it is converted to another value type
		var converted = domainResult.To<int, long>();

		// THEN the converted result keeps the validation errors
		Assert.Equal(ReadValidationErrors(domainResult), ReadValidationErrors(converted));
	}

	[Fact]
	public void ThrowIfNoSuccess_ValidationErrors_ExceptionKeepsValidationErrors()
	{
		// GIVEN a failed result with validation results
		var domainResult = DomainResult.Failed([new ValidationResult("1", ["a"])]);

		// WHEN the check throws
		var exception = Assert.Throws<DomainResultException>(() => domainResult.ThrowIfNoSuccess());

		// THEN the result in the exception keeps the validation errors
		Assert.Equal(ReadValidationErrors(domainResult), ReadValidationErrors(exception.DomainResult));
	}

	private static Dictionary<string, string[]> ReadValidationErrors(IDomainResultBase domainResult)
		=> ((IValidationErrorsProvider)domainResult).ValidationErrors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());

	private sealed class ConsumerResult : IDomainResult
	{
		public IReadOnlyCollection<string> Errors => ["1"];
		public bool IsSuccess => false;
		public DomainOperationStatus Status => DomainOperationStatus.Failed;
	}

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
}
