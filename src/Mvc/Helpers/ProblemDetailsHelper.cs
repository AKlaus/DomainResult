using DomainResults.Common;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DomainResults.Mvc.Helpers;

/// <summary>
///		Builds the problem details of a failed result for the <c>IActionResult</c> and the <c>IResult</c> conversions
/// </summary>
internal static class ProblemDetailsHelper
{
	/// <summary>
	///		Creates a <typeparamref name="TValidationProblemDetails"/> for a result with validation errors, otherwise a <see cref="ProblemDetails"/> with the joined errors in 'detail'
	/// </summary>
	/// <remarks>
	///		As in the ASP.NET Core model validation response, 'errors' holds the messages keyed by member name, and 'detail' stays empty.
	/// </remarks>
	internal static ProblemDetails Create<TValidationProblemDetails>(int statusCode, string title, IDomainResultBase? errorDetails)
		where TValidationProblemDetails : HttpValidationProblemDetails, new()
	{
		if (errorDetails is IValidationErrorsProvider { ValidationErrors.Count: > 0 } provider)
		{
			var validationProblemDetails = new TValidationProblemDetails { Title = title, Status = statusCode };
			foreach (var (member, messages) in provider.ValidationErrors)
				validationProblemDetails.Errors[member] = messages.ToArray();
			return validationProblemDetails;
		}
		return new ProblemDetails
			{
				Title = title,
				Detail = errorDetails?.Errors.Any() == true ? string.Join(", ", errorDetails.Errors) : null,
				Status = statusCode
			};
	}
}
