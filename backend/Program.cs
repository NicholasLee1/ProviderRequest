using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 128 * 1024);

var outputDirectory = builder.Configuration["Csv:OutputDirectory"];
if (string.IsNullOrWhiteSpace(outputDirectory) || !Path.IsPathFullyQualified(outputDirectory))
{
    throw new InvalidOperationException("Set Csv:OutputDirectory to an absolute directory path.");
}

var timeZoneId = builder.Configuration["Csv:TimeZoneId"] ?? "UTC";
var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
var form = RequestForm.Load();
var output = new CsvSubmissionStore(outputDirectory, timeZone, TimeProvider.System);

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapPost("/api/submissions", async (
    Dictionary<string, JsonElement> submission,
    CancellationToken cancellationToken) =>
{
    var (values, errors) = form.Validate(submission);
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    try
    {
        await output.SaveAsync(form.ColumnNames, values, cancellationToken);
        return Results.StatusCode(StatusCodes.Status201Created);
    }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
    {
        app.Logger.LogError(
            "The configured CSV directory could not accept a submission ({ErrorType}, 0x{ErrorCode:X8}).",
            error.GetType().Name, error.HResult);
        return Results.Problem(
            statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "The request could not be saved. Please try again.");
    }
}).Accepts<Dictionary<string, JsonElement>>("application/json");

app.Run();
