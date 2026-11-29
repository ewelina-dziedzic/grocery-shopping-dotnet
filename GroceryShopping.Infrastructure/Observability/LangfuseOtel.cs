using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace GroceryShopping.Infrastructure.Observability;

internal static class LangfuseOtel
{
    private const string TraceName = "add-to-cart";

    public static string NewTraceId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    public static string NewSpanId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();

    public static object BuildExportPayload(IReadOnlyList<object> spans) =>
        new
        {
            resourceSpans = new object[]
            {
                new
                {
                    resource = new
                    {
                        attributes = new object[]
                        {
                            StringAttribute("service.name", "grocery-shopping-dotnet"),
                        },
                    },
                    scopeSpans = new object[]
                    {
                        new
                        {
                            scope = new
                            {
                                name = "grocery-shopping-dotnet.langfuse",
                                version = "4.0.0",
                            },
                            spans,
                        },
                    },
                },
            },
        };

    public static object BuildSpan(
        string traceId,
        string spanId,
        string? parentSpanId,
        string name,
        string observationType,
        string sessionId,
        DateTimeOffset startTime,
        DateTimeOffset endTime,
        object? input = null,
        object? output = null,
        IEnumerable<object>? extraAttributes = null)
    {
        var attributes = new List<object>
        {
            StringAttribute("langfuse.observation.type", observationType),
            StringAttribute("langfuse.trace.name", TraceName),
            StringAttribute("langfuse.session.id", sessionId),
            StringAttribute("session.id", sessionId),
        };

        if (input is not null)
        {
            attributes.Add(StringAttribute("langfuse.observation.input", Serialize(input)));
        }

        if (output is not null)
        {
            attributes.Add(StringAttribute("langfuse.observation.output", Serialize(output)));
        }

        if (extraAttributes is not null)
        {
            attributes.AddRange(extraAttributes);
        }

        if (parentSpanId is null)
        {
            return new
            {
                traceId,
                spanId,
                name,
                kind = 1, // INTERNAL
                startTimeUnixNano = ToUnixNano(startTime),
                endTimeUnixNano = ToUnixNano(endTime),
                attributes,
                status = new { code = 1 }, // OK
            };
        }

        return new
        {
            traceId,
            spanId,
            parentSpanId,
            name,
            kind = 1, // INTERNAL
            startTimeUnixNano = ToUnixNano(startTime),
            endTimeUnixNano = ToUnixNano(endTime),
            attributes,
            status = new { code = 1 }, // OK
        };
    }

    public static object StringAttribute(string key, string value) =>
        new { key, value = new { stringValue = value } };

    public static object IntAttribute(string key, long value) =>
        new { key, value = new { intValue = value.ToString(CultureInfo.InvariantCulture) } };

    private static string ToUnixNano(DateTimeOffset timestamp) =>
        (timestamp.ToUnixTimeMilliseconds() * 1_000_000L).ToString(CultureInfo.InvariantCulture);

    private static string Serialize(object? value) =>
        JsonSerializer.Serialize(value, JsonSerializerOptions.Web);
}
