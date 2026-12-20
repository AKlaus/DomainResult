using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;

using DomainResults.Common;
using DomainResults.Mvc;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace DomainResults.Tests.Mvc;

[SuppressMessage("ReSharper", "InconsistentNaming")]
[SuppressMessage("Usage", "xUnit1031:Do not use blocking task operations in test method")]
[Collection("Sequential")]
public class To_4xx_ActionResult_Tests
{
	[Theory]
	[MemberData(nameof(FailedResultWithValueCases))]
	public async Task Failed_DomainResult_With_Value<TValue>(IDomainResult<TValue> domainValue, int expectedCode, string expectedTitle, string expectedErrorMsg)
	{
		var actionRes = domainValue.ToActionResult();
		await Then_Response_Is_ActionResult_Type_And_ProblemDetails_StatusAndText_Correct(actionRes, expectedCode, expectedTitle, expectedErrorMsg);
		
		var res = domainValue.ToResult();
		Then_Response_Is_IResult_Type_And_ProblemDetails_StatusAndText_Correct(res, expectedCode, expectedTitle, expectedErrorMsg);
	}		
	public static readonly IEnumerable<object[]> FailedResultWithValueCases = TestCases(DomainResult.Failed<int>, DomainResult.NotFound<int>, DomainResult.Unauthorized<int>, DomainResult.Conflict<int>, DomainResult.ContentTooLarge<int>, DomainResult.CriticalDependencyError<int>);

	// The shape theories in 'To4xxResultWithCustomErrorActionTests' cover the other 'ToActionResult' and 'ToResult' shapes.
	// No other failure case calls 'Task<(V, R)>.ToActionResultOfT()'.
	[Fact]
	public async Task Failed_ValueResult_Task_ActionOfT()
	{
		var domainValueTask = Task.FromResult((10, DomainResult.Failed("1")));

		var actionRes = Convert(await domainValueTask.ToActionResultOfT());
		await Then_Response_Is_ActionResult_Type_And_ProblemDetails_StatusAndText_Correct(actionRes, HttpCodeConvention.FailedHttpCode, "Bad Request", "1");
	}

	[Theory]
	[MemberData(nameof(FailedResultWithValueCases))]
	public async Task Failed_DomainResult_With_Value_ActionResultOfT<TValue>(IDomainResult<TValue> domainValue, int expectedCode, string expectedTitle, string expectedErrorMsg)
	{
		var actionRes = Convert(domainValue.ToActionResultOfT());
		await Then_Response_Is_ActionResult_Type_And_ProblemDetails_StatusAndText_Correct(actionRes, expectedCode, expectedTitle, expectedErrorMsg);
	}

	[Fact]
	public async Task Failed_DomainResult_With_ProblemDetails_Customisation()
	{
		// GIVEN 'AddProblemDetails()' with a customisation that adds an extension
		var domainResult = DomainResult.NotFound("1");

		static void AddCustomisedProblemDetails(IServiceCollection services)
			=> services.AddProblemDetails(o => o.CustomizeProblemDetails = c => c.ProblemDetails.Extensions["customised"] = true);

		// WHEN the IActionResult conversion runs with the ProblemDetailsFactory
		var (_, actionBody) = await domainResult.ToActionResult().ExecuteToJsonAsync(AddCustomisedProblemDetails);
		// and the IResult conversion runs with the IProblemDetailsService
		var (_, resultBody) = await domainResult.ToResult().ExecuteToJsonAsync(AddCustomisedProblemDetails);

		// THEN both bodies have the extension of the customisation
		Assert.True(actionBody.GetProperty("customised").GetBoolean());
		Assert.True(resultBody.GetProperty("customised").GetBoolean());
	}

	[Theory]
	[MemberData(nameof(CustomisationReadCases))]
	public async Task Failed_DomainResult_With_ProblemDetails_Customisation_That_Reads_Body(IDomainResult domainResult, Action<ProblemDetails, IDomainResult>? errorAction)
	{
		// GIVEN a customisation that records whether it reads the 'errorAction' extension or the 'errors'
		static void AddReadingCustomisation(IServiceCollection services)
			=> services.AddProblemDetails(o => o.CustomizeProblemDetails = c =>
				c.ProblemDetails.Extensions["read"] = c.ProblemDetails.Extensions.ContainsKey("fromErrorAction")
				                                     || c.ProblemDetails is HttpValidationProblemDetails { Errors.Count: > 0 });

		// WHEN the IActionResult and the IResult conversions run
		var (_, actionBody) = await domainResult.ToActionResult(errorAction).ExecuteToJsonAsync(AddReadingCustomisation);
		var (_, resultBody) = await domainResult.ToResult(errorAction).ExecuteToJsonAsync(AddReadingCustomisation);

		// THEN only the customisation of the IResult conversion reads them
		Assert.False(actionBody.GetProperty("read").GetBoolean());
		Assert.True(resultBody.GetProperty("read").GetBoolean());
	}
	public static readonly TheoryData<IDomainResult, Action<ProblemDetails, IDomainResult>?> CustomisationReadCases = new()
		{
			{ DomainResult.Failed("1"),										(problemDetails, _) => problemDetails.Extensions["fromErrorAction"] = true },
			{ DomainResult.Failed([new ValidationResult("1", ["member"])]),	null },
		};

