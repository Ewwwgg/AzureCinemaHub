using Microsoft.ApplicationInsights.Channel;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.ApplicationInsights.Extensibility;

namespace AzureCinemaHub.Services;

public sealed class SafeTelemetry(ITelemetryProcessor next) : ITelemetryProcessor
{
    public void Process(ITelemetry item)
    {
        switch (item)
        {
            case RequestTelemetry request when request.Url is { } url:
                request.Url = new UriBuilder(url) { Query = "", Fragment = "" }.Uri;
                break;
            case DependencyTelemetry dependency:
                // Do not export SQL commands, raw URL queries or arbitrary dependency payloads.
                dependency.Data = "";
                break;
            case ExceptionTelemetry:
                // The app logs safe error type/status separately; raw exception details can carry secrets.
                return;
        }
        next.Process(item);
    }
}
