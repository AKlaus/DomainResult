using System.Diagnostics.CodeAnalysis;

using DomainResults.Common;
using DomainResults.Mvc;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace DomainResults.Tests.Mvc;

[SuppressMessage("ReSharper", "InconsistentNaming")]
[SuppressMessage("Usage", "xUnit1031:Do not use blocking task operations in test method")]
public class To_Custom_ActionResult_Success_Tests
{
	[Theory]
	[MemberData(nameof(DomainResultTestCases))]
	public void DomainResult_Converted_To_CreatedResult_Test<TValue>(IDomainResult<TValue> domainValue, Func<IDomainResult<TValue>, TValue> getValueFunc, Uri urlUri)
	{
		var actionResult = domainValue.ToCustomActionResult(val => new CreatedResult(urlUri, val));

		Then_Response_Is_ActionResult_Type_And_Value_And_Url_Are_Correct(actionResult, getValueFunc(domainValue));

		var res = domainValue.ToCustomResult(val => TypedResults.Created(urlUri, val));
		Then_Response_Is_IResult_Type_And_Value_And_Url_Are_Correct(res, getValueFunc(domainValue));
	}
	
	[Theory]
	[MemberData(nameof(DomainResultTestCases))]
	public void DomainResult_Converted_To_CreatedResultOfT_Test<TValue>(IDomainResult<TValue> domainValue, Func<IDomainResult<TValue>, TValue> getValueFunc, Uri urlUri)
	{
		var actionResult = domainValue.ToCustomActionResultOfT(val => new CreatedResult(urlUri, val));

		Then_Response_Is_ActionResult_Type_And_Value_And_Url_Are_Correct(actionResult, getValueFunc(domainValue));
	}
	public static readonly IEnumerable<object[]> DomainResultTestCases = GetDomainResultTestCases(false);
	
	[Theory]
	[MemberData(nameof(DomainResultTaskTestCases))]
	public async Task DomainResult_Task_Converted_To_CreatedResult_Test<TValue>(Task<IDomainResult<TValue>> domainValueTask, Func<Task<IDomainResult<TValue>>, TValue> getValueFunc,  Uri urlUri)
	{
		var actionResult = await domainValueTask.ToCustomActionResult(val => new CreatedResult(urlUri, val));

		Then_Response_Is_ActionResult_Type_And_Value_And_Url_Are_Correct(actionResult, getValueFunc(domainValueTask));

		var res = await domainValueTask.ToCustomResult(val => TypedResults.Created(urlUri, val));
		Then_Response_Is_IResult_Type_And_Value_And_Url_Are_Correct(res, getValueFunc(domainValueTask));
	}
	
	[Theory]
	[MemberData(nameof(DomainResultTaskTestCases))]
	public async Task DomainResult_Task_Converted_To_CreatedResultOfT_Test<TValue>(Task<IDomainResult<TValue>> domainValueTask, Func<Task<IDomainResult<TValue>>, TValue> getValueFunc, Uri urlUri)
	{
		var actionResult = await domainValueTask.ToCustomActionResultOfT(val => new CreatedResult(urlUri, val));

		Then_Response_Is_ActionResult_Type_And_Value_And_Url_Are_Correct(actionResult, getValueFunc(domainValueTask));
	}
	public static readonly IEnumerable<object[]> DomainResultTaskTestCases = GetDomainResultTestCases(true);

	[Theory]
	[MemberData(nameof(ValueResultTestCases))]
	public void ValueResult_Converted_To_CreatedResult_Test<TValue>((TValue, IDomainResult) domainValue, Uri urlUri)
	{
		var actionResult = domainValue.ToCustomActionResult(val => new CreatedResult(urlUri, val));

		Then_Response_Is_ActionResult_Type_And_Value_And_Url_Are_Correct(actionResult, domainValue.Item1);

		var res = domainValue.ToCustomResult(val => TypedResults.Created(urlUri, val));
		Then_Response_Is_IResult_Type_And_Value_And_Url_Are_Correct(res, domainValue.Item1);
	}
	
