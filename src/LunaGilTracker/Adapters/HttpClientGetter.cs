using System.Net;
using LunaGilTracker.Core.Abstractions;

namespace LunaGilTracker.Adapters;

/// <summary>
/// The only place the plugin touches HttpClient. One shared client, a 30 second timeout, and a User-Agent of
/// <c>LunaGilTracker/&lt;assembly version&gt;</c> and nothing else that identifies the user.
/// </summary>
public sealed class HttpClientGetter : IHttpGetter, IDisposable
{
    private const int MaxMessageLength = 200;

    private readonly HttpClient _client;

    /// <summary>Creates the getter and its one HttpClient.</summary>
    public HttpClientGetter()
    {
        _client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var version = typeof(HttpClientGetter).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";
        _client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "LunaGilTracker/" + version);
    }

    /// <inheritdoc />
    public async Task<string> GetStringAsync(string url, CancellationToken ct)
    {
        using var response = await _client.GetAsync(url, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var path = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.AbsolutePath : url;
            var message = "HTTP " + ((int)response.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture) + " for " + path;
            if (message.Length > MaxMessageLength)
            {
                message = message.Substring(0, MaxMessageLength);
            }

            throw new HttpRequestException(message, null, response.StatusCode);
        }

        return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Releases the HttpClient.</summary>
    public void Dispose() => _client.Dispose();
}
