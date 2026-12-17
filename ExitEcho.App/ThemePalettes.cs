namespace ExitEcho.App;

internal sealed record ThemePalette(
    string Background, string Surface, string Text, string Muted, string Border,
    string Accent, string ButtonText, string Secondary, string Success,
    string Danger, string DangerButtonText, string Focus, string MainBackground,
    string EchoFrontFill, string Hover, string EchoFront, string EchoBack,
    string EchoMiddle, string CardHover, string NotificationTop, string NotificationBottom)
{
    internal IEnumerable<(string Key, string Color)> Brushes()
    {
        yield return ("SupportInkBrush", this == ThemePalettes.Light ? "#AA2854" : "#FF9DB9");
        yield return ("SupportSurfaceBrush", this == ThemePalettes.Light ? "#FFF0F5" : "#302738");
        yield return ("SupportEdgeBrush", this == ThemePalettes.Light ? "#EDB5C9" : "#604054");
        yield return ("BackgroundBrush", Background);
        yield return ("SurfaceBrush", Surface);
        yield return ("TextBrush", Text);
        yield return ("MutedBrush", Muted);
        yield return ("BorderBrush", Border);
        yield return ("AccentBrush", Accent);
        yield return ("ButtonTextBrush", ButtonText);
        yield return ("SecondaryBrush", Secondary);
        yield return ("SuccessBrush", Success);
        yield return ("DangerBrush", Danger);
        yield return ("DangerButtonTextBrush", DangerButtonText);
        yield return ("FocusBrush", Focus);
        yield return ("MainBackgroundBrush", MainBackground);
        yield return ("EchoFrontFillBrush", EchoFrontFill);
        yield return ("HoverBrush", Hover);
        yield return ("EchoFrontBrush", EchoFront);
        yield return ("EchoBackBrush", EchoBack);
        yield return ("EchoMiddleBrush", EchoMiddle);
        yield return ("CardHoverBrush", CardHover);
    }
}

internal static class ThemePalettes
{
    internal static readonly (string Id, string LabelKey)[] Options =
    [
        ("system", "ThemeSystem"), ("light", "ThemeLight"), ("dark", "ThemeDark"),
        ("oled", "ThemeOledBlack"), ("graphite", "ThemeGraphite"), ("midnight", "ThemeMidnight")
    ];

    internal static bool IsSupported(string? theme) => Options.Any(option => option.Id == theme);

    internal static ThemePalette Resolve(string theme, bool systemLight) => theme switch
    {
        "light" => Light,
        "dark" => Dark,
        "oled" => Oled,
        "graphite" => Graphite,
        "midnight" => Midnight,
        _ => systemLight ? Light : Dark
    };

    internal static readonly ThemePalette Light = new(
        "#F3F6FB", "#FFFFFF", "#152239", "#52647D", "#D9E1EF",
        "#325CC7", "#FFFFFF", "#EAF0FB", "#147557",
        "#BB3043", "#FFFFFF", "#254DA5", "#F3F6FB",
        "#EFF4FF", "#E7EFFF", "#365FBE", "#84A6EE",
        "#587CCC", "#F1F6FF", "#FFFFFF", "#FFFFFF");

    private static readonly ThemePalette Dark = new(
        "#101722", "#192332", "#F1F5FF", "#A9B9D2", "#2B3B50",
        "#96B9FF", "#0A1B3B", "#223148", "#65DDB4",
        "#FF939B", "#370C16", "#ADCDFF", "#101722",
        "#203453", "#273955", "#A7C6FF", "#678ECF",
        "#86AAEF", "#1D2E45", "#192332", "#192332");

    private static readonly ThemePalette Oled = new(
        "#000000", "#0E1113", "#F5FAFB", "#ACBBC1", "#2A3539",
        "#79E2CC", "#042522", "#172426", "#78E5A7",
        "#FF9795", "#340A10", "#8CF9E2", "#000000",
        "#0D2826", "#1B3230", "#95EFDE", "#498879",
        "#64B6A6", "#142322", "#0E1113", "#0E1113");

    private static readonly ThemePalette Graphite = new(
        "#191B1E", "#24272B", "#F4F4F3", "#BBC0C8", "#3B4046",
        "#CFD6E4", "#1B2028", "#31363D", "#94DFBB",
        "#FFA6AC", "#360F16", "#C9D8F4", "#191B1E",
        "#303943", "#323A46", "#DFE7F5", "#748090",
        "#AFB9C9", "#2C323B", "#24272B", "#24272B");

    private static readonly ThemePalette Midnight = new(
        "#0C1424", "#151F38", "#F2F1FF", "#B6BFE1", "#303F61",
        "#B6ACFF", "#19143B", "#253052", "#79E0CC",
        "#FF9DA5", "#330B1D", "#C7C4FF", "#0C1424",
        "#292957", "#2A365A", "#C5BAFF", "#7772B0",
        "#9B95EA", "#202B4C", "#151F38", "#151F38");
}
