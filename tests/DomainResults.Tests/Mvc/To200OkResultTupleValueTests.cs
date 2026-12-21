using System.Diagnostics.CodeAnalysis;

using DomainResults.Common;
using DomainResults.Mvc;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace DomainResults.Tests.Mvc;

[SuppressMessage("ReSharper", "InconsistentNaming")]
public class To_200_OkResult_TupleValue_Tests
{
	#region Test of successful '(TValue, IDomainResult)' response conversion ------------------

	[Theory]
	[MemberData(nameof(SuccessfulTestCases))]
	public void ValueResult_Converted_ToActionResult_Test<TValue>((TValue, IDomainResult) tupleValue)
	{
		// WHEN convert a value to ActionResult
		var actionRes = tupleValue.ToActionResult();
		// and to ActionResult<T>
		var actionResOfT = tupleValue.ToActionResultOfT();

		// THEN the response type is correct
		var okResult = actionRes as OkObjectResult;
		Assert.NotNull(okResult);
		Assert.NotNull(actionResOfT);
		Assert.Null(actionResOfT.Result);

		// and value remains there
		Assert.Equal(tupleValue.Item1!, okResult!.Value);
		Assert.Equal(tupleValue.Item1, actionResOfT.Value);
	}

	[Theory]
	[MemberData(nameof(SuccessfulTestCases))]
	public void ValueResult_Converted_ToIResult_Test<TValue>((TValue, IDomainResult) tupleValue)
	{
		var (value, _) = tupleValue;
		
		// WHEN convert a value to IResult
		var res = tupleValue.ToResult();

		// THEN the response type OK with correct value 
		res.AssertOkObjectResultTypeAndValue(value);
	}

	public static readonly IEnumerable<object[]> SuccessfulTestCases =
	[
		[(10,  IDomainResult.Success())],
		[(0,   IDomainResult.Success())],	// A default value is a value
		[("1", IDomainResult.Success())],
		[(new TestDto("1"), IDomainResult.Success())]
	];
	#endregion // Test of successful '(TValue, IDomainResult)' response conversion ------------

	#region Test of successful 'Task<(TValue, IDomainResult)>' response conversion ------------

	[Theory]
	[MemberData(nameof(SuccessfulTaskTestCases))]
	public async Task ValueResult_Task_Converted_ToActionResult_Test<TValue>(Task<(TValue, IDomainResult)> tupleValueTask)
	{
		// WHEN convert a value to ActionResult
		var actionRes = await tupleValueTask.ToActionResult();
		// and to ActionResult<T>
		var actionResOfT = await tupleValueTask.ToActionResultOfT();

		// THEN the response type is correct
		var okResult = actionRes as OkObjectResult;
		Assert.NotNull(okResult);
		Assert.NotNull(actionResOfT);
		Assert.Null(actionResOfT.Result);

		// and value remains there
		Assert.Equal((await tupleValueTask).Item1!, okResult!.Value);
		Assert.Equal((await tupleValueTask).Item1, actionResOfT.Value);
	}

	[Theory]
	[MemberData(nameof(SuccessfulTaskTestCases))]
	public async Task ValueResult_Task_Converted_ToIResult_Test<TValue>(Task<(TValue, IDomainResult)> tupleValueTask)
	{
		var (value, _) = await tupleValueTask;
		
		// WHEN convert a value to IResult
		var res = await tupleValueTask.ToResult();

		// THEN the response type OK with the correct value 
		res.AssertOkObjectResultTypeAndValue(value);
	}

	public static readonly IEnumerable<object[]> SuccessfulTaskTestCases =
	[
		[Task.FromResult((10,  IDomainResult.Success()))],
		[Task.FromResult((0,   IDomainResult.Success()))],	// A default value is a value
		[Task.FromResult(("1", IDomainResult.Success()))],
		[Task.FromResult((new TestDto("1"), IDomainResult.Success()))]
	];
	#endregion // Test of successful 'Task<(TValue, IDomainResult)>' response conversion ------

	#region Test of successful 'ValueTask<(TValue, IDomainResult)>' response conversion -------

	[Fact]
	public async Task ValueResult_ValueTask_Converted_ToActionResult_Test()
	{
		// GIVEN a successful tuple
		var tupleValue = IDomainResult.Success(10);

		// WHEN convert a ValueTask of it to ActionResult
		var actionRes = await ValueTask.FromResult(tupleValue).ToActionResult();
		// and to ActionResult<T>
		var actionResOfT = await ValueTask.FromResult(tupleValue).ToActionResultOfT();

		// THEN the response is OK with the value
		Assert.Equal(10, Assert.IsType<OkObjectResult>(actionRes).Value);
		Assert.Null(actionResOfT.Result);
		Assert.Equal(10, actionResOfT.Value);
	}

	[Fact]
	public async Task ValueResult_ValueTask_Converted_ToIResult_Test()
	{
		// GIVEN a successful tuple
		var tupleValue = IDomainResult.Success(10);

		// WHEN convert a ValueTask of it to IResult
		var res = await ValueTask.FromResult(tupleValue).ToResult();

		// THEN the response is OK with the value
		res.AssertOkObjectResultTypeAndValue(10);
	}
	#endregion // Test of successful 'ValueTask<(TValue, IDomainResult)>' response conversion -
}

