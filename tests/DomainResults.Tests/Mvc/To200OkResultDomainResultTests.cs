using System.Diagnostics.CodeAnalysis;

using DomainResults.Common;
using DomainResults.Mvc;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace DomainResults.Tests.Mvc;

[SuppressMessage("ReSharper", "InconsistentNaming")]
public class To_200_OkResult_DomainResult_Tests
{
	#region Test of successful 'IDomainResult<TValue>' response conversion -----

	[Theory]
	[MemberData(nameof(SuccessfulTestCases))]
	public void DomainResult_With_Value_Converted_ToActionResult_Test<TValue>(IDomainResult<TValue> domainValue)
	{
		// WHEN convert a value to ActionResult
		var actionRes = domainValue.ToActionResult();
		// and to ActionResult<T>
		var actionResOfT = domainValue.ToActionResultOfT();

		// THEN the response type is correct
		var okResult = actionRes as OkObjectResult;
		Assert.NotNull(okResult);
		Assert.NotNull(actionResOfT);
		Assert.Null(actionResOfT.Result);

		// and value remains there
		Assert.Equal(domainValue.Value!, okResult!.Value);
		Assert.Equal(domainValue.Value, actionResOfT.Value);
	}
	
	[Theory]
	[MemberData(nameof(SuccessfulTestCases))]
	public void DomainResult_With_Value_Converted_ToIResult_Test<TValue>(IDomainResult<TValue> domainValue)
	{
		// WHEN convert a value to IResult
		var res = domainValue.ToResult();

		// THEN the response type OK with correct value 
		res.AssertOkObjectResultTypeAndValue(domainValue.Value!);
	}
	public static readonly IEnumerable<object[]> SuccessfulTestCases = GetTestCases(false);
	
	#endregion // Test of successful 'IDomainResult<TValue>' response conversion

	#region Test of successful 'Task<IDomainResult<TValue>>' response conversion
	
	[Theory]
	[MemberData(nameof(SuccessfulTaskTestCases))]
	public async Task DomainResult_With_Value_Task_Converted_ToActionResult_Test<TValue>(Task<IDomainResult<TValue>> domainValueTask)
	{
		// WHEN convert a value to ActionResult
		var actionRes = await domainValueTask.ToActionResult();
		// and to ActionResult<T>
		var actionResOfT = await domainValueTask.ToActionResultOfT();

		// THEN the response type is correct
		var okResult = actionRes as OkObjectResult;
		Assert.NotNull(okResult);
		Assert.NotNull(actionResOfT);
		Assert.Null(actionResOfT.Result);

		// and value remains there
		var domainValue = await domainValueTask;
		Assert.Equal(domainValue.Value!, okResult!.Value);
		Assert.Equal(domainValue.Value, actionResOfT.Value);
	}
	
	[Theory]
	[MemberData(nameof(SuccessfulTaskTestCases))]
	public async Task DomainResult_With_Value_Task_Converted_ToIResult_Test<TValue>(Task<IDomainResult<TValue>> domainValueTask)
	{
		// WHEN convert a value to IResult
		var res = await domainValueTask.ToResult();

		// THEN the response type OK with the correct value 
		res.AssertOkObjectResultTypeAndValue((await domainValueTask).Value!);
	}
	public static readonly IEnumerable<object[]> SuccessfulTaskTestCases = GetTestCases(true);

	#endregion // Test of successful 'Task<IDomainResult<TValue>>' response conversion

	#region Test of successful 'ValueTask<IDomainResult<TValue>>' response conversion

	[Fact]
	public async Task DomainResult_With_Value_ValueTask_Converted_ToActionResult_Test()
	{
		// GIVEN a successful domain result
		var domainValue = DomainResult.Success(10);

		// WHEN convert a ValueTask of it to ActionResult
		var actionRes = await ValueTask.FromResult(domainValue).ToActionResult();
		// and to ActionResult<T>
		var actionResOfT = await ValueTask.FromResult(domainValue).ToActionResultOfT();

		// THEN the response is OK with the value
		Assert.Equal(10, Assert.IsType<OkObjectResult>(actionRes).Value);
		Assert.Null(actionResOfT.Result);
		Assert.Equal(10, actionResOfT.Value);
	}

	[Fact]
	public async Task DomainResult_With_Value_ValueTask_Converted_ToIResult_Test()
	{
		// GIVEN a successful domain result
		var domainValue = DomainResult.Success(10);

		// WHEN convert a ValueTask of it to IResult
		var res = await ValueTask.FromResult(domainValue).ToResult();

		// THEN the response is OK with the value
		res.AssertOkObjectResultTypeAndValue(10);
	}

	#endregion // Test of successful 'ValueTask<IDomainResult<TValue>>' response conversion

	private static IEnumerable<object[]> GetTestCases(bool wrapInTask)
		=>
			[
				GetTestCase(10,  wrapInTask),
				GetTestCase(0,   wrapInTask),			// A default value is a value
				GetTestCase("1", wrapInTask),
				GetTestCase(new TestDto("1"), wrapInTask)
			];

	private static object[] GetTestCase<T>(T domainValue, bool wrapInTask)
		=> wrapInTask
			? [ DomainResult.SuccessTask(domainValue) ]
			: [ DomainResult.Success(domainValue) ];
}