	[Fact]
	public async Task Failed_DomainResult_With_Custom_ProblemDetailsWriter()
	{
		// GIVEN 'AddProblemDetails()' with a custom 'IProblemDetailsWriter' registered first
		var domainResult = DomainResult.NotFound("1");

		static void AddCustomWriter(IServiceCollection services)
		{
			services.AddSingleton<IProblemDetailsWriter, CustomProblemDetailsWriter>();
			services.AddProblemDetails();
		}

		// WHEN the IActionResult and the IResult conversions run
		var (_, actionBody) = await domainResult.ToActionResult().ExecuteToJsonAsync(AddCustomWriter);
		var (_, resultBody) = await domainResult.ToResult().ExecuteToJsonAsync(AddCustomWriter);

		// THEN only the IResult conversion writes the body with the custom writer
		Assert.False(actionBody.TryGetProperty("customWriter", out _));
		Assert.True(resultBody.GetProperty("customWriter").GetBoolean());
	}

	[Fact]
	public async Task Failed_DomainResult_With_ProblemDetails_Customisation_That_Logs()
	{
		// GIVEN a customisation that logs the HTTP code, the title and the detail, as the README shows
		var domainResult = DomainResult.NotFound("1");
		var logs = new LogCollector(typeof(To_4xx_ActionResult_Tests).FullName!);

		void AddLoggingCustomisation(IServiceCollection services)
		{
			services.AddSingleton<ILoggerProvider>(logs);
			services.AddProblemDetails(o => o.CustomizeProblemDetails = c =>
				{
					var logger = c.HttpContext.RequestServices.GetRequiredService<ILogger<To_4xx_ActionResult_Tests>>();
					logger.LogWarning("{Status} {Title}: {Detail}", c.ProblemDetails.Status, c.ProblemDetails.Title, c.ProblemDetails.Detail);
				});
		}

		// WHEN the IActionResult and the IResult conversions run
		await domainResult.ToActionResult().ExecuteToJsonAsync(AddLoggingCustomisation);
		await domainResult.ToResult().ExecuteToJsonAsync(AddLoggingCustomisation);

		// THEN each conversion logs one warning with the HTTP code, the title and the detail
		Assert.Equal([(LogLevel.Warning, "404 Not Found: 1"), (LogLevel.Warning, "404 Not Found: 1")], logs.Entries);
	}

	#region Auxiliary methods [PRIVATE] -----------------------------------

	/// <summary>
	///		The 'THEN' section of the tests, checking the Response type (<see cref="ActionResult"/>), the nested <see cref="ProblemDetails"/> and the response body
	/// </summary>
	/// <param name="actionResult"> The <see cref="IActionResult"/> in question </param>
	/// <param name="expectedCode"> The expected HTTP code </param>
	/// <param name="expectedTitle"> The expected title in the <see cref="ProblemDetails"/> </param>
	/// <param name="expectedErrorMsg"> The expected description messages in the <see cref="ProblemDetails"/> </param>
	private static async Task Then_Response_Is_ActionResult_Type_And_ProblemDetails_StatusAndText_Correct(IActionResult actionResult, int expectedCode, string expectedTitle, string expectedErrorMsg)
	{
		// THEN the response type is correct
		var objResult = actionResult as ObjectResult;
		Assert.NotNull(objResult);

		// and the ProblemDetails properties are as expected
		var problemDetails = objResult!.Value as ProblemDetails;
		Assert.NotNull(problemDetails);
		Assert.Equal(expectedCode, problemDetails!.Status);
		Assert.Equal(expectedTitle, problemDetails.Title);
		Assert.Equal(expectedErrorMsg, problemDetails.Detail);

		// and the response body has the same values
		var (statusCode, body) = await actionResult.ExecuteToJsonAsync();
		Assert.Equal(expectedCode, statusCode);
		Assert.Equal(expectedCode, body.GetProperty("status").GetInt32());
		Assert.Equal(expectedTitle, body.GetProperty("title").GetString());
		Assert.Equal(expectedErrorMsg, body.GetProperty("detail").GetString());
		// and the 'type' of the IResult conversion
		Assert.Equal(GetIResultType(expectedCode), body.TryGetProperty("type", out var type) ? type.GetString() : null);
		// and a 'traceId', as 'ControllerBase.Problem()' writes
		Assert.False(string.IsNullOrEmpty(body.GetProperty("traceId").GetString()));
	}

