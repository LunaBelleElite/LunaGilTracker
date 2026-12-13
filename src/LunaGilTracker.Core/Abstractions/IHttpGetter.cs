namespace LunaGilTracker.Core.Abstractions;

/// <summary>Fetches a URL as text. A non-success status throws <see cref="HttpRequestException"/> with its status code set.</summary>
public interface IHttpGetter
{
    /// <summary>Gets the body of <paramref name="url"/>.</summary>
    /// <param name="url">The URL.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The response body.</returns>
    Task<string> GetStringAsync(string url, CancellationToken ct);
}
