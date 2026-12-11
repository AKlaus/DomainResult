using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text;

using DomainResults.Common;
using DomainResults.Mvc;

using Xunit;

namespace DomainResults.Tests.Mvc;

[Collection("Sequential")]
public class HttpResponseToDomainResultTests
{
	[Theory]
	[InlineData(200, DomainOperationStatus.Success)]
	[InlineData(299, DomainOperationStatus.Success)]
	[InlineData(300, DomainOperationStatus.CriticalDependencyError)]
	[InlineData(400, DomainOperationStatus.Failed)]
	[InlineData(401, DomainOperationStatus.Unauthorized)]
	[InlineData(403, DomainOperationStatus.Unauthorized)]
	[InlineData(404, DomainOperationStatus.NotFound)]
	[InlineData(409, DomainOperationStatus.Conflict)]
	[InlineData(413, DomainOperationStatus.ContentTooLarge)]
	[InlineData(422, DomainOperationStatus.Failed)]
	[InlineData(429, DomainOperationStatus.CriticalDependencyError)]
	[InlineData(500, DomainOperationStatus.CriticalDependencyError)]
	[InlineData(599, DomainOperationStatus.CriticalDependencyError)]
	public async Task ToDomainResultAsync_HttpCode_ReturnsMappedStatus(int httpCode, DomainOperationStatus expectedStatus)
	{
		// GIVEN a response with the HTTP code and no body
		// WHEN the conversions to both result shapes run
		var results = await ToBothShapesAsync(httpCode);

		// THEN both results have the mapped status
		Assert.All(results, result => Assert.Equal(expectedStatus, result.Status));
	}

	[Fact]
	public async Task ToDomainResultAsync_ValidationProblemDetailsOfFailed_ReturnsValidationErrors()
	{
		// GIVEN a 400 response with errors of a member and errors under the empty key
		const string body = """{ "title": "Bad Request", "status": 400, "errors": { "name": [ "1", "2" ], "": [ "3" ] } }""";

		// WHEN the conversions to both result shapes run
		var results = await ToBothShapesAsync(400, body);

		// THEN both results are 'Failed', with one error for each message, and the member names in the validation errors
		Assert.All(results, result =>
			{
				Assert.Equal(DomainOperationStatus.Failed, result.Status);
				Assert.Equal(["1 (name)", "2 (name)", "3"], result.Errors);
				Assert.Equal(new Dictionary<string, string[]> { ["name"] = ["1", "2"], [""] = ["3"] }, ValidationErrorsOf(result));
			});
	}

	[Fact]
	public async Task ToDomainResultAsync_ValidationProblemDetailsOfOtherStatus_ReturnsErrorsWithoutValidationErrors()
	{
		// GIVEN a 404 response with the errors of a member
		const string body = """{ "title": "Not Found", "status": 404, "errors": { "name": [ "1" ] } }""";

		// WHEN the conversions to both result shapes run
		var results = await ToBothShapesAsync(404, body);

		// THEN both results are 'NotFound', with the member name in the error, and no validation errors
		Assert.All(results, result =>
			{
				Assert.Equal(DomainOperationStatus.NotFound, result.Status);
				Assert.Equal(["1 (name)"], result.Errors);
				Assert.Empty(ValidationErrorsOf(result));
			});
	}

	[Theory]
	[InlineData("""{ "title": "T", "detail": "1" }""", "application/problem+json", new[] { "1" })]
	[InlineData("""{ "title": "T", "detail": "" }""", "application/problem+json", new[] { "T" })]
	[InlineData("""{ "title": "T" }""", "application/json", new[] { "T" })]
	[InlineData("""{ "title": "T", "errors": [ { "detail": "1", "pointer": "#/name" } ] }""", "application/problem+json", new[] { "T" })]
	[InlineData("""{ "title": "T", "errors": {} }""", "application/problem+json", new[] { "T" })]
	[InlineData("""{ "title": "T", "errors": { "name": "1" } }""", "application/problem+json", new[] { "T" })]
	[InlineData("""{ "title": "T", "errors": { "name": [ 1 ] } }""", "application/problem+json", new[] { "T" })]
	public async Task ToDomainResultAsync_ProblemDetailsBody_ReturnsErrorFromBody(string body, string mediaType, string[] expectedErrors)
	{
		// GIVEN a 404 response with the body and the content type
		// WHEN the conversions to both result shapes run
		var results = await ToBothShapesAsync(404, body, mediaType);

		// THEN both results are 'NotFound', with 'detail' or 'title' of a JSON body as the error
		Assert.All(results, result =>
			{
				Assert.Equal(DomainOperationStatus.NotFound, result.Status);
				Assert.Equal(expectedErrors, result.Errors);
				Assert.Empty(ValidationErrorsOf(result));
			});
	}

