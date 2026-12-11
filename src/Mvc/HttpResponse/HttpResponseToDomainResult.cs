using System.ComponentModel.DataAnnotations;
using System.Globalization;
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
	///		A later version can map some of these codes to new <see cref="DomainOperationStatus"/> values.
	///		The mapping does not read <see cref="HttpCodeConvention"/>, because it holds the conventions of the caller's own API.
	///		An <see cref="HttpValidationProblemDetails"/> body gives one error for each message in 'errors'. A <see cref="DomainOperationStatus.Failed"/> result keeps the member names as validation errors.
	///		Another shape of 'errors', such as the list of RFC 9457, gives no errors, and 'detail' or 'title' gives the error.
	///		A <see cref="ProblemDetails"/> body gives 'detail' as one error, or 'title' when 'detail' is empty.
	///		A body without an error, other content included, gives the HTTP code and its reason phrase as the error, such as "502 Bad Gateway".
	///		The <c>IActionResult</c> and <c>IResult</c> conversions join several errors without member names into 'detail', so they come back as one error.
	/// </remarks>
	/// <param name="response"> The response of the remote API </param>
	/// <param name="cancellationToken"> The token to cancel reading the body </param>
	/// <example>
	/// <code>
	/// using var response = await httpClient.DeleteAsync("invoices/1", cancellationToken);
	/// IDomainResult result = await response.ToDomainResultAsync(cancellationToken);
	/// </code>
	/// </example>
	public static async Task<IDomainResult> ToDomainResultAsync(this HttpResponseMessage response, CancellationToken cancellationToken = default)
	{
		var status = ToStatus(response.StatusCode);
		if (status == DomainOperationStatus.Success)
			return DomainResult.Success();

		var problemDetails = await ReadProblemDetailsAsync(response.Content, cancellationToken).ConfigureAwait(false);
		if (problemDetails is not null && ToValidationResults(problemDetails.Errors) is { Length: > 0 } validationResults)
		{
			var failed = DomainResult.Failed(validationResults);
			return status == DomainOperationStatus.Failed ? failed : new DomainResult(status, failed.Errors);
		}

		var message = !string.IsNullOrEmpty(problemDetails?.Detail) ? problemDetails.Detail : problemDetails?.Title;
		return new DomainResult(status, [!string.IsNullOrEmpty(message) ? message : ToHttpCodeError(response)]);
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
			// Far from ideal: this arm also takes codes with a closer meaning, such as 410 (Gone) and 412 (Precondition Failed).
			// It stays until new DomainOperationStatus values give these codes their own arms.
			_					=> DomainOperationStatus.CriticalDependencyError,
		};

	/// <summary>
	///		Describes the HTTP code of a response without an error in its body, such as "502 Bad Gateway"
	/// </summary>
	/// <remarks>
	///		.NET gives the standard reason phrase of a known code when the response has none, as on HTTP/2. An unknown code, such as 599, gives the number only.
	/// </remarks>
	private static string ToHttpCodeError(HttpResponseMessage response)
		=> string.IsNullOrEmpty(response.ReasonPhrase)
			? ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture)
			: $"{(int)response.StatusCode} {response.ReasonPhrase}";

	/// <summary>
	///		Reads the fields of a JSON body, or returns <see langword="null"/> for other content or a body that is not valid JSON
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

	private static bool IsJson(MediaTypeHeaderValue? contentType)
		=> contentType?.MediaType is { } mediaType
		   && (mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
		       || mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase));

	/// <summary>
	///		Converts the string arrays of an 'errors' object to one <see cref="ValidationResult"/> for each message
	/// </summary>
	/// <remarks>
	///		An empty key gives no member name.
	/// </remarks>
	private static ValidationResult[] ToValidationResults(JsonElement errors)
		=> errors.ValueKind != JsonValueKind.Object
			? []
			: (from member in errors.EnumerateObject()
			   where member.Value.ValueKind == JsonValueKind.Array
			   from message in member.Value.EnumerateArray()
			   where message.ValueKind == JsonValueKind.String
			   select new ValidationResult(message.GetString(), member.Name.Length > 0 ? [member.Name] : null)).ToArray();

	/// <summary>
	///		The fields of a <see cref="ProblemDetails"/> or an <see cref="HttpValidationProblemDetails"/> body that give the errors
	/// </summary>
	/// <remarks>
	///		<see cref="HttpValidationProblemDetails"/> does not fit, because its constructor sets a 'title' that the body may not have.
	///		'errors' stays a <see cref="JsonElement"/>, because a shape other than an object of string arrays must not fail the whole body.
	/// </remarks>
	private sealed record ProblemDetailsBody(string? Title, string? Detail, JsonElement Errors);
}
