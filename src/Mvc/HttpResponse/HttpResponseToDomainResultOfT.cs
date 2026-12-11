using System.Text.Json;

using DomainResults.Common;

using Microsoft.AspNetCore.Mvc;

// ReSharper disable once CheckNamespace
namespace DomainResults.Mvc;

public static partial class HttpResponseMessageExtensions
{
	/// <summary>
	///		Returns an <see cref="IDomainResult{T}"/> with the value from the JSON body of a 2xx <paramref name="response"/>, or the status and errors of <see cref="ToDomainResultAsync(HttpResponseMessage, CancellationToken)"/>
	/// </summary>
	/// <remarks>
	///		A 2xx response without a body, such as 204 (No Content), gives <see cref="DomainOperationStatus.Success"/> with the default value of <typeparamref name="T"/>.
	///		A 2xx body that is not valid JSON for <typeparamref name="T"/> gives <see cref="DomainOperationStatus.CriticalDependencyError"/> with the message of the <see cref="JsonException"/>.
	///		The status and the errors of other codes are the same as <see cref="ToDomainResultAsync(HttpResponseMessage, CancellationToken)"/> gives, the <see cref="ProblemDetails"/> body included.
	/// </remarks>
	/// <typeparam name="T"> The type of the value in the body </typeparam>
	/// <param name="response"> The response of the remote API </param>
	/// <param name="cancellationToken"> The token to cancel reading the body </param>
	/// <example>
	/// <code>
	/// using var response = await httpClient.GetAsync("invoices/1", cancellationToken);
	/// var (invoice, details) = await response.ToDomainResultAsync&lt;InvoiceResponseDto&gt;(cancellationToken);
	/// </code>
	/// </example>
	public static async Task<IDomainResult<T>> ToDomainResultAsync<T>(this HttpResponseMessage response, CancellationToken cancellationToken = default)
	{
		if (ToStatus(response.StatusCode) != DomainOperationStatus.Success)
			return DomainResult<T>.From(await response.ToDomainResultAsync(cancellationToken).ConfigureAwait(false));

		var body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
		if (body.Length == 0)
			return DomainResult<T>.Success(default!);
		try
		{
			return DomainResult<T>.Success(JsonSerializer.Deserialize<T>(body, JsonOptions)!);
		}
		catch (JsonException exception)
		{
			return DomainResult<T>.CriticalDependencyError(exception.Message);
		}
	}
}