	[Theory]
	[InlineData(502, "Proxy Error", null, null, "502 Proxy Error")]
	[InlineData(404, null, null, null, "404 Not Found")]
	[InlineData(599, null, null, null, "599")]
	[InlineData(404, null, """{ "title": "T", "detail": "1" }""", "text/plain", "404 Not Found")]
	[InlineData(404, null, "not JSON", "application/problem+json", "404 Not Found")]
	[InlineData(404, null, """{ "status": 404 }""", "application/problem+json", "404 Not Found")]
	[InlineData(400, null, """{ "title": "", "errors": { "name": [] } }""", "application/problem+json", "400 Bad Request")]
	public async Task ToDomainResultAsync_NoErrorInBody_ReturnsHttpCodeError(int httpCode, string? reasonPhrase, string? body, string? mediaType, string expectedError)
	{
		// GIVEN a response with the reason phrase, and a body that gives no error
		// WHEN the conversions to both result shapes run
		var results = await ToBothShapesAsync(httpCode, body, mediaType ?? "application/problem+json", reasonPhrase);

		// THEN both results have the HTTP code and its reason phrase as the only error
		Assert.All(results, result =>
			{
				Assert.Equal([expectedError], result.Errors);
				Assert.Empty(ValidationErrorsOf(result));
			});
	}

	[Fact]
	public async Task ToDomainResultAsyncOfT_JsonBody_ReturnsValue()
	{
		// GIVEN a 200 response with a JSON body in camel case
		using var response = NewResponse(200, """{ "prop": "1" }""", "application/json");

		// WHEN the conversion to IDomainResult<T> runs
		var result = await response.ToDomainResultAsync<TestDto>(TestContext.Current.CancellationToken);

		// THEN the result is 'Success' with the value from the body
		Assert.Equal(DomainOperationStatus.Success, result.Status);
		Assert.Equal(new TestDto("1"), result.Value);
	}

	[Fact]
	public async Task ToDomainResultAsyncOfT_NoContent_ReturnsDefaultValue()
	{
		// GIVEN a 204 response without a body
		using var response = NewResponse(204);

		// WHEN the conversion to IDomainResult<T> of a value type runs
		var result = await response.ToDomainResultAsync<int>(TestContext.Current.CancellationToken);

		// THEN the result is 'Success' with the default value
		Assert.Equal(DomainOperationStatus.Success, result.Status);
		Assert.Equal(0, result.Value);
	}

	[Fact]
	public async Task ToDomainResultAsyncOfT_BodyNotValidJson_ReturnsCriticalDependencyError()
	{
		// GIVEN a 200 response with a body that is not valid JSON
		using var response = NewResponse(200, "not JSON", "application/json");

		// WHEN the conversion to IDomainResult<T> runs
		var result = await response.ToDomainResultAsync<TestDto>(TestContext.Current.CancellationToken);

		// THEN the result is 'CriticalDependencyError' with the message of the JSON exception
		Assert.Equal(DomainOperationStatus.CriticalDependencyError, result.Status);
		Assert.Single(result.Errors);
		Assert.Null(result.Value);
	}

	[Theory]
	[MemberData(nameof(RoundTripCases))]
	public async Task ToDomainResultAsync_ResponseOfConversion_KeepsStatusAndErrors(IDomainResult source)
	{
		// GIVEN the responses of the IActionResult and the IResult conversions of a result
		var responses = new[] { await source.ToActionResult().ExecuteToJsonAsync(), await source.ToResult().ExecuteToJsonAsync() };

		foreach (var (statusCode, body) in responses)
		{
			// WHEN the conversion back to IDomainResult runs
			using var response = NewResponse(statusCode, body.GetRawText());
			var result = await response.ToDomainResultAsync(TestContext.Current.CancellationToken);

			// THEN the result has the status, the errors, and the member names of the source
			Assert.Equal(source.Status, result.Status);
			Assert.Equal(source.Errors, result.Errors);
			Assert.Equal(ValidationErrorsOf(source), ValidationErrorsOf(result));
		}
	}
	public static TheoryData<IDomainResult> RoundTripCases => new()
		{
			DomainResult.Failed([new ValidationResult("1", ["name"]), new ValidationResult("2")]),
			DomainResult.Failed("1"),
			DomainResult.NotFound("1"),
			DomainResult.Unauthorized("1"),
			DomainResult.Conflict("1"),
			DomainResult.ContentTooLarge("1"),
			DomainResult.CriticalDependencyError("1"),
		};

	#region Auxiliary methods [PRIVATE] -----------------------------------

	private static HttpResponseMessage NewResponse(int httpCode, string? body = null, string mediaType = "application/problem+json", string? reasonPhrase = null)
	{
		var response = new HttpResponseMessage((HttpStatusCode)httpCode) { ReasonPhrase = reasonPhrase };
		if (body is not null)
			response.Content = new StringContent(body, Encoding.UTF8, mediaType);
		return response;
	}

	private static async Task<IDomainResultBase[]> ToBothShapesAsync(int httpCode, string? body = null, string mediaType = "application/problem+json", string? reasonPhrase = null)
	{
		using var response = NewResponse(httpCode, body, mediaType, reasonPhrase);
		using var responseOfT = NewResponse(httpCode, body, mediaType, reasonPhrase);
		return
		[
			await response.ToDomainResultAsync(TestContext.Current.CancellationToken),
			await responseOfT.ToDomainResultAsync<TestDto>(TestContext.Current.CancellationToken),
		];
	}

	private static Dictionary<string, string[]> ValidationErrorsOf(IDomainResultBase result)
		=> ((IValidationErrorsProvider)result).ValidationErrors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());

	#endregion // Auxiliary methods [PRIVATE] -----------------------------
}
