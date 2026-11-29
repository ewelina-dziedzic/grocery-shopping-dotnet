using GroceryShopping.Core.Model;
using GroceryShopping.Infrastructure.Network;
using GroceryShopping.Infrastructure.ProductSelection;

namespace GroceryShopping.Infrastructure.Observability;

/// <summary>
/// Langfuse v4 tracing via OTLP/HTTP JSON (<c>/api/public/otel/v1/traces</c>).
/// Spans are assembled in memory and exported once when complete.
/// </summary>
public class LangfuseAddToCartTracing(IHttpNamedClient httpClient) : IAddToCartTracing
{
    private const string TraceName = "add-to-cart";
    private const string OtelTracesPath = "/api/public/otel/v1/traces";

    private readonly string _sessionId = $"grocery-shopping-{DateTime.Now:yyyy-MM-dd-HH-mm-ss}";

    private string? _traceId;
    private string? _rootSpanId;
    private DateTimeOffset? _rootStartTime;
    private object? _rootInput;

    private PendingSpan? _productSelection;
    private PendingSpan? _apiRequest;

    public async Task StartTraceAsync(string productName)
    {
        // v4 spans are immutable once exported - close any open root first.
        await EndTraceAsync();

        _traceId = LangfuseOtel.NewTraceId();
        _rootSpanId = LangfuseOtel.NewSpanId();
        _rootStartTime = DateTimeOffset.UtcNow;
        _rootInput = new { productName };
    }

    public async Task EndTraceAsync(object? output = null)
    {
        if (_traceId is null || _rootSpanId is null || _rootStartTime is null)
        {
            return;
        }

        // Finish nested work before closing the root.
        if (_apiRequest is not null)
        {
            await EndApiRequestAsync(responseBody: null);
        }

        if (_productSelection is not null)
        {
            await EndProductSelectionAsync(new Choice(false, "trace ended before product selection completed"));
        }

        var span = LangfuseOtel.BuildSpan(
            _traceId,
            _rootSpanId,
            parentSpanId: null,
            name: TraceName,
            observationType: "span",
            sessionId: _sessionId,
            startTime: _rootStartTime.Value,
            endTime: DateTimeOffset.UtcNow,
            input: _rootInput,
            output: output);

        await ExportAsync(span);
        ClearRoot();
    }

    public Task StartProductSelectionAsync(string productName, IReadOnlyCollection<Product> options)
    {
        EnsureTraceStarted();

        _productSelection = new PendingSpan(
            LangfuseOtel.NewSpanId(),
            "product-selection",
            "span",
            DateTimeOffset.UtcNow,
            new { productName, options });

        return Task.CompletedTask;
    }

    public async Task AddChatCompletionAsync(
        string chatCompletionName,
        object prompt,
        object completion,
        string model,
        string promptName,
        int promptVersion)
    {
        EnsureTraceStarted();

        var endTime = DateTimeOffset.UtcNow;

        // Generation is already complete when reported; use a short synthetic window.
        var startTime = endTime.AddMilliseconds(-1);
        var parentSpanId = _productSelection?.SpanId ?? _rootSpanId;

        var span = LangfuseOtel.BuildSpan(
            _traceId!,
            LangfuseOtel.NewSpanId(),
            parentSpanId,
            name: chatCompletionName,
            observationType: "generation",
            sessionId: _sessionId,
            startTime: startTime,
            endTime: endTime,
            input: prompt,
            output: completion,
            extraAttributes:
            [
                LangfuseOtel.StringAttribute("langfuse.observation.model.name", model),
                LangfuseOtel.StringAttribute("gen_ai.request.model", model),
                LangfuseOtel.StringAttribute("langfuse.observation.prompt.name", promptName),
                LangfuseOtel.IntAttribute("langfuse.observation.prompt.version", promptVersion),
            ]);

        await ExportAsync(span);
    }

    public async Task EndProductSelectionAsync(Choice choice)
    {
        if (_productSelection is null)
        {
            return;
        }

        EnsureTraceStarted();

        var span = LangfuseOtel.BuildSpan(
            _traceId!,
            _productSelection.SpanId,
            parentSpanId: _rootSpanId,
            name: _productSelection.Name,
            observationType: _productSelection.ObservationType,
            sessionId: _sessionId,
            startTime: _productSelection.StartTime,
            endTime: DateTimeOffset.UtcNow,
            input: _productSelection.Input,
            output: choice);

        await ExportAsync(span);
        _productSelection = null;
    }

    public Task StartApiRequest(string requestType, string requestUri, object? requestBody)
    {
        EnsureTraceStarted();

        _apiRequest = new PendingSpan(
            LangfuseOtel.NewSpanId(),
            requestType,
            "span",
            DateTimeOffset.UtcNow,
            new { requestUri, requestBody });

        return Task.CompletedTask;
    }

    public async Task EndApiRequestAsync(object? responseBody = null)
    {
        if (_apiRequest is null)
        {
            return;
        }

        EnsureTraceStarted();

        var span = LangfuseOtel.BuildSpan(
            _traceId!,
            _apiRequest.SpanId,
            parentSpanId: _rootSpanId,
            name: _apiRequest.Name,
            observationType: _apiRequest.ObservationType,
            sessionId: _sessionId,
            startTime: _apiRequest.StartTime,
            endTime: DateTimeOffset.UtcNow,
            input: _apiRequest.Input,
            output: responseBody);

        await ExportAsync(span);
        _apiRequest = null;
    }

    private async Task ExportAsync(params object[] spans)
    {
        var payload = LangfuseOtel.BuildExportPayload(spans);
        await httpClient.PostAsync(HttpClientName.Langfuse, OtelTracesPath, payload);
    }

    private void EnsureTraceStarted()
    {
        if (_traceId is null || _rootSpanId is null)
        {
            throw new InvalidOperationException("Langfuse trace has not been started. Call StartTraceAsync first.");
        }
    }

    private void ClearRoot()
    {
        _traceId = null;
        _rootSpanId = null;
        _rootStartTime = null;
        _rootInput = null;
    }

    private sealed record PendingSpan(
        string SpanId,
        string Name,
        string ObservationType,
        DateTimeOffset StartTime,
        object? Input);
}
