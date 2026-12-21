# DomainResult

**The Result Pattern for ASP.NET Web API: return a domain result from the _Domain Layer_, and convert it to `IActionResult` or `IResult` in the API.**

![CI](https://github.com/AKlaus/DomainResult/workflows/CI/badge.svg)
[![Test Coverage](https://coveralls.io/repos/github/AKlaus/DomainResult/badge.svg?branch=master)](https://coveralls.io/github/AKlaus/DomainResult?branch=master)
[![DomainResult NuGet version](https://img.shields.io/nuget/v/DomainResult.svg?style=flat&label=nuget%3A%20DomainResult)](https://www.nuget.org/packages/DomainResult)
[![DomainResult.Common NuGet version](https://img.shields.io/nuget/v/DomainResult.Common.svg?style=flat&label=nuget%3A%20DomainResult.Common)](https://www.nuget.org/packages/DomainResult.Common)
[![Downloads](https://img.shields.io/nuget/dt/DomainResult.Common.svg?style=flat)](https://www.nuget.org/packages/DomainResult.Common)

### Content:

- [Basic use-case](#basic-use-case)
- [Two packages](#two-packages)
- [Statuses and HTTP codes](#statuses-and-http-codes)
- ['DomainResult.Common' package](#domainresultcommon-package)
  - [Result types](#result-types)
  - [Creating a result](#creating-a-result)
  - [Type conversion](#type-conversion)
  - [Throwing exceptions on failures](#throwing-exceptions-on-failures)
- ['DomainResult' package](#domainresult-package)
  - [Conversion to IActionResult](#conversion-to-iactionresult)
  - [Conversion to IResult (minimal API)](#conversion-to-iresult-minimal-api)
  - [Custom response for 2xx HTTP codes](#custom-response-for-2xx-http-codes)
  - [Conversion from an HTTP response](#conversion-from-an-http-response)
- [Error responses](#error-responses)
  - [Default response](#default-response)
  - [Custom error handling](#custom-error-handling)
  - [App-wide customisation](#app-wide-customisation)
  - [Logging error responses](#logging-error-responses)
- [Alternative solutions](#alternative-solutions)

## Basic use-case

A _Domain Layer_ method returns a value along with the status of the operation, and knows nothing about HTTP:

```csharp
public async Task<(InvoiceResponseDto, IDomainResult)> GetInvoice(int invoiceId)
{
    if (invoiceId < 0)
        return IDomainResult.Failed<InvoiceResponseDto>("Try harder");

    var invoice = await DataContext.Invoices.FindAsync(invoiceId);

    if (invoice == null)
        return IDomainResult.NotFound<InvoiceResponseDto>();

    return IDomainResult.Success(invoice);
}
```

A _Web API_ controller converts it in one call:

```csharp
public Task<IActionResult> GetInvoice(int invoiceId)
    => _service.GetInvoice(invoiceId).ToActionResult();
```

So does a _minimal API_ endpoint:

```csharp
app.MapGet("Invoice", (int invoiceId) => _service.GetInvoice(invoiceId).ToResult());
```

The client receives:

- `200 OK` with the `InvoiceResponseDto` on success;
- `400 Bad Request` with the message "_Try harder_" when the invoice ID < 0;
- `404 Not Found` when there is no such invoice.

The error responses are [ProblemDetails](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.mvc.problemdetails) (as per [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457)). See `samples` in the repo for more.

## Two packages

| Package | Use it in | Targets | Dependency on `Microsoft.AspNetCore.*` |
|---|---|---|---|
| [DomainResult.Common](https://www.nuget.org/packages/DomainResult.Common) | _Domain Layer_ projects | `.NET Standard 2.1` | No |
| [DomainResult](https://www.nuget.org/packages/DomainResult) | The _Web API_ project | `.NET 8-11` | Yes |

`DomainResult` includes `DomainResult.Common`. If the _Domain Layer_ is inside the _Web API_ project, `DomainResult` is enough. For .NET v3 – v7 support, see older versions.

## Statuses and HTTP codes

Everything is built around `IDomainResult.Status`. Each status has a factory method of the same name, and a default HTTP code:

| `IDomainResult.Status`    | Returned `IActionResult`/`IResult` type with default HTTP code                                                                                                                                                                                                 |
|---------------------------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `Success`                 | If no value or a `null` value is returned then `204 NoContent` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/204)), otherwise - `200 OK` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/200)), a default value (e.g. `0` or `false`) included. Supports custom codes (e.g. `201 Created`) |
| `NotFound`                | HTTP code `404 NotFound` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/404))                                                                                                                                                                |
| `Failed`                  | HTTP code `400` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/400)) or can be configured to `422` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/422)) or any other code                                                  |
| `Unauthorized`            | HTTP code `403 Forbidden` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/403))                                                                                                                                                               |
| `Conflict`                | HTTP code `409 Conflict` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/409))                                                                                                                                                                |
| `ContentTooLarge`         | HTTP code `413 Content Too Large` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/413))                                                                                                                                                       |
| `CriticalDependencyError` | HTTP code `503 Service Unavailable` ([docs](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/503))                                                                                                                                                     |

The codes of the unsuccessful statuses [can be changed](#custom-error-handling).

## 'DomainResult.Common' package

Data types for returning from domain operations, and static factory methods to create them.

### Result types

A domain method returns one of these types, or a `Task` of it:

| Returned type        | Returned type wrapped in `Task` | Create it with          |
|----------------------|---------------------------------|-------------------------|
| `IDomainResult`      | `Task<IDomainResult>`           | `IDomainResult.Failed()` |
| `(T, IDomainResult)` | `Task<(T, IDomainResult)>`      | `IDomainResult.Failed<T>()` |
| `IDomainResult<T>`   | `Task<IDomainResult<T>>`        | `DomainResult.Failed<T>()` |

The last column applies to all the statuses. Note the difference between `IDomainResult` and `DomainResult` in it.

`IDomainResult` and `IDomainResult<T>` have these properties:

```csharp
IReadOnlyCollection<string> Errors { get; } // Collection of error messages if any
string Error { get; }                       // Error messages (if any) joined into a line for simplicity
bool IsSuccess { get; }                     // Flag, whether the current status is successful or not
DomainOperationStatus Status { get; }       // Current status of the domain operation: Success, Failed, NotFound, Unauthorized, etc.
```

`IDomainResult<T>` also gives access to the value:

```csharp
T Value { get; }                            // Value returned by the domain operation
bool TryGetValue(out T value);              // Returns `true` and the value if the status is successful
var (value, state) = result;                // Splits the result into the value and the status
```

Check the status before you use the value. On failure, the value is the default of its type (`null` for a class). A successful result can also hold `null`, and then `TryGetValue()` returns `true`.

### Creating a result

```csharp
// Successful result with no value
IDomainResult.Success();
// Successful result with an int
IDomainResult.Success(10);                  // (int, IDomainResult)
DomainResult.Success(10);                   // IDomainResult<int>
DomainResult<int> res = 10;                 // Implicit conversion from a value

// Error with a message, and with several messages
IDomainResult.Failed("Ahh!");
IDomainResult.Failed(new[] { "Ahh!", "Ohh!" });
// Error when expected an int
IDomainResult.Failed<int>("Ahh!");          // The value is 0

// The same, but wrapped in a task
IDomainResult.SuccessTask(10);              // Task<(int, IDomainResult)>
IDomainResult.NotFoundTask<int>();          // Task<(int, IDomainResult)>
```

- Every factory method has a variant with the `Task` suffix.
- All factory methods of unsuccessful results take an optional `string` message. `Failed()` and `NotFound()` also take `IEnumerable<string>`.
- `Failed()` also takes [`IEnumerable<ValidationResult>`](https://learn.microsoft.com/en-us/dotnet/api/system.componentmodel.dataannotations.validationresult). Then `Errors` shows the member names in brackets, and a cast to `IValidationErrorsProvider` gives the messages keyed by member name.

### Type conversion

Type conversion comes in handy for propagating errors from nested method calls:

```csharp
IDomainResult failedResult = IDomainResult.Failed("Ahh!");

IDomainResult<int>  resOfInt  = failedResult.To<int>();             // from IDomainResult to IDomainResult<T>
IDomainResult<long> resOfLong = resOfInt.To<long>();                // from IDomainResult<T> to IDomainResult<V>

DomainResult<int> resFromTuple = (default, failedResult);           // from IDomainResult to DomainResult<T>

Task<IDomainResult> failedResultTask = IDomainResult.FailedTask("Ahh!");
Task<IDomainResult<int>> resOfIntTask = failedResultTask.To<int>();      // from Task<IDomainResult> to Task<IDomainResult<T>>

ValueTask<IDomainResult> failedResultValueTask = ValueTask.FromResult(failedResult);
Task<IDomainResult<int>> resFromValueTask = failedResultValueTask.To<int>(); // from ValueTask<IDomainResult> to Task<IDomainResult<T>>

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

Extension methods that convert a domain result to an HTTP response, and an HTTP response back to a domain result.

They take any of the [result types](#result-types), or a `Task` or a `ValueTask` of it. For a task they return a `Task`, so there is no need in `await`. The `ToCustom...()` and `...OfT()` methods need a result with a value.

### Conversion to IActionResult

For classic Web API controllers:

| Extension method             | Returned type     | Response on success            |
|------------------------------|-------------------|--------------------------------|
| `ToActionResult()`           | `IActionResult`   | `200 OK` or `204 NoContent`    |
| `ToActionResultOfT()`        | `ActionResult<T>` | `200 OK` or `204 NoContent`    |
| `ToCustomActionResult()`     | `IActionResult`   | [Custom](#custom-response-for-2xx-http-codes) |
| `ToCustomActionResultOfT()`  | `ActionResult<T>` | [Custom](#custom-response-for-2xx-http-codes) |

With `ActionResult<T>`, OpenAPI gets the type of the value from the return type (see [comparison with IActionResult](https://stackoverflow.com/a/54371053/968003)):

```csharp
[ProducesResponseType(StatusCodes.Status200OK)]
[ProducesResponseType(StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status404NotFound)]
public Task<ActionResult<InvoiceResponseDto>> GetInvoice(int invoiceId)
    => _service.GetInvoice(invoiceId).ToActionResultOfT();
```

### Conversion to IResult (minimal API)

For the [minimal API](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis):

| Extension method   | Domain result    | Returned type                                  |
|--------------------|------------------|------------------------------------------------|
| `ToResult()`       | With no value    | `Results<NoContent, ProblemHttpResult>`        |
| `ToResult()`       | With a value     | `Results<Ok<T>, NoContent, ProblemHttpResult>` |
| `ToCustomResult()` | With a value     | `Results<TResult, ProblemHttpResult>`          |

These [`Results<...>`](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/responses#resultstresult1-tresultn) unions implement `IResult`. OpenAPI reads the success responses from them, so an endpoint needs no `.Produces<T>()`.
The problem responses still need `.ProducesProblem()`, because `HttpCodeConvention` sets their HTTP codes at run time:

```csharp
app.MapGet("Invoice", (int invoiceId) => _service.GetInvoice(invoiceId).ToResult())
   .ProducesProblem(StatusCodes.Status400BadRequest)
   .ProducesProblem(StatusCodes.Status404NotFound);
```

On .NET 9, a `Task<Results<...>>` return type also adds a `200` response typed as the `Results<...>` union.

### Custom response for 2xx HTTP codes

When returning a standard `200` or `204` HTTP code is not enough, the `ToCustom...()` methods take a function that creates the response on success. For example, [201 Created](https://developer.mozilla.org/en-US/docs/Web/HTTP/Status/201) with a link to the created resource:

```csharp
// Classic controller
[HttpPost]
[ProducesResponseType(StatusCodes.Status201Created)]
public ActionResult<int> CreateItem(CreateItemDto dto)
    => _service.CreateItem(dto)
               .ToCustomActionResultOfT(val => CreatedAtAction(nameof(GetById), new { id = val }, val));

// Minimal API
app.MapPost("/", (CreateItemDto dto) =>
    _service.CreateItem(dto)
            .ToCustomResult(val => TypedResults.CreatedAtRoute(val, "GetById", new { id = val })));
```

- The function runs for a `null` value too, and decides the response itself.
- In controllers, it works with any method of `ControllerBase`, such as `AcceptedAtAction()`, `File()` or `RedirectToAction()`.
- In the minimal API, OpenAPI gets the response from the type that the function returns. To describe several success responses, return a `Results<...>` union.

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

`ToDomainResultAsync()` converts a received response only. Network errors and timeouts still throw an exception.

```csharp
using var response = await httpClient.GetAsync("invoices/1");
IDomainResult<InvoiceResponseDto> result = await response.ToDomainResultAsync<InvoiceResponseDto>();
// Or deconstruct it into the value and the status
var (invoice, details) = await response.ToDomainResultAsync<InvoiceResponseDto>();
```

## Error responses

### Default response

Both conversions return [ProblemDetails](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.mvc.problemdetails) with the messages in `detail`. A failed result from `ValidationResult` items keeps the HTTP code of `Failed`, but returns `ValidationProblemDetails` (`HttpValidationProblemDetails` for `IResult`), as ASP.NET Core model validation does. Without `type` and `traceId`, the two bodies are:

```jsonc
// IDomainResult.Failed("Ahh!")
{ "title": "Bad Request", "status": 400, "detail": "Ahh!" }
// IDomainResult.Failed(new[] { new ValidationResult("Ahh!", new[] { "Name" }) })
{ "title": "Bad Request", "status": 400, "errors": { "Name": [ "Ahh!" ] } }
```

A message without a member name goes under the key `""`. In OpenAPI, declare the validation response with `.ProducesValidationProblem()` on a minimal-API endpoint, or `[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]` on a controller action.

### Custom error handling

To change the HTTP code or the title of a status for the whole app, set the static properties of `HttpCodeConvention` at startup:

```csharp
HttpCodeConvention.FailedHttpCode = 422;                          // 400 by default
HttpCodeConvention.NotFoundProblemDetailsTitle = "Nicht gefunden"; // "Not Found" by default
```

Each unsuccessful status has such a pair of properties: `<Status>HttpCode` and `<Status>ProblemDetailsTitle`. See the opinions on `422` instead of `400` [here](https://stackoverflow.com/a/52098667/968003) and [here](https://stackoverflow.com/a/20215807/968003).

To change a single response, pass an `errorAction` to any of the conversion methods:

```csharp
app.MapGet("/", () => _service.GetFailedWithNoMessage()
    .ToResult((problemDetails, state) =>
    {
        if (state.Errors.Any())
            return;
        problemDetails.Status = 422;      // Replace the default 400 code
        problemDetails.Title = "D'oh!";   // Replace the default 'Bad Request' title
        problemDetails.Detail = "I wish devs put more efforts into it...";
    }));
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

### Logging error responses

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

| Library | Good for | Why _DomainResult_ instead |
|---|---|---|
| [ErrorOr](https://github.com/error-or/error-or)<br>9M downloads in 2026 | Fluent union of a value or typed errors | **No mapping to HTTP codes**, you write it yourself |
| [FluentResults](https://github.com/altmann/FluentResults)<br>19M downloads in 2026 | General container for results and errors | **No mapping of errors to HTTP codes**.<br>Its ASP.NET Core extension returns `400` for every failure by default |
| [CSharpFunctionalExtensions](https://github.com/vkhorikov/CSharpFunctionalExtensions)<br>15M downloads in 2026 | Functional style in the domain logic | **No mapping to HTTP codes**.<br>The third-party [CSharpFunctionalExtensions.HttpResults](https://github.com/co-IT/CSharpFunctionalExtensions.HttpResults) returns `400` for every failure by default. Other codes for each error need your own error types and mappers |
| [Ardalis.Result](https://github.com/ardalis/Result)<br>6M downloads in 2026<br>⚠️ No release since 2024 | Feature-rich toolkit with chaining and _FluentValidation_ | _DomainResult_ is simpler.<br>Supports `ValueTuple` and typed minimal API responses |
| [ManagedCode.Communication](https://github.com/managedcode/Communication)<br>0.2M downloads in 2026 | Results across HTTP, _SignalR_ and _Orleans_, with progress updates for long operations | _DomainResult_ is simpler and focused on Web API.<br>Typed minimal API responses for OpenAPI, and no HTTP codes in the _Domain Layer_ |
| [Hellang.Middleware.ProblemDetails](https://github.com/khellang/Middleware)<br>11M downloads in 2026<br>⚠️ No release since 2022 | Mapping exceptions to _Problem Details_ | _DomainResult_ returns a status for an expected failure, with no exceptions to throw and handle |

Many men, many minds. Make a conscious choice.
