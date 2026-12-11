using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

using DomainResults.Common;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

// ReSharper disable once CheckNamespace
namespace DomainResults.Mvc;

/// <summary>
///		Converts an <see cref="HttpResponseMessage"/> of a remote API to a domain result
/// </summary>
public static partial class HttpResponseMessageExtensions
{
	/// <summary>
	///		Returns an <see cref="IDomainResult"/> with the status that the HTTP code of the <paramref name="response"/> maps to, and the errors from its <see cref="ProblemDetails"/> body
	/// </summary>
	/// <remarks>
	///		2xx maps to <see cref="DomainOperationStatus.Success"/>, 400 and 422 to <see cref="DomainOperationStatus.Failed"/>, 401 and 403 to <see cref="DomainOperationStatus.Unauthorized"/>,
	///		404 to <see cref="DomainOperationStatus.NotFound"/>, 409 to <see cref="DomainOperationStatus.Conflict"/>, 413 to <see cref="DomainOperationStatus.ContentTooLarge"/>,
	///		and any other code, 5xx included, to <see cref="DomainOperationStatus.CriticalDependencyError"/>.
	///		A 5xx says that the remote API failed, which is a failed dependency call for the caller. Any other code is a response that the caller cannot use, which is a failed call too.
	///		The mapping does not read <see cref="HttpCodeConvention"/>, because it holds the conventions of the caller's own API.
	///		An <see cref="HttpValidationProblemDetails"/> body gives one error for each message in 'errors'. A <see cref="DomainOperationStatus.Failed"/> result keeps the member names as validation errors.
	///		A <see cref="ProblemDetails"/> body gives 'detail' as one error, or 'title' when 'detail' is empty. Other content gives no errors.
	///		The <c>IActionResult</c> and <c>IResult</c> conversions join several errors without member names into 'detail', so they come back as one error.
	/// </remarks>
	/// <param name="response"> The response of the remote API </param>
	/// <param name="cancellationToken"> The token to cancel reading the body </param>
	public static async Task<IDomainResult> ToDomainResultAsync(this HttpResponseMessage response, CancellationToken cancellationToken = default)
	{
		var status = ToStatus(response.StatusCode);
		if (status == DomainOperationStatus.Success)
			return DomainResult.Success();

		var problemDetails = await ReadProblemDetailsAsync(response.Content, cancellationToken).ConfigureAwait(false);
		if (problemDetails?.Errors is { Count: > 0 } errors)
		{
			var failed = DomainResult.Failed(ToValidationResults(errors));
			return status == DomainOperationStatus.Failed ? failed : new DomainResult(status, failed.Errors);
		}

		var message = !string.IsNullOrEmpty(problemDetails?.Detail) ? problemDetails.Detail : problemDetails?.Title;
		return new DomainResult(status, string.IsNullOrEmpty(message) ? [] : [message]);
	}

	/// <summary>
	///		Options of the JSON bodies, the same as <c>ReadFromJsonAsync()</c> uses
	/// </summary>
	private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

	private static DomainOperationStatus ToStatus(HttpStatusCode statusCode)
		=> (int)statusCode switch
		{
			>= 200 and <= 299	=> DomainOperationStatus.Success,
			400 or 422			=> DomainOperationStatus.Failed,
			401 or 403			=> DomainOperationStatus.Unauthorized,
			404					=> DomainOperationStatus.NotFound,
			409					=> DomainOperationStatus.Conflict,
			413					=> DomainOperationStatus.ContentTooLarge,
			_					=> DomainOperationStatus.CriticalDependencyError,
		};

	/// <summary>
	///		Reads the fields of a JSON body, or returns <see langword="null"/> for other content
	/// </summary>
	private static async Task<ProblemDetailsBody?> ReadProblemDetailsAsync(HttpContent content, CancellationToken cancellationToken)
	{
		if (!IsJson(content.Headers.ContentType))
			return null;
		try
		{
			var body = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
			return await JsonSerializer.DeserializeAsync<ProblemDetailsBody>(body, JsonOptions, cancellationToken).ConfigureAwait(false);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	/// <summary>
	///		Checks for <c>application/json</c>, <c>application/problem+json</c>, or another media type with the <c>+json</c> suffix
	/// </summary>
	private static bool IsJson(MediaTypeHeaderValue? contentType)
		=> contentType?.MediaType is { } mediaType
		   && (mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
		       || mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase));

	/// <summary>
	///		Converts the 'errors' of a body to one <see cref="ValidationResult"/> for each message. An empty key gives no member name.
	/// </summary>
	private static IEnumerable<ValidationResult> ToValidationResults(IDictionary<string, string[]> errors)
		=> from pair in errors
		   from message in pair.Value ?? []
		   select new ValidationResult(message, pair.Key.Length > 0 ? [pair.Key] : null);

	/// <summary>
	///		The fields of a <see cref="ProblemDetails"/> or an <see cref="HttpValidationProblemDetails"/> body that give the errors
	/// </summary>
	/// <remarks>
	///		<see cref="HttpValidationProblemDetails"/> does not fit, because its constructor sets a 'title' that the body may not have.
	/// </remarks>
	private sealed record ProblemDetailsBody(string? Title, string? Detail, Dictionary<string, string[]>? Errors);
}
