using System.Globalization;
using Dalamud.Bindings.ImGui;

namespace CharacterAutoCreate.UI;

internal static class QueueNameLabel
{
    private const string Ellipsis = "...";

    internal static string Fit(string name, float width) =>
        Fit(name, width, static text => ImGui.CalcTextSize(text).X);

    internal static string Fit(string name, float width, Func<string, float> measure)
    {
        if (measure(name) <= width)
            return name;
        if (measure(Ellipsis) > width)
            return string.Empty;

        var label = Ellipsis;
        var end = 0;
        while (end < name.Length)
        {
            end += StringInfo.GetNextTextElementLength(name.AsSpan(end));
            var candidate = string.Concat(name.AsSpan(0, end), Ellipsis);
            if (measure(candidate) > width)
                break;

            label = candidate;
        }

        return label;
    }
}
