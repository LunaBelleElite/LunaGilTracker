using System.Text;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.History;

/// <summary>
/// Where one item's history file lives, relative to the plugin's config folder:
/// <c>history/&lt;kind&gt;-&lt;escaped name&gt;/&lt;itemId&gt;.jsonl</c>. Always forward slashes; the adapter converts.
/// </summary>
/// <remarks>
/// <para><b>Escaping rule.</b> The scope name is trimmed and lower-cased (invariant) first, so scopes that compare equal
/// (<see cref="MarketScope"/> ignores case and outer spaces) share one folder. Then each of these characters is replaced
/// by a percent sign and two lower-case hex digits: <c>% &lt; &gt; : " / \ | ? *</c> and every control character below
/// U+0020; and every dot in a trailing run of dots (a folder name that ends in a dot is not legal on Windows, and
/// <c>..</c> must never name a parent folder). Everything else, spaces and non-ASCII letters included, is kept.
/// The kind is the lower-cased <see cref="ScopeKind"/> name, so a world and a data center with the same name differ.</para>
/// </remarks>
public static class HistoryPaths
{
    /// <summary>The folder for a scope, for example <c>history/world-jenova</c>.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The relative folder.</returns>
    public static string Directory(MarketScope scope) =>
        "history/" + scope.Kind.ToString().ToLowerInvariant() + "-" + Escape((scope.Name ?? string.Empty).Trim().ToLowerInvariant());

    /// <summary>The file for an item in a scope, for example <c>history/world-jenova/5057.jsonl</c>.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The relative file path.</returns>
    public static string File(MarketScope scope, uint itemId) =>
        Directory(scope) + "/" + itemId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".jsonl";

    private static string Escape(string name)
    {
        var trailingDotsFrom = name.Length;
        while (trailingDotsFrom > 0 && name[trailingDotsFrom - 1] == '.')
        {
            trailingDotsFrom--;
        }

        var sb = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (c < ' ' || "%<>:\"/\\|?*".Contains(c) || i >= trailingDotsFrom)
            {
                sb.Append('%').Append(((int)c).ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}