	[Theory]
	[MemberData(nameof(ValueResultTestCases))]
	public void ValueResult_Converted_To_CreatedResultOfT_Test<TValue>((TValue, IDomainResult) domainValue, Uri urlUri)
	{
		var actionResult = domainValue.ToCustomActionResultOfT(val => new CreatedResult(urlUri, val));

		Then_Response_Is_ActionResult_Type_And_Value_And_Url_Are_Correct(actionResult, domainValue.Item1);
	}
	public static readonly IEnumerable<object[]> ValueResultTestCases = GetValueResultTestCases(false);

	[Theory]
	[MemberData(nameof(ValueResultTaskTestCases))]
	public async Task ValueResult_Task_Converted_To_CreatedResult_Test<TValue>(Task<(TValue, IDomainResult)> domainValueTask, Uri urlUri)
	{
		var actionResult = await domainValueTask.ToCustomActionResult(val => new CreatedResult(urlUri, val));

		Then_Response_Is_ActionResult_Type_And_Value_And_Url_Are_Correct(actionResult, domainValueTask.Result.Item1);

		var res = await domainValueTask.ToCustomResult(val => TypedResults.Created(urlUri, val));
		Then_Response_Is_IResult_Type_And_Value_And_Url_Are_Correct(res, domainValueTask.Result.Item1);
	}
	
	[Theory]
	[MemberData(nameof(ValueResultTaskTestCases))]
	public async Task ValueResult_Task_Converted_To_CreatedResultOfT_Test<TValue>(Task<(TValue, IDomainResult)> domainValueTask, Uri urlUri)
	{
		var actionResult = await domainValueTask.ToCustomActionResultOfT(val => new CreatedResult(urlUri, val));

		Then_Response_Is_ActionResult_Type_And_Value_And_Url_Are_Correct(actionResult, domainValueTask.Result.Item1);
	}
	public static readonly IEnumerable<object[]> ValueResultTaskTestCases = GetValueResultTestCases(true);

	[Fact]
	public async Task DomainResult_ValueTask_Converted_To_CreatedResult_Test()
	{
		// GIVEN a successful domain result
		var domainValue = DomainResult.Success(10);
		var urlUri = new Uri(ExpectedUrl);

		// WHEN convert a ValueTask of it to ActionResult
		var actionResult = await ValueTask.FromResult(domainValue).ToCustomActionResult(val => new CreatedResult(urlUri, val));
		// and to ActionResult<T>
		var actionResultOfT = await ValueTask.FromResult(domainValue).ToCustomActionResultOfT(val => new CreatedResult(urlUri, val));
		// and to IResult
		var res = await ValueTask.FromResult(domainValue).ToCustomResult(val => TypedResults.Created(urlUri, val));

		// THEN each response is 201 (Created) with the value and the location URL
		Then_Response_Is_ActionResult_Type_And_Value_And_Url_Are_Correct(actionResult, 10);
		Then_Response_Is_ActionResult_Type_And_Value_And_Url_Are_Correct(actionResultOfT, 10);
		Then_Response_Is_IResult_Type_And_Value_And_Url_Are_Correct(res, 10);
	}

	[Fact]
	public async Task ValueResult_ValueTask_Converted_To_CreatedResult_Test()
	{
		// GIVEN a successful tuple
		var domainValue = IDomainResult.Success(10);
		var urlUri = new Uri(ExpectedUrl);

		// WHEN convert a ValueTask of it to ActionResult
		var actionResult = await ValueTask.FromResult(domainValue).ToCustomActionResult(val => new CreatedResult(urlUri, val));
		// and to ActionResult<T>
		var actionResultOfT = await ValueTask.FromResult(domainValue).ToCustomActionResultOfT(val => new CreatedResult(urlUri, val));
		// and to IResult
		var res = await ValueTask.FromResult(domainValue).ToCustomResult(val => TypedResults.Created(urlUri, val));

		// THEN each response is 201 (Created) with the value and the location URL
		Then_Response_Is_ActionResult_Type_And_Value_And_Url_Are_Correct(actionResult, 10);
		Then_Response_Is_ActionResult_Type_And_Value_And_Url_Are_Correct(actionResultOfT, 10);
		Then_Response_Is_IResult_Type_And_Value_And_Url_Are_Correct(res, 10);
	}

