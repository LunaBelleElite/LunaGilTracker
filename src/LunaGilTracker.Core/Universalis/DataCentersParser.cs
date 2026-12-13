using System.Text.Json;

namespace LunaGilTracker.Core.Universalis;

/// <summary>One Universalis data center.</summary>
/// <param name="Name">The data-center name.</param>
/// <param name="Region">The region name.</param>
/// <param name="WorldIds">The world ids in it.</param>
public sealed record DataCenterInfo(string Name, string Region, IReadOnlyList<int> WorldIds);

/// <summary>
/// Parses the Universalis <c>/data-centers</c> list: an array of objects with <c>name</c>, <c>region</c>
/// and <c>worlds</c> (world ids). The shape comes from sibling documentation and is UNVERIFIED against
/// the live API; no request is made here.
/// </summary>
public static class DataCentersParser
{
    /// <summary>Parses a body.</summary>
    /// <param name="body">The response text.</param>
    /// <returns>The data centers, in body order.</returns>
    /// <exception cref="FormatException">Blank, not JSON, root not an array, or an entry without a name.</exception>
    public static IReadOnlyList<DataCenterInfo> Parse(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new FormatException("Empty data-centers body.");
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new FormatException("Data-centers body is not JSON.", ex);
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException("Data-centers root is not an array.");
            }

            var list = new List<DataCenterInfo>();
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object
                    || !e.TryGetProperty("name", out var n) || n.ValueKind != JsonValueKind.String
                    || string.IsNullOrWhiteSpace(n.GetString()))
                {
                    throw new FormatException("Data-center entry without a name.");
                }

                var region = e.TryGetProperty("region", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() ?? string.Empty : string.Empty;
                var worlds = new List<int>();
                if (e.TryGetProperty("worlds", out var w) && w.ValueKind == JsonValueKind.Array)
                {
                    foreach (var id in w.EnumerateArray())
                    {
                        if (id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var i))
                        {
                            worlds.Add(i);
                        }
                    }
                }

                list.Add(new DataCenterInfo(n.GetString()!, region, worlds));
            }

            return list;
        }
    }
}
