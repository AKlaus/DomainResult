# DomainResult

**NuGet for decoupling domain operation results from IActionResult and IResult types of ASP.NET Web API (the Result Pattern implementation for ASP.NET).**

![CI](https://github.com/AKlaus/DomainResult/workflows/CI/badge.svg)
[![Test Coverage](https://coveralls.io/repos/github/AKlaus/DomainResult/badge.svg?branch=master)](https://coveralls.io/github/AKlaus/DomainResult?branch=master)
[![DomainResult NuGet version](https://img.shields.io/nuget/v/DomainResult.svg?style=flat&label=nuget%3A%20DomainResult)](https://www.nuget.org/packages/DomainResult)
[![DomainResult.Common NuGet version](https://img.shields.io/nuget/v/DomainResult.Common.svg?style=flat&label=nuget%3A%20DomainResult.Common)](https://www.nuget.org/packages/DomainResult.Common)
[![Downloads](https://img.shields.io/nuget/dt/DomainResult.Common.svg?style=flat)](https://www.nuget.org/packages/DomainResult.Common)


Two tiny NuGet packages for applying the _Result Pattern_ to [ASP.NET Web API](https://dotnet.microsoft.com/apps/aspnet/apis) apps, helping with separation of the services in the _Domain Layer_ (aka _Business Layer_) from the _Application Layer_:

- eliminating dependency on _Microsoft.AspNetCore.*_ ([IActionResult](https://docs.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.mvc.iactionresult) and [IResult](https://docs.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.http.iresult) in particular) in the _Domain Layer_ (usually a separate project);
- mapping various responses from the _Domain Layer_ to appropriate [ActionResult](https://docs.microsoft.com/en-us/aspnet/core/web-api/action-return-types) in classic Web API controllers or [IResult](https://devblogs.microsoft.com/dotnet/asp-net-core-updates-in-net-6-preview-7/#added-iresult-implementations-for-producing-common-http-responses) in the [minimal API](https://docs.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis).

### Content:

- [Basic use-case](#basic-use-case)
- [Quick start](#quick-start)
- ['DomainResult.Common' package. Returning result from Domain Layer method](#domainresultcommon-package-returning-result-from-domain-layer-method)
  - [Examples (Domain layer)](#examples-domain-layer)
  - [Type conversion](#type-conversion)
  - [Throwing exceptions on failures](#throwing-exceptions-on-failures)
- ['DomainResult' package](#domainresult-package)
  - [Conversion to IActionResult](#conversion-to-iactionresult)
  - [Conversion to IResult (minimal API)](#conversion-to-iresult-minimal-api)
  - [Conversion from an HTTP response](#conversion-from-an-http-response)
- [Custom Problem Details output](#custom-problem-details-output)
  - [Custom response for 2xx HTTP codes](#custom-response-for-2xx-http-codes)
    - [Example (custom response for IActionResult)](#example-custom-response-for-iactionresult)
    - [Example (custom response for IResult)](#example-custom-response-for-iresult)
  - [Custom error handling](#custom-error-handling)
  - [App-wide customisation](#app-wide-customisation)
- [Alternative solutions](#alternative-solutions)

## Basic use-case

For a _Domain Layer_ method like this:

```csharp
public async Task<(InvoiceResponseDto, IDomainResult)> GetInvoice(int invoiceId)
{
    if (invoiceId < 0)
        // Returns a validation error
        return IDomainResult.Failed<InvoiceResponseDto>("Try harder");

    var invoice = await DataContext.Invoices.FindAsync(invoiceId);

    if (invoice == null)
        // Returns a Not Found response
        return IDomainResult.NotFound<InvoiceResponseDto>();

    // Returns the invoice
    return IDomainResult.Success(invoice);
}
```

or if you're against [ValueTuple](https://docs.microsoft.com/en-us/dotnet/api/system.valuetuple) or static methods on interfaces ([added in C# 8](https://docs.microsoft.com/en-us/dotnet/csharp/tutorials/default-interface-methods-versions#provide-parameterization)), then a more traditional method signature:

```csharp
public async Task<IDomainResult<InvoiceResponseDto>> GetInvoice(int invoiceId)
{
    if (invoiceId < 0)
        // Returns a validation error
        return DomainResult.Failed<InvoiceResponseDto>("Try harder");

    var invoice = await DataContext.Invoices.FindAsync(invoiceId);

    if (invoice == null)
        // Returns a Not Found response
        return DomainResult.NotFound<InvoiceResponseDto>();

    // Returns the invoice
    return DomainResult.Success(invoice);
}
```

The _Web API_ controller method would look like:

```csharp
[ProducesResponseType(typeof(InvoiceResponseDto), StatusCodes.Status200OK)]
[ProducesResponseType(StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status404NotFound)]
public Task<IActionResult> GetInvoice(int invoiceId)
{
    return _service.GetInvoice(invoiceId).ToActionResult();
}
```

or use [ActionResult&lt;T&gt;](https://docs.microsoft.com/en-us/aspnet/core/web-api/action-return-types#actionresultt-type) (see [comparison with IActionResult](https://stackoverflow.com/a/54371053/968003))

```csharp
[ProducesResponseType(StatusCodes.Status200OK)]
[ProducesResponseType(StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status404NotFound)]
public Task<ActionResult<InvoiceResponseDto>> GetInvoice(int invoiceId)
{
    return _service.GetInvoice(invoiceId).ToActionResultOfT();
}
```

or for the _Minimal APIs_ convert to [IResult](https://devblogs.microsoft.com/dotnet/asp-net-core-updates-in-net-6-preview-7/#added-iresult-implementations-for-producing-common-http-responses):

```csharp
app.MapGet("Invoice", (int invoiceId) => _service.GetInvoice(invoiceId).ToResult())
   .ProducesProblem(StatusCodes.Status400BadRequest)
   .ProducesProblem(StatusCodes.Status404NotFound);
```

`ToResult()` returns `Task<Results<Ok<InvoiceResponseDto>, NoContent, ProblemHttpResult>>`, so OpenAPI gets the `200 OK` response with its type from the return type.

The above returns:

- HTTP code `200 OK` along with an instance of `InvoiceResponseDto` on successful executions.
- Non-2xx codes wrapped in [ProblemDetails](https://docs.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.mvc.problemdetails) (as per [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457)):
  - HTTP code `400 Bad Request` with a message "_Try harder_" when the invoice ID < 0 (the HTTP code can be configured to `422 Unprocessable Entity`).
  - HTTP code `404 Not Found` for incorrect invoice IDs.

## Quick start

- Install [DomainResult](https://www.nuget.org/packages/DomainResult) NuGet package for the _Web API_ project.
- Install [DomainResult.Common](https://www.nuget.org/packages/DomainResult.Common) NuGet package for the _Domain Layer_ (aka _Business Layer_) projects. If the _Domain Layer_ is inside the _Web API_ project, then skip this step.
- Follow the documentation below, `samples` in the repo and common sense.

`DomainResult` targets `.NET 8-11` (for .NET v3 – v7 support see older versions of the library). `DomainResult.Common` targets `.NET Standard 2.1`.

## 'DomainResult.Common' package. Returning result from Domain Layer method

A tiny package with no dependency on `Microsoft.AspNetCore.*` namespaces that provides:

- data types for returning from domain operations (wraps up the returned value and adds operation status with error messages if applicable);
- static factory methods to form the desired response.

It's built around `IDomainResult` interface that has these properties:

```csharp
IReadOnlyCollection<string> Errors { get; } // Collection of error messages if any
string Error { get; }                       // Error messages (if any) joined into a line for simplicity
bool IsSuccess { get; }                     // Flag, whether the current status is successful or not
DomainOperationStatus Status { get; }       // Current status of the domain operation: Success, Failed, NotFound, Unauthorized, etc.
```

And `IDomainResult<T>` interface that also adds

```csharp
// Value returned by the domain operation
T Value { get; }
// Returns `true` and the value if the status is successful
bool TryGetValue(out T value);
// Splits the result into the value and the status
var (value, state) = result;
```

It has **60+ static factory methods** to return a successful or unsuccessful result from the domain method with one of the following types:

| Returned type        | Returned type wrapped in `Task` |
|----------------------|---------------------------------|
| `IDomainResult`      | `Task<IDomainResult>`           |
| `IDomainResult<T>`   | `Task<IDomainResult<T>>`        |
| `(T, IDomainResult)` | `Task<(T, IDomainResult)>`      |

### Examples (Domain layer):

```csharp
// Successful result with no value
IDomainResult res = IDomainResult.Success();        // res.Status is 'Success'
// Successful result with an int
(value, state) = IDomainResult.Success(10);         // value = 10; state.Status is 'Success'
// The same but wrapped in a task
var res = IDomainResult.SuccessTask(10);            // res is Task<(int, IDomainResult)>
// Implicit conversion
DomainResult<int> res = 10;                         // res.Value = 10; res.Status is 'Success'

// Error message
IDomainResult res = IDomainResult.Failed("Ahh!");   // res.Status is 'Failed' and res.Errors = new []{ "Ahh!" }
// Error when expected an int
(value, state) = IDomainResult.Failed<int>("Ahh!"); // value = 0, state.Status is 'Failed' and state.Errors = new []{ "Ahh!" }

// 'Not Found' acts like the errors
(value, state) = IDomainResult.NotFound<int>();     // value = 0, state.Status is 'NotFound'
Task<(int val, IDomainResult state)> res = IDomainResult.NotFoundTask<int>();  // value = 0, state.Status is 'NotFound'

// 'Unauthorized' response
(value, state) = IDomainResult.Unauthorized<int>(); // value = 0, state.Status is 'Unauthorized'

// `Conflict()`, `ContentTooLarge()` and `CriticalDependencyError()` follow the same pattern
```

_Notes_:

- The class of the factory method sets the returned type. `IDomainResult.Failed<T>()` returns `(T, IDomainResult)`, and `DomainResult.Failed<T>()` returns `IDomainResult<T>`. The same applies to the other statuses.
- The `Task` suffix on the factory methods indicates that the returned type is wrapped in a `Task` (e.g. `SuccessTask()`, `FailedTask()`, `NotFoundTask()`, `UnauthorizedTask()`).
- All factory methods of unsuccessful results take an optional `string` message. `Failed()` and `NotFound()` also take `IEnumerable<string>`.
- `Failed()` also takes [`IEnumerable<ValidationResult>`](https://docs.microsoft.com/en-us/dotnet/api/system.componentmodel.dataannotations.validationresult). Then `Errors` shows the member names in brackets, and a cast to `IValidationErrorsProvider` gives the messages keyed by member name.

### Type conversion
Type conversion comes in handy for propagating errors from nested method calls, e.g. from `IDomainResult` to `IDomainResult<T>`, or the other way around, etc.

```csharp
IDomainResult failedResult = IDomainResult.Failed("Ahh!");

IDomainResult<int>  resOfInt  = failedResult.To<int>();             // from IDomainResult to IDomainResult<T>
IDomainResult<long> resOfLong = resOfInt.To<long>();                // from IDomainResult<T> to IDomainResult<V>

DomainResult<int> resFromTuple = (default, failedResult);           // from IDomainResult to DomainResult<T>

Task<IDomainResult> failedResultTask = IDomainResult.FailedTask("Ahh!");
Task<IDomainResult<int>>    resOfInt = failedResultTask.To<int>();  // from Task<IDomainResult> to Task<IDomainResult<T>>

ValueTask<IDomainResult> failedResultValueTask = ValueTask.FromResult(failedResult);
Task<IDomainResult<int>> resOfIntTask = failedResultValueTask.To<int>(); // from ValueTask<IDomainResult> to Task<IDomainResult<T>>

Task<IDomainResult<long>> resOfLongTask = resOfIntTask.To<int, long>();  // from Task<IDomainResult<T>> to Task<IDomainResult<V>>, needs both types
```
Note that returning [Tuple](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/value-tuples) types drastically simplifies type conversions. 

### Throwing exceptions on failures
In some cases, throwing an exception on failed statuses is the desired behaviour. Use `ThrowIfNoSuccess()` extension method to interrupt the flow with `DomainResultException` exception if the `IDomainResult.IsSuccess == false`:

```csharp
var failedResult = IDomainResult.Failed("Ahh!");
failedResult.ThrowIfNoSuccess();                    // DomainResultException is thrown here 
failedResult.ThrowIfNoSuccess<CustomException>();   // CustomException is thrown here 
```

For a result with a value, the method returns the value on success. A custom exception then needs both types:

```csharp
(int, IDomainResult) result = IDomainResult.Success(10);
int value = result.ThrowIfNoSuccess();                       // Returns 10. On failure, throws DomainResultException
int value = result.ThrowIfNoSuccess<int, CustomException>(); // Returns 10. On failure, throws CustomException
```

The method also takes a `Task` or a `ValueTask` of the domain result, and returns a `Task`.

## 'DomainResult' package

**Converts a `IDomainResult`-based object to various `IActionResult` and `IResult`-based types providing 20+ static extension methods, and an `HttpResponseMessage` back to a `IDomainResult`.**

The mapping rules are built around `IDomainResult.Status`:

| `IDomainResult.Status`    | Returned `IActionResult`/`IResult` type with default HTTP code                                                                                                                                                                                                 |
|---------------------------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `Success`                 | If no value or a `null` value is returned then `204 NoContent` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/204)), otherwise - `200 OK` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/200)), a default value (e.g. `0` or `false`) included. Supports custom codes (e.g. `201 Created`) |
| `NotFound`                | HTTP code `404 NotFound` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/404))                                                                                                                                                                |
| `Failed`                  | HTTP code `400` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/400)) or can be configured to `422` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/422)) or any other code                                                  |
| `Unauthorized`            | HTTP code `403 Forbidden` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/403))                                                                                                                                                               |
| `Conflict`                | HTTP code `409 Conflict` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/409))                                                                                                                                                                |
| `ContentTooLarge`         | HTTP code `413 Content Too Large` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/413))                                                                                                                                                       |
| `CriticalDependencyError` | HTTP code `503 Service Unavailable` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/503))                                                                                                                                                     |

A failed result from `ValidationResult` items keeps the HTTP code of `Failed`, but returns `ValidationProblemDetails` (`HttpValidationProblemDetails` for `IResult`), as ASP.NET Core model validation does. Other results put their messages in `detail`. Without `type` and `traceId`, the two bodies are:

```jsonc
// IDomainResult.Failed("Ahh!")
{ "title": "Bad Request", "status": 400, "detail": "Ahh!" }
// IDomainResult.Failed(new[] { new ValidationResult("Ahh!", new[] { "Name" }) })
{ "title": "Bad Request", "status": 400, "errors": { "Name": [ "Ahh!" ] } }
```

A message without a member name goes under the key `""`. In OpenAPI, declare the validation response with `.ProducesValidationProblem()` on a minimal-API endpoint, or `[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]` on a controller action.

Note: `DomainResult` package has dependency on `Microsoft.AspNetCore.*` namespace and `DomainResult.Common` package.

### Conversion to IActionResult

For classic Web API controllers, call the following extension methods on a `IDomainResult` value:

| Returned type     | Returned type wrapped in `Task` | Extension method            |
|-------------------|---------------------------------|-----------------------------|
| `IActionResult`   | `Task<IActionResult>`           | `ToActionResult()`          |
| `IActionResult`   | `Task<IActionResult>`           | `ToCustomActionResult()`    |
| `ActionResult<T>` | `Task<ActionResult<T>>`         | `ToActionResultOfT()`       |
| `ActionResult<T>` | `Task<ActionResult<T>>`         | `ToCustomActionResultOfT()` |

The methods also take a `ValueTask` of the domain result, such as `ValueTask<IDomainResult<T>>`, and return a `Task`.

#### Examples (IActionResult conversion)

```csharp
// Returns `IActionResult` with HTTP code `204 NoContent` on success
IDomainResult.ToActionResult();
// The same as above, but returns `Task<IActionResult>` with no need in 'await'
Task<IDomainResult>.ToActionResult();

// Returns `IActionResult` with HTTP code `200 Ok` along with the value
IDomainResult<T>.ToActionResult();
(T, IDomainResult).ToActionResult();
// As above, but returns `Task<IActionResult>` with no need in 'await'
Task<IDomainResult<T>>.ToActionResult();
Task<(T, IDomainResult)>.ToActionResult();

// Returns `ActionResult<T>` with HTTP code `200 Ok` along with the value
IDomainResult<T>.ToActionResultOfT();
(T, IDomainResult).ToActionResultOfT();
// As above, but returns `Task<ActionResult<T>>` with no need in 'await'
Task<IDomainResult<T>>.ToActionResultOfT();
Task<(T, IDomainResult)>.ToActionResultOfT();

// A `ValueTask` of any shape above returns a `Task` too
ValueTask<IDomainResult<T>>.ToActionResult();
```

### Conversion to IResult (minimal API)

For the modern [minimal API](https://docs.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis), call `ToResult()` extension method on a `IDomainResult` value to return the corresponding `IResult` instance.

The conversions return [`Results<...>`](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/responses#resultstresult1-tresultn) unions of typed results, which implement `IResult`.
The minimal API reads the success responses and their types from the return type, so an endpoint needs no `.Produces<T>()`.
The problem responses still need `.ProducesProblem()`, because `HttpCodeConvention` sets their HTTP codes at run time.
On .NET 9, a `Task<Results<...>>` return type also adds a `200` response typed as the `Results<...>` union.

| Returned type                                  | Returned type wrapped in `Task`                      | Extension methods  |
|------------------------------------------------|------------------------------------------------------|--------------------|
| `Results<NoContent, ProblemHttpResult>`        | `Task<Results<NoContent, ProblemHttpResult>>`        | `ToResult()`       |
| `Results<Ok<T>, NoContent, ProblemHttpResult>` | `Task<Results<Ok<T>, NoContent, ProblemHttpResult>>` | `ToResult()`       |
| `Results<TResult, ProblemHttpResult>`          | `Task<Results<TResult, ProblemHttpResult>>`          | `ToCustomResult()` |

The methods also take a `ValueTask` of the domain result, such as `ValueTask<IDomainResult<T>>`, and return a `Task`.

#### Examples (IResult conversion)

```csharp
// Returns `Results<NoContent, ProblemHttpResult>` with HTTP code `204 NoContent` on success
IDomainResult.ToResult();
// The same as above, but returns `Task<Results<NoContent, ProblemHttpResult>>` with no need in 'await'
Task<IDomainResult>.ToResult();

// Returns `Results<Ok<T>, NoContent, ProblemHttpResult>` with HTTP code `200 Ok` along with the value
IDomainResult<T>.ToResult();
(T, IDomainResult).ToResult();
// As above, but returns `Task<Results<Ok<T>, NoContent, ProblemHttpResult>>` with no need in 'await'
Task<IDomainResult<T>>.ToResult();
Task<(T, IDomainResult)>.ToResult();

// A `ValueTask` of any shape above returns a `Task` too
ValueTask<IDomainResult<T>>.ToResult();
```

### Conversion from an HTTP response

A service that calls another API can turn the `HttpResponseMessage` back into a domain result with `ToDomainResultAsync()` or `ToDomainResultAsync<T>()`. The HTTP code gives the status, and a Problem Details body gives the errors.

| HTTP code      | `IDomainResult.Status`    |
|----------------|---------------------------|
| 2xx            | `Success`                 |
| 400, 422       | `Failed`                  |
| 401, 403       | `Unauthorized`            |
| 404            | `NotFound`                |
| 409            | `Conflict`                |
| 413            | `ContentTooLarge`         |
| Any other code | `CriticalDependencyError` |

The mapping does not read `HttpCodeConvention`. An empty 2xx body gives `Success` with the default value of `T`, and invalid JSON for `T` gives `CriticalDependencyError`.

```csharp
using var response = await httpClient.GetAsync("invoices/1");
IDomainResult<InvoiceResponseDto> result = await response.ToDomainResultAsync<InvoiceResponseDto>();
// Or deconstruct it into the value and the status
var (invoice, details) = await response.ToDomainResultAsync<InvoiceResponseDto>();
```

## Custom Problem Details output

There are ways to tune the Problem Details output, case-by-case or for the whole app.

### Custom response for 2xx HTTP codes

When returning a standard `200` or `204` HTTP code is not enough, there are extension methods to knock yourself out:
- `ToCustomActionResult()` and `ToCustomActionResultOfT()` for returning `IActionResult`
- `ToCustomResult()` for returning `Results<TResult, ProblemHttpResult>`, where `TResult` is the type that the custom conversion returns

The custom conversion runs for a `null` value too, and decides the response itself.

Examples of returning [201 Created](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/201) along with a location header field pointing to the created resource (as per [RFC7231](https://tools.ietf.org/html/rfc7231#section-7.2)):

#### Example (custom response for IActionResult)

```csharp
[HttpPost]
[ProducesResponseType(StatusCodes.Status201Created)]
public ActionResult<int> CreateItem(CreateItemDto dto)
{
  // Service method for creating an item and returning its ID.
  // Can return any of the IDomainResult types (e.g. (int, IDomainResult, IDomainResult<int>, Task<...>, etc).
  var result = _service.CreateItem(dto);
  // Custom conversion of the successful response only. For others, it returns standard 4xx HTTP codes
  return result.ToCustomActionResultOfT(
            // On success returns '201 Created' with a link to '/{id}' route in HTTP headers
            val => CreatedAtAction(nameof(GetById), new { id = val }, val)
        );
}

// Returns an entity by ID
[HttpGet("{id}")]
public IActionResult GetById([FromRoute] int id)
{
	...
}
```

It works with any of extensions in `Microsoft.AspNetCore.Mvc.ControllerBase`. Here are some:

- [AcceptedAtAction](https://docs.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.mvc.controllerbase.acceptedataction) and [AcceptedAtRoute](https://docs.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.mvc.controllerbase.acceptedatroute) for HTTP code [202 Accepted](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/202);
- [File](https://docs.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.mvc.controllerbase.File) or [PhysicalFile](https://docs.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.mvc.controllerbase.PhysicalFile) for returning `200 OK` with the specified `Content-Type`, and the specified file name;
- [Redirect](https://docs.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.mvc.controllerbase.Redirect), [RedirectToRoute](https://docs.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.mvc.controllerbase.RedirectToRoute), [RedirectToAction](https://docs.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.mvc.controllerbase.RedirectToAction) for returning [302 Found](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/302) with various details.

#### Example (custom response for IResult)

A similar example for a custom response with the minimal API would look like this

```csharp
app.MapPost("/",
            () => _service.CreateItem(dto)
                          .ToCustomResult(val => TypedResults.CreatedAtRoute(val, "GetById", new { id = val }))
           )
```

OpenAPI gets the `201 Created` response with its type from `CreatedAtRoute<T>`.
To describe several success responses, return a `Results<...>` union from the custom conversion.

### Custom error handling

The default HTTP codes for the supported statuses (`Failed`, `NotFound`, etc.) are defined in the `HttpCodeConvention` class. The default values are:

```csharp
// The HTTP code to return when a request 'failed' (also can be 422)
int FailedHttpCode { get; set; }                  = 400;
// The 'title' property of the returned JSON on HTTP code 400
string FailedProblemDetailsTitle { get; set; }    = "Bad Request";

// The HTTP code to return when a record not found
int NotFoundHttpCode { get; set; }                = 404;
// The 'title' property of the returned JSON on HTTP code 404
string NotFoundProblemDetailsTitle { get; set; }  = "Not Found";

// ...and so on for `Unauthorized` (403), `Conflict` (409), `Content Too Large` (413), `CriticalDependencyError` (503), etc.
```

Feel free to change them (hmm... remember they're static, with all the pros and cons). The reasons you may want it:

- Localisation of the titles
- Favour [422](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/422) HTTP code instead of [400](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/400) (see opinions [here](https://stackoverflow.com/a/52098667/968003) and [here](https://stackoverflow.com/a/20215807/968003)).

The extension methods also support a custom response for special cases when the `IDomainResult.Status` requires a different handler:

For the classic controllers:
```csharp
[HttpGet("[action]")]
[ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
public Task<ActionResult<int>> GetFailedWithCustomStatusAndMessage()
{
  var res = _service.GetFailedWithNoMessage();
  return res.ToActionResultOfT(
            (problemDetails, state) =>
            {
              if (state.Errors?.Any() == true)
                return;
              problemDetails.Status = 422;      // Replace the default 400 code
              problemDetails.Title = "D'oh!";   // Replace the default 'Bad Request' title
              problemDetails.Detail = "I wish devs put more efforts into it...";   // Custom message
            });
}
```
The same for the minimal API:
```csharp
app.MapGet("/", 
           () => _service.GetFailedWithNoMessage()
                         .ToResult((problemDetails, state) =>
                            {
                                if (state.Errors.Any())
                                    return;
                                problemDetails.Status = 422;
                                problemDetails.Title = "D'oh!";
                                problemDetails.Detail = "I wish devs put more efforts into it...";
                            }))
```

Both conversions set `type` to the RFC link that ASP.NET Core has for the HTTP code, unless the `errorAction` sets it.

### App-wide customisation

Both conversions apply the `AddProblemDetails()` customisation to every error response. For example, to put the request in `instance`:

```csharp
builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Instance = $"{context.HttpContext.Request.Method} {context.HttpContext.Request.Path}");
```

The customisation runs after the `errorAction`. If both set a field, the value of the customisation wins.

The `IActionResult` conversion builds the response with the MVC `ProblemDetailsFactory`, as `ControllerBase.Problem()` does.
The `IResult` conversion writes it with the `IProblemDetailsService`. So the two responses differ in three details:

|                                                                       | `IActionResult` conversion                        | `IResult` conversion                               |
|-----------------------------------------------------------------------|---------------------------------------------------|----------------------------------------------------|
| `traceId`                                                             | Always                                            | Only with `AddProblemDetails()` on .NET 9 or later |
| Custom `IProblemDetailsWriter`                                        | Does not apply, as for `ControllerBase.Problem()` | Applies                                            |
| The customisation reads the `errorAction` extensions and the `errors` | No                                                | Yes                                                |

#### Logging error responses

The library does not log. To log every error response of both conversions, log in the customisation:

```csharp
builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
    {
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>();
        logger.LogWarning("{Status} {Title}: {Detail}",
            context.ProblemDetails.Status, context.ProblemDetails.Title, context.ProblemDetails.Detail);
    });
```

The customisation runs for every `ProblemDetails` response of the app.
So it also logs invalid model state and the responses of `UseExceptionHandler()`.
The exception handler has already logged its exception, so each unhandled exception gets a second entry.

A custom MVC `ProblemDetailsFactory` can log too, but only the `IActionResult` conversion calls it.

## Alternative solutions

The problem solved here is not unique, so how does _DomainResult_ stand out?

- **Simple**. A handful of statuses, one call to convert (`ToActionResult()` or `ToResult()`), and nothing to configure.
- **The right HTTP response out-of-the-box**. Each status has its own HTTP code, and the unsuccessful ones return _Problem Details_. Many popular result libraries leave this mapping to you.
- **Clean _Domain Layer_**. Return a `(T, IDomainResult)` tuple or `IDomainResult<T>`, with no dependency on ASP.NET Core.
- **Both controllers and the minimal API**. The latter gets typed `Results<...>`, so OpenAPI sees the success responses with no `.Produces<T>()`.
- **Flexible when you need it**. Tune the response of one endpoint, or of the whole app.
- **Works both ways**. Converts an `HttpResponseMessage` of a remote API back to a domain result.

| Library | Downloads in 2026 | Good for | Why _DomainResult_ instead |
|---|---:|---|---|
| [ErrorOr](https://github.com/error-or/error-or) | 8.8M | A fluent union of a value or a list of typed errors, such as `NotFound` and `Validation` | **_ErrorOr_ has no mapping to HTTP codes.** You write and maintain the conversion of each error type to a response in every project. In _DomainResult_ it is one call, for both controllers and the minimal API |
| [FluentResults](https://github.com/altmann/FluentResults) | 19.1M | A general container for results and errors in any type of app | **_FluentResults_ has no mapping of errors to HTTP codes.** Its separate ASP.NET Core extension (in preview) returns `400` for every failure, with no _Problem Details_ and no minimal API support. You write the mapping yourself. In _DomainResult_, `NotFound` is `404` at once |
| [CSharpFunctionalExtensions](https://github.com/vkhorikov/CSharpFunctionalExtensions) | 14.6M | Functional style in the domain logic: `Result`, `Maybe`, and chaining | **_CSharpFunctionalExtensions_ has no mapping to HTTP codes** without a third-party package. Its error is a `string` or your own type, while _DomainResult_ has predefined statuses and no functional style to adopt |
| [Ardalis.Result](https://github.com/ardalis/Result) ⚠️ **No release since October 2024**, targets up to .NET 8 | 5.8M | A feature-rich toolkit with chaining and _FluentValidation_ support | Less to learn: fewer statuses, and no conventions to register. Supports `ValueTuple` as a returned type and typed responses in the minimal API |
| [Hellang.Middleware.ProblemDetails](https://github.com/khellang/Middleware) ⚠️ **No release since August 2022**, targets up to .NET 6 | 11.0M | Mapping exceptions to _Problem Details_ in one place | An expected outcome, such as "_not found_", is a returned status and not an exception. The method signature shows that it can fail, and nested calls need no exception handlers |

_Downloads are for the main package up to 21 December 2026, from the weekly totals of [NuGet Trends](https://nugettrends.com)._

Many men, many minds. Make a conscious choice.