	#region Auxiliary methods [PRIVATE] -----------------------------------

	private const string ExpectedUrl = "http://localhost/";

	/// <summary>
	///		The 'THEN' section of the tests, checking the Response type (<see cref="ActionResult"/>), HTTP code, location URL and the returned value
	/// </summary>
	/// <param name="actionResult"> The <see cref="ActionResult"/> in question </param>
	/// <param name="expectedValue"> The expected identification value in the response </param>
	private static void Then_Response_Is_ActionResult_Type_And_Value_And_Url_Are_Correct<TValue, TAction>(TAction actionResult, TValue expectedValue)
	{
		// THEN the response type is correct
		CreatedResult? createdResult;
		if (typeof(TAction).IsAssignableFrom(typeof(IActionResult)))
			createdResult = actionResult as CreatedResult;
		else
			createdResult = (actionResult as ActionResult<TValue>)?.Result as CreatedResult;
		Assert.NotNull(createdResult);

		// and the HTTP code is 201
		Assert.Equal(201, createdResult.StatusCode);
		// and value remains there
		Assert.Equal(expectedValue, createdResult?.Value);
		// and the location URL is correct
		Assert.Equal(ExpectedUrl, createdResult?.Location);
	}

	/// <summary>
	///		The 'THEN' section of the tests, checking the Response type (<see cref="IResult"/>), HTTP code, location URL, and the returned value
	/// </summary>
	private void Then_Response_Is_IResult_Type_And_Value_And_Url_Are_Correct<TValue>(IResult res, TValue expectedValue)
	{
		res.AssertCreatedResultTypeAndValueAndLocation(expectedValue, ExpectedUrl);
	}

	private static IEnumerable<object[]> GetDomainResultTestCases(bool wrapInTask)
		=>
			[
				GetDomainResultTestCase(10,  wrapInTask),						// E.g. { DomainResult.Success(10), res => res.Value }
				GetDomainResultTestCase(0,  wrapInTask),						// A default value is a value
				GetDomainResultTestCase<TestDto?>(null,  wrapInTask),			// A null value reaches the custom conversion
				GetDomainResultTestCase("1",  wrapInTask),
				GetDomainResultTestCase(new TestDto("1"),  wrapInTask)
			];

	private static IEnumerable<object[]> GetValueResultTestCases(bool wrapInTask)
		=>
			[
				GetValueResultTestCase(10,  wrapInTask),						// E.g. { DomainResult.Success(10), res => res.Value }
				GetValueResultTestCase(0,  wrapInTask),							// A default value is a value
				GetValueResultTestCase<TestDto?>(null,  wrapInTask),			// A null value reaches the custom conversion
				GetValueResultTestCase("1",  wrapInTask),
				GetValueResultTestCase(new TestDto("1"), wrapInTask)
			];

	private static object[] GetDomainResultTestCase<T>(T domainValue, bool wrapInTask = false)
		=> [
			wrapInTask
				? DomainResult.SuccessTask(domainValue)
				: DomainResult.Success(domainValue),
			wrapInTask
				? (Func<Task<IDomainResult<T>>, T>)(res => res.Result.Value)
				: (Func<IDomainResult<T>, T>)(res => res.Value),
			new Uri(ExpectedUrl)
		];

	private static object[] GetValueResultTestCase<T>(T domainValue, bool wrapInTask = false)
		=> [
			wrapInTask  ? Task.FromResult((domainValue, IDomainResult.Success()))
						: (domainValue, IDomainResult.Success()),
			new Uri(ExpectedUrl)
		];
	
	#endregion // Auxiliary methods [PRIVATE] -----------------------------
}