	/// <summary>
	///		The 'THEN' section of the tests, checking the Response type (<see cref="IResult"/>) and the nested <see cref="ProblemDetails"/>
	/// </summary>
	/// <param name="res"> The <see cref="IResult"/> in question </param>
	/// <param name="expectedCode"> The expected HTTP code </param>
	/// <param name="expectedTitle"> The expected title in the <see cref="ProblemDetails"/> </param>
	/// <param name="expectedErrorMsg"> The expected description messages in the <see cref="ProblemDetails"/> </param>
	private void Then_Response_Is_IResult_Type_And_ProblemDetails_StatusAndText_Correct(IResult res, int expectedCode, string expectedTitle, string expectedErrorMsg)
	{
		// THEN the response type is correct and the ProblemDetails properties are as expected
		res.AssertObjectResultTypeWithProblemDetails(expectedCode, expectedTitle, expectedErrorMsg);
		// and the 'type' is the default for the HTTP code
		Assert.Equal(GetIResultType(expectedCode), ((res.GetInnerResult() as IValueHttpResult)?.Value as ProblemDetails)?.Type);
	}

	/// <summary>
	///		Gets the 'type' that ASP.NET Core sets for a <see cref="ProblemDetails"/> of the HTTP code in <c>TypedResults.Problem()</c>
	/// </summary>
	private static string? GetIResultType(int statusCode) => TypedResults.Problem(statusCode: statusCode).ProblemDetails.Type;

	private static IActionResult Convert<T>(ActionResult<T> actionResult) => ((IConvertToActionResult)actionResult).Convert();

	/// <summary>
	///		Get test cases (input test parameters for the <see cref="MemberDataAttribute"/>)
	/// </summary>
	/// <param name="domainFailedFunc"> The <see cref="DomainOperationStatus.Failed"/> function </param>
	/// <param name="domainNotFoundFunc"> The <see cref="DomainOperationStatus.NotFound"/> function </param>
	/// <param name="domainUnauthFunc"> The <see cref="DomainOperationStatus.Unauthorized"/> function </param>
	/// <param name="domainConflictFunc"> The <see cref="DomainOperationStatus.Conflict"/> function </param>
	/// <param name="domainContentTooLargeFunc"> The <see cref="DomainOperationStatus.ContentTooLarge"/> function </param>
	/// <param name="domainCriticalFunc"> The <see cref="DomainOperationStatus.CriticalDependencyError"/> function </param>
	/// <returns> Input test parameters </returns>
	private static IEnumerable<object[]> TestCases<T>(
		Func<IEnumerable<string>,T> domainFailedFunc, 
		Func<IEnumerable<string>, T> domainNotFoundFunc, 
		Func<string, T> domainUnauthFunc,  
		Func<string, T> domainConflictFunc,  
		Func<string, T> domainContentTooLargeFunc,  
		Func<string, T> domainCriticalFunc) where T : notnull
	{
		var returnValues = new List<object[]>
			{
				new object[] { domainFailedFunc(["1"]),			HttpCodeConvention.FailedHttpCode,	 "Bad Request", "1" },
				new object[] { domainFailedFunc(["1", "2"]),	HttpCodeConvention.FailedHttpCode,	 "Bad Request", "1, 2" },
				new object[] { domainNotFoundFunc(["1"]),		HttpCodeConvention.NotFoundHttpCode, "Not Found",   "1" },
				new object[] { domainUnauthFunc("1"),			HttpCodeConvention.UnauthorizedHttpCode, "Unauthorized access",   "1" },
				new object[] { domainConflictFunc("1"),			HttpCodeConvention.ConflictHttpCode, "Conflict with the current state",   "1" },
				new object[] { domainContentTooLargeFunc("1"),	HttpCodeConvention.ContentTooLargeHttpCode, "The requested entity is larger than limits defined by server",   "1" },
				new object[] { domainCriticalFunc("1"),			HttpCodeConvention.CriticalDependencyErrorHttpCode, "External service unavailable",   "1" },
			};
		foreach (var val in returnValues)
			yield return val;
	}

	/// <summary>
	///		An <see cref="IProblemDetailsWriter"/> that writes a body with a 'customWriter' field
	/// </summary>
	private sealed class CustomProblemDetailsWriter : IProblemDetailsWriter
	{
		public bool CanWrite(ProblemDetailsContext context) => true;
		public ValueTask WriteAsync(ProblemDetailsContext context)
			=> new(context.HttpContext.Response.WriteAsync("{\"customWriter\":true}"));
	}

	/// <summary>
	///		An <see cref="ILoggerProvider"/> that keeps the level and the message of each log entry in one category
	/// </summary>
	private sealed class LogCollector(string category) : ILoggerProvider, ILogger
	{
		public List<(LogLevel level, string message)> Entries { get; } = [];

		public ILogger CreateLogger(string categoryName) => categoryName == category ? this : NullLogger.Instance;
		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
		public bool IsEnabled(LogLevel logLevel) => true;
		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Entries.Add((logLevel, formatter(state, exception)));
		public void Dispose() { }
	}

	#endregion // Auxiliary methods [PRIVATE] -----------------------------
}