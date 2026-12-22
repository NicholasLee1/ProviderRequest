using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

internal sealed class RequestForm
{
    private const string MissingValue = "Enter a value.";
    private const string MissingOption = "Select an option.";
    private readonly Field[] fields;

    private RequestForm(Field[] fields)
    {
        this.fields = fields;
        ColumnNames = fields.Select(field => field.Id!).ToArray();
    }

    public IReadOnlyList<string> ColumnNames { get; }

    public static RequestForm Load()
    {
        const string resource = "ProviderRequestForm.Schema.json";
        using var stream = typeof(RequestForm).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("The form schema is missing.");
        var sections = JsonSerializer.Deserialize<Section[]>(stream, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? throw new InvalidOperationException("The form schema is empty.");

        return new RequestForm(
            sections.SelectMany(section => section.Fields)
                .SelectMany(field => field.Fields ?? [field])
                .ToArray());
    }

    public (Dictionary<string, string> Values, Dictionary<string, string[]> Errors)
        Validate(IReadOnlyDictionary<string, JsonElement> submission)
    {
        var values = new Dictionary<string, string>();
        var errors = new Dictionary<string, string[]>();

        foreach (var field in fields)
        {
            var id = field.Id!;
            if (field.When is { } condition && !HasSelection(submission, condition))
            {
                values.Add(id, "");
                continue;
            }

            var (value, error) = ValidateField(field, submission.GetValueOrDefault(id));
            values.Add(id, value);
            if (error is not null)
            {
                errors.Add(id, [error]);
            }
        }

        return (values, errors);
    }

    private static bool HasSelection(IReadOnlyDictionary<string, JsonElement> submission, Condition condition)
    {
        var answer = submission.GetValueOrDefault(condition.Field);
        return answer.ValueKind switch
        {
            JsonValueKind.String => answer.ValueEquals(condition.Value),
            JsonValueKind.Array => answer.EnumerateArray().Any(item =>
                item.ValueKind == JsonValueKind.String && item.ValueEquals(condition.Value)),
            _ => false
        };
    }

    private static (string Value, string? Error) ValidateField(Field field, JsonElement answer)
    {
        var missing = answer.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined;
        if (field.Type == "checkbox")
        {
            return answer.ValueKind == JsonValueKind.True
                ? ("true", null)
                : ("", "Confirm the attestation to submit.");
        }

        if (field.Options is { } options)
        {
            return ValidateOptions(field, answer, missing, options);
        }

        if (missing)
        {
            return ("", field.Required ? MissingValue : null);
        }

        if (answer.ValueKind != JsonValueKind.String)
        {
            return ("", "Enter a text value.");
        }

        var value = answer.GetString()!.Trim();
        if (value.Length == 0)
        {
            return ("", field.Required ? MissingValue : null);
        }

        var limit = field.MaxLength ?? field.Type switch
        {
            "textarea" => 4000,
            "tel" => 40,
            "date" => 10,
            _ => 254
        };

        if (value.Length > limit)
        {
            return ("", $"Enter {limit} characters or fewer.");
        }

        if (value.Any(character => char.IsControl(character) &&
            (field.Type != "textarea" || character is not ('\t' or '\r' or '\n'))))
        {
            return ("", "Remove unsupported characters.");
        }

        if (field.Pattern is not null && !Matches(value, field.Pattern))
        {
            return ("", field.FormatHelp);
        }

        return (value, field.Type switch
        {
            "email" when !Matches(value, @"[^\s@]+@[^\s@]+\.[^\s@]+") => "Enter a valid email address.",
            "tel" when !Matches(value, @"[+0-9() .#xX-]+") ||
                value.Count(char.IsAsciiDigit) < 7 => "Enter a valid phone number.",
            "date" when !DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out _) => "Enter a valid date.",
            _ when field.Id == "npi" && !HasValidNpiCheckDigit(value) => "Enter a valid organization NPI.",
            _ => null
        });
    }

    private static (string Value, string? Error) ValidateOptions(
        Field field, JsonElement answer, bool missing, string[] options)
    {
        if (missing)
        {
            return ("", field.Required ? MissingOption : null);
        }

        if (field.Type != "multiple")
        {
            return answer.ValueKind == JsonValueKind.String && options.Contains(answer.GetString())
                ? (answer.GetString()!, null)
                : ("", MissingOption);
        }

        if (answer.ValueKind != JsonValueKind.Array || answer.GetArrayLength() > options.Length)
        {
            return ("", "Select only the listed options.");
        }

        var selected = new HashSet<string>(StringComparer.Ordinal);
        foreach (var option in answer.EnumerateArray())
        {
            if (option.ValueKind != JsonValueKind.String || !options.Contains(option.GetString()) ||
                !selected.Add(option.GetString()!))
            {
                return ("", "Select only the listed options.");
            }
        }

        return selected.Count == 0 && field.Required
            ? ("", MissingOption)
            : (string.Join(" | ", options.Where(selected.Contains)), null);
    }

    private static bool Matches(string value, string pattern) =>
        Regex.IsMatch(value, $@"\A(?:{pattern})\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static bool HasValidNpiCheckDigit(string npi)
    {
        // CMS includes the prefix 80840 in the check-digit calculation.
        var sum = 24 + (npi[9] - '0');
        for (var index = 0; index < 9; index++)
        {
            var digit = npi[index] - '0';
            if (index % 2 == 0)
            {
                digit *= 2;
                if (digit > 9) digit -= 9;
            }

            sum += digit;
        }

        return sum % 10 == 0;
    }

    private sealed record Section(Field[] Fields);
    private sealed record Field(
        string? Id,
        string? Type,
        bool Required,
        string[]? Options,
        Condition? When,
        string? Pattern,
        string? FormatHelp,
        int? MaxLength,
        Field[]? Fields);
    private sealed record Condition(string Field, string Value);
}
