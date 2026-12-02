namespace TatchiPenRingu.Models;

public sealed record IconDefinition(string Key, string DisplayName, string PathData);

public sealed record XournalActionPreset(
    string DisplayName,
    string Command,
    string Arg1 = "",
    string DefaultIconKey = "bolt",
    bool DefaultKeepOpen = false);

public static class IconLibrary
{
    public static readonly IReadOnlyList<IconDefinition> All =
    [
        // --- Pen, Colors, Sizes, Line Styles, Fill, Highlighter, Laser ---
        new("pen", "Pen", "M17 3a2.83 2.83 0 1 1 4 4L7.5 20.5 2 22l1.5-5.5L17 3z"),
        new("palette", "Pen Colors", "M12 2a10 10 0 1 0 0 20c1.3 0 2-.9 2-1.8 0-.5-.2-1-.5-1.4-.3-.4-.5-.8-.5-1.3 0-1.1.9-2 2-2h2.2A4.8 4.8 0 0 0 22 10.7C22 5.9 17.5 2 12 2z M7.5 10.5a1.2 1.2 0 1 0 0 .01 M10.5 7a1.2 1.2 0 1 0 0 .01 M15 7.5a1.2 1.2 0 1 0 0 .01"),
        new("pen_size", "Stroke Width", "M4 6h16 M4 12h16 M4 12.6h16 M4 18h16 M4 18.8h16 M4 17.2h16"),
        new("line_styles", "Line Styles", "M3 6h18 M3 12h6 M13 12h8 M3 18h2 M9 18h2 M15 18h2 M20 18h1"),
        new("line_solid", "Solid Line", "M4 18L20 6"),
        new("line_dashed", "Dashed Line", "M3 12h4.5 M10 12h4.5 M17 12h4.5"),
        new("line_dashdot", "Dash-Dot Line", "M3 12h6 M12 12h1.5 M16.5 12h5"),
        new("line_dotted", "Dotted Line", "M4 12h1 M9 12h1 M14 12h1 M19 12h1"),
        new("fill_bucket", "Fill / Bucket", "M19 11l-8-8-8.6 8.6a2 2 0 0 0 0 2.8l5.2 5.2c.8.8 2 .8 2.8 0L19 11z M5 2l5 5 M2 13h15 M21 15s-2 2.5-2 4a2 2 0 1 0 4 0c0-1.5-2-4-2-4z"),
        new("highlighter", "Highlighter", "M9 11l-6 6v3h9l3-3 M22 12l-4.6 4.6a2 2 0 0 1-2.8 0l-5.2-5.2a2 2 0 0 1 0-2.8L14 4"),
        new("hl_fill", "Highlighter Fill", "M4 6h16v12H4z M7 10h10 M7 14h7"),
        new("laser", "Laser Pointer", "M12 12a2.2 2.2 0 1 0 0 .01 M12 3v4 M12 17v4 M3 12h4 M17 12h4 M5.6 5.6l2.8 2.8 M15.6 15.6l2.8 2.8 M18.4 5.6l-2.8 2.8 M8.4 15.6l-2.8 2.8"),

        // --- Eraser Modes & Sizes ---
        new("eraser", "Eraser", "M20 20H7L3 16c-.8-.8-.8-2 0-2.8L13.4 2.8c.8-.8 2-.8 2.8 0L21 7.6c.8.8.8 2 0 2.8L11.4 20"),
        new("eraser_stroke", "Delete Stroke", "M3 18c4-6 8-6 12-12 M15 13l6 6 M21 13l-6 6"),
        new("eraser_standard", "Standard Eraser", "M4 15l8-8 7 7-5 5H8l-4-4z M9 10l7 7"),
        new("eraser_whiteout", "Whiteout Cover", "M4 5h16v14H4z M8 9l8 6 M16 9l-8 6"),
        new("size_ring", "Tool Size", "M12 12a2.2 2.2 0 1 0 0 .01 M12 12a6.2 6.2 0 1 0 0 .01 M12 12a9.8 9.8 0 1 0 0 .01"),

        // --- Rulers, Shapes & Snapping ---
        new("ruler", "Ruler / Line", "M21.3 8.7l-6-6a1 1 0 0 0-1.4 0l-11.2 11.2a1 1 0 0 0 0 1.4l6 6a1 1 0 0 0 1.4 0l11.2-11.2a1 1 0 0 0 0-1.4z M7.5 10.5l2 2 M10.5 7.5l2 2 M13.5 4.5l2 2"),
        new("setsquare", "Set-Square", "M4 20V4l16 16H4z M8 16v-4l4 4H8z"),
        new("compass", "Compass", "M12 3v3 M12 6l-6 15 M12 6l6 15 M7 15c2.5 1.5 7.5 1.5 10 0"),
        new("shapes_group", "Shapes", "M3 4h9v9H3z M15.5 15.5a5 5 0 1 0 0 .01"),
        new("rect", "Rectangle", "M4 5h16v14H4z"),
        new("ellipse", "Ellipse", "M12 5a8 7 0 1 0 0 14 8 7 0 1 0 0-14z"),
        new("arrow", "Arrow", "M5 19L19 5 M11 5h8v8"),
        new("double_arrow", "Double Arrow", "M5 19L19 5 M12 5h7v7 M5 12v7h7"),
        new("spline", "Spline Curve", "M4 19C4 8 20 16 20 5 M4 19a1.4 1.4 0 1 0 0 .01 M20 5a1.4 1.4 0 1 0 0 .01"),
        new("coords", "Axes / Coords", "M5 20V4 M3 7l2-3 2 3 M4 19h16 M17 17l3 2-3 2"),
        new("shape_rec", "Auto Shape Rec", "M12 3l7.5 13.5h-15L12 3z M19 4v3 M17.5 5.5h3"),
        new("snapping", "Snapping", "M5 4v6a7 7 0 0 0 14 0V4 M5 8h4 M15 8h4"),
        new("grid_snap", "Grid Snap", "M4 8h16 M4 16h16 M8 4v16 M16 4v16 M12 12a1.6 1.6 0 1 0 0 .01"),
        new("rot_snap", "Rotation Snap", "M12 3a9 9 0 1 0 9 9 M12 12l6-6 M12 12h7"),

        // --- Selection, Navigation & Insert ---
        new("select_group", "Selection Tools", "M4 4h4 M10 4h4 M16 4h4v4 M20 10v4 M4 8v4 M4 14v4h4 M13 13l7 3-3 1-1 3-3-7z"),
        new("select_rect", "Box Select", "M4 4h4 M10 4h4 M16 4h4v4 M20 10v4 M20 16v4h-4 M14 20h-4 M8 20H4v-4 M4 14v-4 M4 8V4"),
        new("lasso", "Lasso Select", "M7 22a5 5 0 0 1-2-4 M7 16.93c.96.43 1.96.74 2.99.91 M3.34 14A6.8 6.8 0 0 1 2 10c0-4.42 4.48-8 10-8s10 3.58 10 8a7.19 7.19 0 0 1-.33 2 M5 18a2 2 0 1 0 0-4 2 2 0 0 0 0 4z"),
        new("cursor", "Select Object", "M4 4l7 17 2.5-6.5L20 12 4 4z"),
        new("select_all", "Select All", "M3 3h4v4H3z M17 3h4v4h-4z M3 17h4v4H3z M17 17h4v4h-4z M7 5h10 M7 19h10 M5 7v10 M19 7v10"),
        new("vertical_space", "Vertical Space", "M12 3v18 M8 7l4-4 4 4 M8 17l4 4 4-4 M4 12h16"),
        new("hand", "Hand / Pan", "M18 11V6a2 2 0 0 0-4 0 M14 10V4a2 2 0 0 0-4 0v2 M10 10.5V6a2 2 0 0 0-4 0v8 M18 8a2 2 0 1 1 4 0v6a8 8 0 0 1-8 8h-2c-2.8 0-4.5-.86-5.99-2.34l-3.6-3.6a2 2 0 0 1 2.83-2.82L7 15"),
        new("image", "Insert Image", "M3 5h18v14H3z M8.5 10a1.5 1.5 0 1 0 0 .01 M21 15l-5-5-6 6-2-2-5 5"),

        // --- Pages, Backgrounds, View & Layers ---
        new("page_new", "New Page", "M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z M14 2v6h6 M12 18v-6 M9 15h6"),
        new("page_before", "Page Before", "M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z M12 10v6 M9 13l3-3 3 3"),
        new("page_prev", "Previous Page", "M15 18l-6-6 6-6"),
        new("page_next", "Next Page", "M9 18l6-6-6-6"),
        new("paper_style", "Paper Style", "M5 3h10l4 4v14H5z M15 3v4h4 M8 11h8 M8 15h8"),
        new("paper_lined", "Lined Paper", "M4 6h16 M4 10h16 M4 14h16 M4 18h16"),
        new("paper_ruled", "Ruled + Margin", "M8 3v18 M4 8h16 M4 13h16 M4 18h16"),
        new("paper_graph", "Graph Paper", "M3 3h18v18H3z M3 9h18 M3 15h18 M9 3v18 M15 3v18"),
        new("paper_dotted", "Dotted Paper", "M6 6h.5 M12 6h.5 M18 6h.5 M6 12h.5 M12 12h.5 M18 12h.5 M6 18h.5 M12 18h.5 M18 18h.5"),
        new("paper_iso", "Isometric Grid", "M12 3l8 4.5v9L12 21l-8-4.5v-9L12 3z M12 12l8-4.5 M12 12v9 M12 12L4 7.5"),
        new("paper_staves", "Music Staves", "M3 6h18 M3 9h18 M3 12h18 M3 15h18 M3 18h18 M9 15V7l6-1v7"),
        new("paper_plain", "Plain Paper", "M5 3h14v18H5z"),

        new("layers", "Manage & Layers", "M12 3l9 4.5-9 4.5-9-4.5L12 3z M3 12l9 4.5 9-4.5 M3 16.5l9 4.5 9-4.5"),
        new("layer_new", "New Layer", "M12 3l8 4-8 4-8-4 8-4z M4 12l8 4 8-4 M12 17v5 M9.5 19.5h5"),
        new("layer_prev", "Previous Layer", "M12 4l8 4-8 4-8-4 8-4z M12 14v7 M9 18l3 3 3-3"),
        new("layer_next", "Next Layer", "M12 20l8-4-8-4-8 4 8 4z M12 10V3 M9 6l3-3 3 3"),
        new("sidebar", "Sidebar", "M3 3h18v18H3z M9 3v18"),
        new("fullscreen", "Fullscreen", "M8 3H5a2 2 0 0 0-2 2v3 M21 8V5a2 2 0 0 0-2-2h-3 M3 16v3a2 2 0 0 0 2 2h3 M16 21h3a2 2 0 0 0 2-2v-3"),
        new("save", "Save Document", "M19 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11l5 5v11a2 2 0 0 1-2 2z M17 21v-8H7v8 M7 3v5h8"),
        new("export_pdf", "Export PDF", "M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z M14 2v6h6 M12 11v7 M9 15l3 3 3-3"),
        new("duplicate", "Duplicate Page", "M8 8h12v12H8z M4 16V4h12"),
        new("arrow_up", "Move Page Up", "M12 19V5 M5 12l7-7 7 7"),
        new("arrow_down", "Move Page Down", "M12 5v14 M5 12l7 7 7-7"),
        new("trash", "Delete Page", "M3 6h18 M8 6V4h8v2 M6 6l1 14h10l1-14"),

        // --- Pen Lock & Zoom ---
        new("lock_open", "Pen Lock (Unlocked)", "M7 11V7a5 5 0 0 1 9.9-1 M5 11h14v10H5z"),
        new("lock_closed", "Pen Lock (Locked)", "M7 11V7a5 5 0 0 1 10 0v4 M5 11h14v10H5z"),
        new("zoom_fit", "Zoom Fit", "M15 3h6v6 M9 21H3v-6 M21 3l-7 7 M3 21l7-7"),
        new("zoom_100", "Zoom 100%", "M11 4a7 7 0 1 0 0 14 7 7 0 1 0 0-14z M21 21l-4.3-4.3 M11 8v6 M9.5 9.5L11 8"),
        new("zoom_in", "Zoom In", "M11 4a7 7 0 1 0 0 14 7 7 0 1 0 0-14z M21 21l-4.35-4.35 M11 8v6 M8 11h6"),
        new("zoom_out", "Zoom Out", "M11 4a7 7 0 1 0 0 14 7 7 0 1 0 0-14z M21 21l-4.35-4.35 M8 11h6"),

        // --- AI, Text, Undo & Clipboard ---
        new("gemini", "Gemini AI", "M12 2C12 8.2 15.8 12 22 12C15.8 12 12 15.8 12 22C12 15.8 8.2 12 2 12C8.2 12 12 8.2 12 2Z"),
        new("text", "Text Tool", "M4 7V4h16v3 M9 20h6 M12 4v16"),
        new("text_only", "Text Only (No Kbd)", "M3 4h18v16H3z M8 8h8 M12 8v8"),
        new("latex", "LaTeX Formula", "M18 5H7l6 7-6 7h11"),
        new("text_palette", "Text Color", "M7 16l5-12 5 12 M9 12h6 M4 20h16"),
        new("undo", "Undo", "M9 14L4 9l5-5 M20 20v-7a4 4 0 0 0-4-4H4"),
        new("redo", "Redo", "M15 14l5-5-5-5 M4 20v-7a4 4 0 0 1 4-4h12"),
        new("cut", "Cut", "M6 6a2.5 2.5 0 1 0 0 .01 M6 18a2.5 2.5 0 1 0 0 .01 M20 4L8.12 15.88 M14.47 14.48L20 20 M8.12 8.12L12 12"),
        new("copy", "Copy", "M9 9h11v11H9z M5 15H4a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1h10a1 1 0 0 1 1 1v1"),
        new("paste", "Paste", "M9 4h6v3H9z M6 6H5a1 1 0 0 0-1 1v13a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1V7a1 1 0 0 0-1-1h-1 M9 13h6 M9 17h4"),
        new("delete_sel", "Delete Selection", "M4 5h16v14H4z M9 9l6 6 M15 9l-6 6"),
        new("clipboard", "Clipboard History", "M9 4h6v3H9z M6 6H5a1 1 0 0 0-1 1v13a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1V7a1 1 0 0 0-1-1h-1 M12 11v4l2.5 1.5"),

        // --- Extras for custom user slices ---
        new("keyboard", "Keyboard", "M2 6h20v12H2z M6 10h2 M10 10h2 M14 10h2 M18 10h.1 M7 14h10"),
        new("bolt", "Custom Shortcut", "M13 2L3 14h8l-1 8 10-12h-8l1-8z"),
        new("globe", "Web Link / App", "M12 2a10 10 0 1 0 0 20 10 10 0 1 0 0-20z M2 12h20 M12 2a15.3 15.3 0 0 1 4 10 15.3 15.3 0 0 1-4 10 15.3 15.3 0 0 1-4-10 15.3 15.3 0 0 1 4-10z")
    ];

    private static readonly Dictionary<string, string> Map =
        All.ToDictionary(i => i.Key, i => i.PathData, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Authentic Xournal++ 1.3.8 Lucide toolbar SVG paths extracted directly from Xournal++'s
    /// iconsLucide-dark action icons, powering the "Real App Icons" wheel style!
    /// </summary>
    private static readonly Dictionary<string, string> RealXournalMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pen"] = "M17 3a2.828 2.828 0 1 1 4 4L7.5 20.5 2 22l1.5-5.5L17 3z",
        ["highlighter"] = "M9 11l-6 6v3h9l3-3 M22 12l-4.6 4.6a2 2 0 0 1-2.8 0l-5.2-5.2a2 2 0 0 1 0-2.8L14 4",
        ["eraser"] = "M20 20H7l-4-4c-.5-.5-.5-1.5 0-2L13 4l7 7-9 9 M6 11l7 7",
        ["text"] = "M4 7V4h16v3 M9 20h6 M12 4v16",
        ["latex"] = "M18 7V4H6l6 8-6 8h12v-3",
        ["image"] = "M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M9 7a2 2 0 1 0 0 4 2 2 0 1 0 0-4z M21 15l-3.09-3.09a2 2 0 0 0-2.83 0L6 21",
        ["fill_bucket"] = "M12 2a10 10 0 1 0 0 20 10 10 0 1 0 0-20z M12 2a10 10 0 0 1 0 20V2z",
        ["line_solid"] = "M2 12h20",
        ["line_dashed"] = "M2 12h3.5 M9.5 12h5 M18.5 12h3.5",
        ["line_dashdot"] = "M2 12h1 M6 12h5 M14 12h1 M18 12h4",
        ["line_dotted"] = "M3 12h1 M8.5 12h1 M14 12h1 M19.5 12h1",
        ["select_rect"] = "M4 2a2 2 0 0 0-2 2 M8 2h2 M14 2h2 M4 22a2 2 0 0 1-2-2 M22 8v2 M22 14v2 M22 20a2 2 0 0 1-2 2 M14 22h2 M8 22h2 M20 2a2 2 0 0 1 2 2 M2 14v2 M2 8v2",
        ["lasso"] = "M7 22a5 5 0 0 1-2-4 M3.3 14A6.8 6.8 0 0 1 2 10c0-4.4 4.5-8 10-8s10 3.6 10 8-4.5 8-10 8a12 12 0 0 1-5-1 M5 18a2 2 0 1 0 0-4 2 2 0 0 0 0 4z",
        ["cursor"] = "M9 9l5 12 1.77-5.23L21 14 9 9z M16.07 16.07l4.24 4.24 M7.19 2.24l.78 2.9 M5.14 7.97l-2.9-.78 M13.95 4.05l-2.12 2.12 M6.17 11.83l-2.12 2.12",
        ["ruler"] = "M5 5l14 14",
        ["arrow"] = "M19 13v6h-6 M5 5l14 14",
        ["rect"] = "M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z",
        ["ellipse"] = "M12 2a10 10 0 1 0 0 20 10 10 0 1 0 0-20z",
        ["spline"] = "M5 17A12 12 0 0 1 17 5 M5 16V4 M17 3h4v4h-4z M3 17h4v4H3z",
        ["coords"] = "M2 2v20h20",
        ["shape_rec"] = "M15 4V2 M15 16v-2 M8 9h2 M20 9h2 M17.8 11.8L19 13 M17.8 6.2L19 5 M3 21l9-9 M12.2 6.2L11 5",
        ["setsquare"] = "M3.8 2.6v16.4a1.5 1.5 0 0 0 1.5 1.5h16.2a1.5 1.5 0 0 0 1.1-2.5L6.2 1.6a1.5 1.5 0 0 0-2.4 1z M8.5 7.5a6.4 6.4 0 0 0 8.5 8.5L8.5 7.5z",
        ["compass"] = "M7.3 4.3l2.4 4.2 M9.7 16.1l-2.4 4.2 M11.8 12.2h9.4 M12 2a10 10 0 1 0 0 20 10 10 0 1 0 0-20z",
        ["grid_snap"] = "M6 15l-4-4 6.75-6.77a7.79 7.79 0 0 1 11 11L13 22l-4-4 6.39-6.36a2.14 2.14 0 0 0-3-3L6 15 M5 8l4 4 M12 15l4 4",
        ["rot_snap"] = "M21 2v6h-6 M21 13a9 9 0 1 1-3-7.7L21 8",
        ["hand"] = "M18 11V6a2 2 0 0 0-4 0 M14 10V4a2 2 0 0 0-4 0v2 M10 10.5V6a2 2 0 0 0-4 0v8 M18 8a2 2 0 1 1 4 0v6a8 8 0 0 1-8 8h-2c-2.8 0-4.5-.86-5.99-2.34l-3.6-3.6a2 2 0 0 1 2.83-2.82L7 15",
        ["undo"] = "M3 7v6h6 M21 17a9 9 0 0 0-9-9 9 9 0 0 0-6 2.3L3 13",
        ["redo"] = "M21 7v6h-6 M3 17a9 9 0 0 1 9-9 9 9 0 0 1 6 2.3l3 2.7",
        ["copy"] = "M11 9h9a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2h-9a2 2 0 0 1-2-2v-9a2 2 0 0 1 2-2z M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1",
        ["cut"] = "M6 3a3 3 0 1 0 0 6 3 3 0 1 0 0-6z M6 15a3 3 0 1 0 0 6 3 3 0 1 0 0-6z M20 4L8.12 15.88 M14.47 14.48L20 20 M8.12 8.12L12 12",
        ["paste"] = "M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2 M9 2h6a1 1 0 0 1 1 1v2a1 1 0 0 1-1 1H9a1 1 0 0 1-1-1V3a1 1 0 0 1 1-1z",
        ["page_new"] = "M14.5 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7.5L14.5 2z M14 2v6h6 M12 18v-6 M9 15h6",
        ["trash"] = "M14.5 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7.5L14.5 2z M14 2v6h6 M9.5 12.5l5 5 M14.5 12.5l-5 5",
        ["save"] = "M19 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11l5 5v11a2 2 0 0 1-2 2z M17 21v-8H7v8 M7 3v5h8",
        ["export_pdf"] = "M14.5 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7.5L14.5 2z M14 2v6h6 M4 10h8v4H4z",
        ["fullscreen"] = "M21 21l-6-6 M21 21v-4.8 M21 21h-4.8 M3 16.2V21h4.8 M3 21l6-6 M21 7.8V3h-4.8 M21 3l-6 6 M3 7.8V3h4.8 M3 3l6 6",
        ["sidebar"] = "M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M10 3v18 M6.5 7v1 M6.5 12v1 M6.5 17v1",
        ["gemini"] = "M12 2C12 8.2 15.8 12 22 12C15.8 12 12 15.8 12 22C12 15.8 8.2 12 2 12C8.2 12 12 8.2 12 2Z"
    };

    public static bool TryGetPath(string key, out string path) => Map.TryGetValue(key, out path!);

    public static bool TryGetRealAppPath(string key, out string path)
    {
        if (RealXournalMap.TryGetValue(key, out path!)) return true;
        return Map.TryGetValue(key, out path!);
    }

    public static string GetPath(string key, bool useRealAppIcons = false)
    {
        if (useRealAppIcons && RealXournalMap.TryGetValue(key, out var rp)) return rp;
        return Map.TryGetValue(key, out var p) ? p : Map["pen"];
    }
}

public static class XournalActionCatalog
{
    public static readonly IReadOnlyList<XournalActionPreset> All =
    [
        // Pen & Full Xournal++ 12-Color Palette
        new("Pen (Freehand)", "pen", "", "pen"),
        new("Pen Color: Black", "pen_color", "0x000000", "palette"),
        new("Pen Color: Dark Blue", "pen_color", "0x002e99", "palette"),
        new("Pen Color: Light Blue", "pen_color", "0x64baff", "palette"),
        new("Pen Color: Dark Green", "pen_color", "0x3a9104", "palette"),
        new("Pen Color: Light Green", "pen_color", "0x9bdb4d", "palette"),
        new("Pen Color: Yellow", "pen_color", "0xffe16b", "palette"),
        new("Pen Color: Orange", "pen_color", "0xffa154", "palette"),
        new("Pen Color: Red", "pen_color", "0xed5353", "palette"),
        new("Pen Color: Magenta", "pen_color", "0xff00ff", "palette"),
        new("Pen Color: Purple", "pen_color", "0xcd9ef7", "palette"),
        new("Pen Color: Gray", "pen_color", "0x808080", "palette"),
        new("Pen Color: White", "pen_color", "0xffffff", "palette"),
        new("Pen Size: Very Fine", "pen_size", "very_fine", "pen_size", DefaultKeepOpen: true),
        new("Pen Size: Fine", "pen_size", "fine", "pen_size", DefaultKeepOpen: true),
        new("Pen Size: Medium", "pen_size", "medium", "pen_size", DefaultKeepOpen: true),
        new("Pen Size: Thick", "pen_size", "thick", "pen_size", DefaultKeepOpen: true),
        new("Pen Size: Very Thick", "pen_size", "very_thick", "pen_size", DefaultKeepOpen: true),
        new("Pen Line Style: Solid", "pen_line_style", "plain", "line_solid", DefaultKeepOpen: true),
        new("Pen Line Style: Dashed", "pen_line_style", "dash", "line_dashed", DefaultKeepOpen: true),
        new("Pen Line Style: Dash-Dot", "pen_line_style", "dashdot", "line_dashdot", DefaultKeepOpen: true),
        new("Pen Line Style: Dotted", "pen_line_style", "dot", "line_dotted", DefaultKeepOpen: true),
        new("Pen Fill / Bucket (Toggle)", "toggle_pen_fill", "", "fill_bucket", DefaultKeepOpen: true),

        // Highlighter & Laser
        new("Highlighter: Yellow", "highlighter", "0xffff00", "highlighter"),
        new("Highlighter: Green", "highlighter", "0x00ff00", "highlighter"),
        new("Highlighter: Pink", "highlighter", "0xff4da6", "highlighter"),
        new("Highlighter: Blue", "highlighter", "0x00c0ff", "highlighter"),
        new("Highlighter: Orange", "highlighter", "0xffa154", "highlighter"),
        new("Highlighter Fill (Toggle)", "toggle_highlighter_fill", "", "hl_fill", DefaultKeepOpen: true),
        new("Highlighter Size: Medium", "highlighter_size", "medium", "size_ring", DefaultKeepOpen: true),
        new("Highlighter Size: Thick", "highlighter_size", "thick", "size_ring", DefaultKeepOpen: true),
        new("Highlighter Size: Very Thick", "highlighter_size", "very_thick", "size_ring", DefaultKeepOpen: true),
        new("Laser Pointer Pen", "laser_pen", "", "laser"),

        // Eraser
        new("Eraser", "eraser", "", "eraser"),
        new("Eraser Mode: Delete Stroke", "eraser_mode", "delete_stroke", "eraser_stroke"),
        new("Eraser Mode: Standard", "eraser_mode", "standard", "eraser_standard"),
        new("Eraser Mode: Whiteout", "eraser_mode", "whiteout", "eraser_whiteout"),
        new("Eraser Size: Fine", "eraser_size", "fine", "size_ring", DefaultKeepOpen: true),
        new("Eraser Size: Medium", "eraser_size", "medium", "size_ring", DefaultKeepOpen: true),
        new("Eraser Size: Thick", "eraser_size", "thick", "size_ring", DefaultKeepOpen: true),

        // Rulers, Shapes & Snapping
        new("Draw Straight Line (Ruler)", "draw_line", "", "ruler"),
        new("Toggle Set-Square", "setsquare", "", "setsquare"),
        new("Toggle Compass", "compass", "", "compass"),
        new("Draw Rectangle", "draw_rect", "", "rect"),
        new("Draw Ellipse / Circle", "draw_ellipse", "", "ellipse"),
        new("Draw Arrow", "draw_arrow", "", "arrow"),
        new("Draw Double Arrow", "draw_double_arrow", "", "double_arrow"),
        new("Draw Spline Curve", "draw_spline", "", "spline"),
        new("Draw Coordinate Axes", "draw_coords", "", "coords"),
        new("Shape Recognizer", "draw_shape_rec", "", "shape_rec"),
        new("Toggle Grid Snapping", "toggle_grid_snap", "", "grid_snap", DefaultKeepOpen: true),
        new("Toggle Rotation Snapping", "toggle_rot_snap", "", "rot_snap", DefaultKeepOpen: true),

        // Selection, Navigation & Insert
        new("Select Rectangle (Box)", "select_rect", "", "select_rect"),
        new("Select Region (Lasso)", "select_lasso", "", "lasso"),
        new("Select Object", "select_object", "", "cursor"),
        new("Select All on Page", "select_all", "", "select_all"),
        new("Vertical Space Tool", "vertical_space", "", "vertical_space"),
        new("Hand / Pan Tool", "hand", "", "hand"),
        new("Insert Image Tool", "image", "", "image"),
        new("Select PDF Text", "select_pdf_text", "", "text_only"),

        // Text & LaTeX
        new("Text Tool (T)", "text", "", "text"),
        new("Text Color: Black", "text", "0x000000", "text_palette"),
        new("Text Color: Dark Blue", "text", "0x002e99", "text_palette"),
        new("Text Color: Red", "text", "0xed5353", "text_palette"),
        new("Text Color: Dark Green", "text", "0x3a9104", "text_palette"),
        new("Text Color: Purple", "text", "0x8b5cf6", "text_palette"),
        new("Insert LaTeX Formula", "latex", "", "latex"),

        // Edit & Document
        new("Undo", "undo", "", "undo", DefaultKeepOpen: true),
        new("Redo", "redo", "", "redo", DefaultKeepOpen: true),
        new("Cut Selection", "cut", "", "cut"),
        new("Copy Selection", "copy", "", "copy"),
        new("Paste", "paste", "", "paste"),
        new("Delete Selection", "delete_selection", "", "delete_sel", DefaultKeepOpen: true),
        new("Save Document (Ctrl+S)", "save", "", "save"),
        new("Export as PDF", "export_pdf", "", "export_pdf"),
        new("Toggle Fullscreen", "toggle_fullscreen", "", "fullscreen"),

        // Pages, Backgrounds & Layers
        new("Previous Page", "page_prev", "", "page_prev", DefaultKeepOpen: true),
        new("Next Page", "page_next", "", "page_next", DefaultKeepOpen: true),
        new("New Page After", "page_new_after", "", "page_new", DefaultKeepOpen: true),
        new("New Page Before", "page_new_before", "", "page_before", DefaultKeepOpen: true),
        new("Page Style: Lined", "page_bg", "lined", "paper_lined"),
        new("Page Style: Ruled (Margin)", "page_bg", "ruled", "paper_ruled"),
        new("Page Style: Graph / Grid", "page_bg", "graph", "paper_graph"),
        new("Page Style: Dotted", "page_bg", "dotted", "paper_dotted"),
        new("Page Style: Isometric", "page_bg", "isodotted", "paper_iso"),
        new("Page Style: Music Staves", "page_bg", "staves", "paper_staves"),
        new("Page Style: Plain White", "page_bg", "plain", "paper_plain"),
        new("Toggle Page Sidebar", "toggle_sidebar", "", "sidebar"),
        new("Duplicate Page", "page_duplicate", "", "duplicate", DefaultKeepOpen: true),
        new("Move Page Up", "page_move_up", "", "arrow_up", DefaultKeepOpen: true),
        new("Move Page Down", "page_move_down", "", "arrow_down", DefaultKeepOpen: true),
        new("Delete Current Page", "page_delete", "", "trash"),
        new("New Layer Above", "layer_new", "", "layer_new"),
        new("Previous Layer", "layer_prev", "", "layer_prev", DefaultKeepOpen: true),
        new("Next Layer", "layer_next", "", "layer_next", DefaultKeepOpen: true),

        // Zoom
        new("Zoom to Fit", "zoom_fit", "", "zoom_fit", DefaultKeepOpen: true),
        new("Zoom 100%", "zoom_100", "", "zoom_100", DefaultKeepOpen: true),
        new("Zoom In", "zoom_in", "", "zoom_in", DefaultKeepOpen: true),
        new("Zoom Out", "zoom_out", "", "zoom_out", DefaultKeepOpen: true)
    ];

    public static int FindIndex(string cmd, string arg1)
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (string.Equals(All[i].Command, cmd, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(All[i].Arg1, arg1 ?? "", StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }
}

public static class DefaultRingLayout
{
    /// <summary>
    /// Compact, uncluttered 8-slice top-level wheel (45° per slice) designed specifically for Xournal++ 1.3.8:
    /// - 0 duplicate buttons anywhere across the entire tree.
    /// - Every icon-based button has its own unique, unmistakable vector icon.
    /// - Full 12-color Xournal++ palette auto-arranged in a spacious 2-tier concentric arc.
    /// - No standalone Keyboard button (Windows 11 Floating Compact Keyboard opens cleanly inside Text (T)).
    /// - Repeatable actions (Undo, Redo, Prev/Next Page, New Page, Move Page, Zoom, Pen Lock, Fill, Snapping) stay open.
    /// </summary>
    public static List<RingMainItem> CreateDefaultItems() =>
    [
        // 1. PEN (12:00) — Full 12-Color Xournal++ Palette, Sizes, Line Styles, Fill/Bucket, Highlighter, Laser
        new RingMainItem
        {
            Id = "pen",
            Label = "Pen",
            SubLabel = "Colors, Size, Fill, Highlighter",
            IconKey = "pen",
            AccentHex = "#38BDF8",
            ActiveMatchTool = "pen",
            DirectAction = new RingAction { Command = "pen" },
            SubItems =
            [
                new RingSubItem
                {
                    Id = "pen_colors_grp",
                    Label = "Pen Colors",
                    IconKey = "palette",
                    AccentHex = "#38BDF8",
                    Action = new RingAction { Command = "pen" },
                    SubItems =
                    [
                        // Tier 1 (6 Core Writing Colors from Xournal++ Palette)
                        new RingSubItem { Id = "pen_black", Label = "Black", SwatchHex = "#14181F", ActiveMatchTool = "pen", ActiveMatchColor = 0x000000, Action = new RingAction { Command = "pen_color", Arg1 = "0x000000" } },
                        new RingSubItem { Id = "pen_dblue", Label = "Dark Blue", SwatchHex = "#002E99", ActiveMatchTool = "pen", ActiveMatchColor = 0x002e99, Action = new RingAction { Command = "pen_color", Arg1 = "0x002e99" } },
                        new RingSubItem { Id = "pen_red", Label = "Red", SwatchHex = "#ED5353", ActiveMatchTool = "pen", ActiveMatchColor = 0xed5353, Action = new RingAction { Command = "pen_color", Arg1 = "0xed5353" } },
                        new RingSubItem { Id = "pen_dgreen", Label = "Dark Green", SwatchHex = "#3A9104", ActiveMatchTool = "pen", ActiveMatchColor = 0x3a9104, Action = new RingAction { Command = "pen_color", Arg1 = "0x3a9104" } },
                        new RingSubItem { Id = "pen_orange", Label = "Orange", SwatchHex = "#FFA154", ActiveMatchTool = "pen", ActiveMatchColor = 0xffa154, Action = new RingAction { Command = "pen_color", Arg1 = "0xffa154" } },
                        new RingSubItem { Id = "pen_purple", Label = "Purple", SwatchHex = "#CD9EF7", ActiveMatchTool = "pen", ActiveMatchColor = 0xcd9ef7, Action = new RingAction { Command = "pen_color", Arg1 = "0xcd9ef7" } },
                        // Tier 2 (6 Accent & Light Colors from Xournal++ Palette)
                        new RingSubItem { Id = "pen_lblue", Label = "Light Blue", SwatchHex = "#64BAFF", ActiveMatchTool = "pen", ActiveMatchColor = 0x64baff, Action = new RingAction { Command = "pen_color", Arg1 = "0x64baff" } },
                        new RingSubItem { Id = "pen_lgreen", Label = "Light Green", SwatchHex = "#9BDB4D", ActiveMatchTool = "pen", ActiveMatchColor = 0x9bdb4d, Action = new RingAction { Command = "pen_color", Arg1 = "0x9bdb4d" } },
                        new RingSubItem { Id = "pen_yellow", Label = "Yellow", SwatchHex = "#FFE16B", ActiveMatchTool = "pen", ActiveMatchColor = 0xffe16b, Action = new RingAction { Command = "pen_color", Arg1 = "0xffe16b" } },
                        new RingSubItem { Id = "pen_magenta", Label = "Magenta", SwatchHex = "#FF00FF", ActiveMatchTool = "pen", ActiveMatchColor = 0xff00ff, Action = new RingAction { Command = "pen_color", Arg1 = "0xff00ff" } },
                        new RingSubItem { Id = "pen_gray", Label = "Gray", SwatchHex = "#808080", ActiveMatchTool = "pen", ActiveMatchColor = 0x808080, Action = new RingAction { Command = "pen_color", Arg1 = "0x808080" } },
                        new RingSubItem { Id = "pen_white", Label = "White", SwatchHex = "#F8FAFC", ActiveMatchTool = "pen", ActiveMatchColor = 0xffffff, Action = new RingAction { Command = "pen_color", Arg1 = "0xffffff" } }
                    ]
                },
                new RingSubItem
                {
                    Id = "pen_size_grp",
                    Label = "Pen Size",
                    IconKey = "pen_size",
                    AccentHex = "#38BDF8",
                    Action = new RingAction { Command = "pen_size", Arg1 = "medium", KeepWheelOpen = true },
                    SubItems =
                    [
                        new RingSubItem { Id = "pen_vfine", Label = "Very Fine", SizeDotDiameter = 4.5, ActiveMatchSize = "veryThin", ActiveMatchSizeTool = "pen", Action = new RingAction { Command = "pen_size", Arg1 = "very_fine", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pen_fine", Label = "Fine", SizeDotDiameter = 7, ActiveMatchSize = "thin", ActiveMatchSizeTool = "pen", Action = new RingAction { Command = "pen_size", Arg1 = "fine", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pen_med", Label = "Medium", SizeDotDiameter = 10.5, ActiveMatchSize = "medium", ActiveMatchSizeTool = "pen", Action = new RingAction { Command = "pen_size", Arg1 = "medium", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pen_thick", Label = "Thick", SizeDotDiameter = 14.5, ActiveMatchSize = "thick", ActiveMatchSizeTool = "pen", Action = new RingAction { Command = "pen_size", Arg1 = "thick", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pen_vthick", Label = "Very Thick", SizeDotDiameter = 18.5, ActiveMatchSize = "veryThick", ActiveMatchSizeTool = "pen", Action = new RingAction { Command = "pen_size", Arg1 = "very_thick", KeepWheelOpen = true } }
                    ]
                },
                new RingSubItem
                {
                    Id = "pen_style_grp",
                    Label = "Line Style",
                    IconKey = "line_styles",
                    AccentHex = "#38BDF8",
                    Action = new RingAction { Command = "pen_line_style", Arg1 = "plain", KeepWheelOpen = true },
                    SubItems =
                    [
                        new RingSubItem { Id = "pen_solid", Label = "Solid Line", IconKey = "line_solid", AccentHex = "#38BDF8", ActiveMatchLineStyle = "plain", Action = new RingAction { Command = "pen_line_style", Arg1 = "plain", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pen_dashed", Label = "Dashed Line", IconKey = "line_dashed", AccentHex = "#38BDF8", ActiveMatchLineStyle = "dash", Action = new RingAction { Command = "pen_line_style", Arg1 = "dash", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pen_dashdot", Label = "Dash-Dot Line", IconKey = "line_dashdot", AccentHex = "#38BDF8", ActiveMatchLineStyle = "dashdot", Action = new RingAction { Command = "pen_line_style", Arg1 = "dashdot", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pen_dotted", Label = "Dotted Line", IconKey = "line_dotted", AccentHex = "#38BDF8", ActiveMatchLineStyle = "dot", Action = new RingAction { Command = "pen_line_style", Arg1 = "dot", KeepWheelOpen = true } }
                    ]
                },
                new RingSubItem
                {
                    Id = "pen_fill",
                    Label = "Fill / Bucket",
                    IconKey = "fill_bucket",
                    AccentHex = "#38BDF8",
                    ActiveMatchToggle = "pen_fill",
                    Action = new RingAction { Command = "toggle_pen_fill", KeepWheelOpen = true }
                },
                new RingSubItem
                {
                    Id = "hl_grp",
                    Label = "Highlighter",
                    IconKey = "highlighter",
                    AccentHex = "#FACC15",
                    ActiveMatchTool = "highlighter",
                    Action = new RingAction { Command = "highlighter", Arg1 = "0xffff00" },
                    SubItems =
                    [
                        new RingSubItem { Id = "hl_yellow", Label = "Yellow Highlight", SwatchHex = "#FFF133", ActiveMatchTool = "highlighter", ActiveMatchColor = 0xffff00, Action = new RingAction { Command = "highlighter", Arg1 = "0xffff00" } },
                        new RingSubItem { Id = "hl_green", Label = "Green Highlight", SwatchHex = "#39E639", ActiveMatchTool = "highlighter", ActiveMatchColor = 0x00ff00, Action = new RingAction { Command = "highlighter", Arg1 = "0x00ff00" } },
                        new RingSubItem { Id = "hl_pink", Label = "Pink Highlight", SwatchHex = "#FF4DA6", ActiveMatchTool = "highlighter", ActiveMatchColor = 0xff4da6, Action = new RingAction { Command = "highlighter", Arg1 = "0xff4da6" } },
                        new RingSubItem { Id = "hl_blue", Label = "Blue Highlight", SwatchHex = "#00C0FF", ActiveMatchTool = "highlighter", ActiveMatchColor = 0x00c0ff, Action = new RingAction { Command = "highlighter", Arg1 = "0x00c0ff" } },
                        new RingSubItem { Id = "hl_orange", Label = "Orange Highlight", SwatchHex = "#FFA154", ActiveMatchTool = "highlighter", ActiveMatchColor = 0xffa154, Action = new RingAction { Command = "highlighter", Arg1 = "0xffa154" } },
                        new RingSubItem { Id = "hl_fill_btn", Label = "Highlighter Fill", IconKey = "hl_fill", AccentHex = "#FACC15", ActiveMatchToggle = "highlighter_fill", Action = new RingAction { Command = "toggle_highlighter_fill", KeepWheelOpen = true } },
                        new RingSubItem { Id = "hl_med", Label = "Medium Tip", SizeDotDiameter = 10, ActiveMatchSize = "medium", ActiveMatchSizeTool = "highlighter", Action = new RingAction { Command = "highlighter_size", Arg1 = "medium", KeepWheelOpen = true } },
                        new RingSubItem { Id = "hl_thick", Label = "Thick Tip", SizeDotDiameter = 14.5, ActiveMatchSize = "thick", ActiveMatchSizeTool = "highlighter", Action = new RingAction { Command = "highlighter_size", Arg1 = "thick", KeepWheelOpen = true } },
                        new RingSubItem { Id = "hl_vthick", Label = "Very Thick Tip", SizeDotDiameter = 18.5, ActiveMatchSize = "veryThick", ActiveMatchSizeTool = "highlighter", Action = new RingAction { Command = "highlighter_size", Arg1 = "very_thick", KeepWheelOpen = true } }
                    ]
                },
                new RingSubItem
                {
                    Id = "pen_laser",
                    Label = "Laser Pointer",
                    IconKey = "laser",
                    AccentHex = "#F43F5E",
                    Action = new RingAction { Command = "laser_pen" }
                }
            ]
        },

        // 2. ERASER (1:30) — Delete Stroke, Standard, Whiteout, Eraser Size
        new RingMainItem
        {
            Id = "eraser",
            Label = "Eraser",
            SubLabel = "Stroke, Standard, Whiteout",
            IconKey = "eraser",
            AccentHex = "#F472B6",
            ActiveMatchTool = "eraser",
            DirectAction = new RingAction { Command = "eraser" },
            SubItems =
            [
                new RingSubItem { Id = "er_stroke", Label = "Delete Stroke", IconKey = "eraser_stroke", AccentHex = "#F472B6", ActiveMatchEraserType = "deleteStroke", Action = new RingAction { Command = "eraser_mode", Arg1 = "delete_stroke" } },
                new RingSubItem { Id = "er_std", Label = "Standard Eraser", IconKey = "eraser_standard", AccentHex = "#F472B6", ActiveMatchEraserType = "default", Action = new RingAction { Command = "eraser_mode", Arg1 = "standard" } },
                new RingSubItem { Id = "er_white", Label = "Whiteout", IconKey = "eraser_whiteout", AccentHex = "#F472B6", ActiveMatchEraserType = "whiteout", Action = new RingAction { Command = "eraser_mode", Arg1 = "whiteout" } },
                new RingSubItem
                {
                    Id = "er_size_grp",
                    Label = "Eraser Size",
                    IconKey = "size_ring",
                    AccentHex = "#F472B6",
                    Action = new RingAction { Command = "eraser_size", Arg1 = "medium", KeepWheelOpen = true },
                    SubItems =
                    [
                        new RingSubItem { Id = "er_s_fine", Label = "Fine Eraser", SizeDotDiameter = 7, ActiveMatchSize = "thin", ActiveMatchSizeTool = "eraser", Action = new RingAction { Command = "eraser_size", Arg1 = "fine", KeepWheelOpen = true } },
                        new RingSubItem { Id = "er_s_med", Label = "Medium Eraser", SizeDotDiameter = 12, ActiveMatchSize = "medium", ActiveMatchSizeTool = "eraser", Action = new RingAction { Command = "eraser_size", Arg1 = "medium", KeepWheelOpen = true } },
                        new RingSubItem { Id = "er_s_thick", Label = "Thick Eraser", SizeDotDiameter = 17, ActiveMatchSize = "thick", ActiveMatchSizeTool = "eraser", Action = new RingAction { Command = "eraser_size", Arg1 = "thick", KeepWheelOpen = true } }
                    ]
                }
            ]
        },

        // 3. RULERS, SHAPES & SELECT (3:00) — Straight Line, Setsquare, Compass, All Shapes, Selection Tools, Snapping
        new RingMainItem
        {
            Id = "rulers",
            Label = "Rulers & Select",
            SubLabel = "Setsquare, Shapes, Select",
            IconKey = "ruler",
            AccentHex = "#F59E0B",
            ActiveMatchDrawingType = "line",
            DirectAction = new RingAction { Command = "draw_line" },
            SubItems =
            [
                new RingSubItem { Id = "rl_setsq", Label = "Set-Square", IconKey = "setsquare", AccentHex = "#F59E0B", ActiveMatchToggle = "setsquare", Action = new RingAction { Command = "setsquare" } },
                new RingSubItem { Id = "rl_comp", Label = "Compass", IconKey = "compass", AccentHex = "#F59E0B", ActiveMatchToggle = "compass", Action = new RingAction { Command = "compass" } },
                new RingSubItem
                {
                    Id = "rl_shapes_grp",
                    Label = "Shapes",
                    IconKey = "shapes_group",
                    AccentHex = "#F59E0B",
                    Action = new RingAction { Command = "draw_rect" },
                    SubItems =
                    [
                        new RingSubItem { Id = "rl_rect", Label = "Rectangle", IconKey = "rect", AccentHex = "#F59E0B", ActiveMatchDrawingType = "rectangle", Action = new RingAction { Command = "draw_rect" } },
                        new RingSubItem { Id = "rl_ell", Label = "Ellipse / Circle", IconKey = "ellipse", AccentHex = "#F59E0B", ActiveMatchDrawingType = "ellipse", Action = new RingAction { Command = "draw_ellipse" } },
                        new RingSubItem { Id = "rl_arrow", Label = "Arrow", IconKey = "arrow", AccentHex = "#F59E0B", ActiveMatchDrawingType = "arrow", Action = new RingAction { Command = "draw_arrow" } },
                        new RingSubItem { Id = "rl_darrow", Label = "Double Arrow", IconKey = "double_arrow", AccentHex = "#F59E0B", ActiveMatchDrawingType = "doubleArrow", Action = new RingAction { Command = "draw_double_arrow" } },
                        new RingSubItem { Id = "rl_spline", Label = "Spline Curve", IconKey = "spline", AccentHex = "#F59E0B", ActiveMatchDrawingType = "spline", Action = new RingAction { Command = "draw_spline" } },
                        new RingSubItem { Id = "rl_coord", Label = "Coordinate Axes", IconKey = "coords", AccentHex = "#F59E0B", ActiveMatchDrawingType = "drawCoordinateSystem", Action = new RingAction { Command = "draw_coords" } },
                        new RingSubItem { Id = "rl_rec", Label = "Auto Shape Rec", IconKey = "shape_rec", AccentHex = "#F59E0B", ActiveMatchDrawingType = "strokeRecognizer", Action = new RingAction { Command = "draw_shape_rec" } }
                    ]
                },
                new RingSubItem
                {
                    Id = "sel_tools_grp",
                    Label = "Select & Tools",
                    IconKey = "select_group",
                    AccentHex = "#A78BFA",
                    ActiveMatchTool = "selectRect",
                    Action = new RingAction { Command = "select_rect" },
                    SubItems =
                    [
                        new RingSubItem { Id = "sel_box", Label = "Box Select", IconKey = "select_rect", AccentHex = "#A78BFA", ActiveMatchTool = "selectRect", Action = new RingAction { Command = "select_rect" } },
                        new RingSubItem { Id = "sel_lasso", Label = "Lasso Select", IconKey = "lasso", AccentHex = "#A78BFA", ActiveMatchTool = "selectRegion", Action = new RingAction { Command = "select_lasso" } },
                        new RingSubItem { Id = "sel_obj", Label = "Select Object", IconKey = "cursor", AccentHex = "#A78BFA", ActiveMatchTool = "selectObject", Action = new RingAction { Command = "select_object" } },
                        new RingSubItem { Id = "sel_all", Label = "Select All", IconKey = "select_all", AccentHex = "#A78BFA", Action = new RingAction { Command = "select_all" } },
                        new RingSubItem { Id = "sel_vspace", Label = "Vertical Space", IconKey = "vertical_space", AccentHex = "#A78BFA", ActiveMatchTool = "verticalSpace", Action = new RingAction { Command = "vertical_space" } },
                        new RingSubItem { Id = "sel_hand", Label = "Hand / Pan", IconKey = "hand", AccentHex = "#A78BFA", ActiveMatchTool = "hand", Action = new RingAction { Command = "hand" } },
                        new RingSubItem { Id = "sel_image", Label = "Insert Image", IconKey = "image", AccentHex = "#A78BFA", ActiveMatchTool = "image", Action = new RingAction { Command = "image" } }
                    ]
                },
                new RingSubItem
                {
                    Id = "rl_snap_grp",
                    Label = "Snapping",
                    IconKey = "snapping",
                    AccentHex = "#F59E0B",
                    Action = new RingAction { Command = "toggle_grid_snap", KeepWheelOpen = true },
                    SubItems =
                    [
                        new RingSubItem { Id = "rl_grid_snap", Label = "Grid Snap", IconKey = "grid_snap", AccentHex = "#F59E0B", ActiveMatchToggle = "grid_snap", Action = new RingAction { Command = "toggle_grid_snap", KeepWheelOpen = true } },
                        new RingSubItem { Id = "rl_rot_snap", Label = "Rotation Snap", IconKey = "rot_snap", AccentHex = "#F59E0B", ActiveMatchToggle = "rot_snap", Action = new RingAction { Command = "toggle_rot_snap", KeepWheelOpen = true } }
                    ]
                }
            ]
        },

        // 4. PAGES & VIEW (4:30) — New Page, Prev/Next Page, Paper Styles, Manage & Layers (2-tier auto-spaced!)
        new RingMainItem
        {
            Id = "page",
            Label = "Pages & View",
            SubLabel = "Navigate, Paper, Layers",
            IconKey = "page_new",
            AccentHex = "#34D399",
            DirectAction = new RingAction { Command = "page_new_after", KeepWheelOpen = true },
            SubItems =
            [
                new RingSubItem { Id = "pg_prev", Label = "Previous Page", IconKey = "page_prev", AccentHex = "#34D399", Action = new RingAction { Command = "page_prev", KeepWheelOpen = true } },
                new RingSubItem { Id = "pg_next", Label = "Next Page", IconKey = "page_next", AccentHex = "#34D399", Action = new RingAction { Command = "page_next", KeepWheelOpen = true } },
                new RingSubItem
                {
                    Id = "pg_style_grp",
                    Label = "Paper Style",
                    IconKey = "paper_style",
                    AccentHex = "#34D399",
                    Action = new RingAction { Command = "page_bg", Arg1 = "lined" },
                    SubItems =
                    [
                        new RingSubItem { Id = "bg_lined", Label = "Lined Paper", IconKey = "paper_lined", AccentHex = "#34D399", ActiveMatchPageBg = "lined", Action = new RingAction { Command = "page_bg", Arg1 = "lined" } },
                        new RingSubItem { Id = "bg_ruled", Label = "Ruled Margin", IconKey = "paper_ruled", AccentHex = "#34D399", ActiveMatchPageBg = "ruled", Action = new RingAction { Command = "page_bg", Arg1 = "ruled" } },
                        new RingSubItem { Id = "bg_graph", Label = "Graph Paper", IconKey = "paper_graph", AccentHex = "#34D399", ActiveMatchPageBg = "graph", Action = new RingAction { Command = "page_bg", Arg1 = "graph" } },
                        new RingSubItem { Id = "bg_dotted", Label = "Dotted Paper", IconKey = "paper_dotted", AccentHex = "#34D399", ActiveMatchPageBg = "dotted", Action = new RingAction { Command = "page_bg", Arg1 = "dotted" } },
                        new RingSubItem { Id = "bg_iso", Label = "Isometric", IconKey = "paper_iso", AccentHex = "#34D399", ActiveMatchPageBg = "isodotted", Action = new RingAction { Command = "page_bg", Arg1 = "isodotted" } },
                        new RingSubItem { Id = "bg_staves", Label = "Music Staves", IconKey = "paper_staves", AccentHex = "#34D399", ActiveMatchPageBg = "staves", Action = new RingAction { Command = "page_bg", Arg1 = "staves" } },
                        new RingSubItem { Id = "bg_plain", Label = "Plain White", IconKey = "paper_plain", AccentHex = "#34D399", ActiveMatchPageBg = "plain", Action = new RingAction { Command = "page_bg", Arg1 = "plain" } }
                    ]
                },
                new RingSubItem
                {
                    Id = "pg_manage_grp",
                    Label = "Manage & Layers",
                    IconKey = "layers",
                    AccentHex = "#34D399",
                    Action = new RingAction { Command = "toggle_sidebar" },
                    SubItems =
                    [
                        new RingSubItem { Id = "pg_sidebar", Label = "Toggle Sidebar", IconKey = "sidebar", AccentHex = "#34D399", ActiveMatchToggle = "sidebar", Action = new RingAction { Command = "toggle_sidebar", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pg_fullscreen", Label = "Fullscreen", IconKey = "fullscreen", AccentHex = "#34D399", ActiveMatchToggle = "fullscreen", Action = new RingAction { Command = "toggle_fullscreen" } },
                        new RingSubItem { Id = "pg_save", Label = "Save (Ctrl+S)", IconKey = "save", AccentHex = "#34D399", Action = new RingAction { Command = "save" } },
                        new RingSubItem { Id = "pg_export", Label = "Export PDF", IconKey = "export_pdf", AccentHex = "#34D399", Action = new RingAction { Command = "export_pdf" } },
                        new RingSubItem { Id = "pg_before", Label = "Page Before", IconKey = "page_before", AccentHex = "#34D399", Action = new RingAction { Command = "page_new_before", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pg_dup", Label = "Duplicate Page", IconKey = "duplicate", AccentHex = "#34D399", Action = new RingAction { Command = "page_duplicate", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pg_up", Label = "Move Page Up", IconKey = "arrow_up", AccentHex = "#34D399", Action = new RingAction { Command = "page_move_up", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pg_down", Label = "Move Page Down", IconKey = "arrow_down", AccentHex = "#34D399", Action = new RingAction { Command = "page_move_down", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pg_del", Label = "Delete Page", IconKey = "trash", AccentHex = "#F87171", Action = new RingAction { Command = "page_delete" } },
                        new RingSubItem { Id = "ly_new", Label = "New Layer", IconKey = "layer_new", AccentHex = "#34D399", Action = new RingAction { Command = "layer_new" } },
                        new RingSubItem { Id = "ly_prev", Label = "Previous Layer", IconKey = "layer_prev", AccentHex = "#34D399", Action = new RingAction { Command = "layer_prev", KeepWheelOpen = true } },
                        new RingSubItem { Id = "ly_next", Label = "Next Layer", IconKey = "layer_next", AccentHex = "#34D399", Action = new RingAction { Command = "layer_next", KeepWheelOpen = true } }
                    ]
                }
            ]
        },

        // 5. PEN LOCK & ZOOM (6:00) — Zero-Snap-Back PT_TOUCH Lock + Repeatable Zoom
        new RingMainItem
        {
            Id = "scroll_lock",
            Label = "Pen Lock & Zoom",
            SubLabel = "Touch Guard & Zoom",
            IconKey = "lock_open",
            AccentHex = "#F59E0B",
            IsScrollLockSlot = true,
            DirectAction = new RingAction { Kind = RingActionKind.ToggleScrollZoomLock, KeepWheelOpen = true },
            SubItems =
            [
                new RingSubItem { Id = "zm_fit", Label = "Zoom to Fit", IconKey = "zoom_fit", AccentHex = "#F59E0B", Action = new RingAction { Command = "zoom_fit", KeepWheelOpen = true } },
                new RingSubItem { Id = "zm_100", Label = "Zoom 100%", IconKey = "zoom_100", AccentHex = "#F59E0B", Action = new RingAction { Command = "zoom_100", KeepWheelOpen = true } },
                new RingSubItem { Id = "zm_in", Label = "Zoom In", IconKey = "zoom_in", AccentHex = "#F59E0B", Action = new RingAction { Command = "zoom_in", KeepWheelOpen = true } },
                new RingSubItem { Id = "zm_out", Label = "Zoom Out", IconKey = "zoom_out", AccentHex = "#F59E0B", Action = new RingAction { Command = "zoom_out", KeepWheelOpen = true } }
            ]
        },

        // 6. GEMINI AI (7:30) — Silent Auto-Save to Documents\Xournal + Alt+G + Homework Helper Prompt
        new RingMainItem
        {
            Id = "gemini",
            Label = "Gemini AI",
            SubLabel = "Silent Save + Alt+G Helper",
            IconKey = "gemini",
            AccentHex = "#6E9CFF",
            DirectAction = new RingAction
            {
                Kind = RingActionKind.GeminiHomeworkHelper,
                SaveBeforeGemini = true,
                GeminiShortcut = "Alt+G",
                GeminiPrompt = RingAction.DefaultGeminiHomeworkPrompt,
                GeminiAutoSend = false,
                UrlOrApp = "https://gemini.google.com",
                WindowMatch = "Gemini"
            }
        },

        // 7. TEXT (T) (9:00) — Switches to Text + Auto-Opens Windows 11 Floating Compact Touch Keyboard ONCE Cleanly
        new RingMainItem
        {
            Id = "text",
            Label = "Text (T)",
            SubLabel = "Compact Keyboard, LaTeX",
            IconKey = "text",
            AccentHex = "#60A5FA",
            ActiveMatchTool = "text",
            DirectAction = new RingAction { Kind = RingActionKind.TextToolWithOptionalKeyboard, Command = "text", ForceCompactKeyboard = true },
            SubItems =
            [
                new RingSubItem { Id = "txt_kbd_only", Label = "Compact Keyboard", IconKey = "keyboard", AccentHex = "#60A5FA", Action = new RingAction { Kind = RingActionKind.OpenCompactKeyboard } },
                new RingSubItem { Id = "txt_latex", Label = "LaTeX Formula", IconKey = "latex", AccentHex = "#60A5FA", Action = new RingAction { Command = "latex" } },
                new RingSubItem
                {
                    Id = "txt_color_group",
                    Label = "Text Color",
                    IconKey = "text_palette",
                    AccentHex = "#60A5FA",
                    Action = new RingAction { Kind = RingActionKind.TextToolWithOptionalKeyboard, Command = "text", Arg1 = "0x002e99" },
                    SubItems =
                    [
                        new RingSubItem { Id = "txt_black", Label = "Black Text", SwatchHex = "#14181F", Action = new RingAction { Kind = RingActionKind.TextToolWithOptionalKeyboard, Command = "text", Arg1 = "0x000000" } },
                        new RingSubItem { Id = "txt_blue", Label = "Dark Blue Text", SwatchHex = "#002E99", Action = new RingAction { Kind = RingActionKind.TextToolWithOptionalKeyboard, Command = "text", Arg1 = "0x002e99" } },
                        new RingSubItem { Id = "txt_red", Label = "Red Text", SwatchHex = "#ED5353", Action = new RingAction { Kind = RingActionKind.TextToolWithOptionalKeyboard, Command = "text", Arg1 = "0xed5353" } },
                        new RingSubItem { Id = "txt_green", Label = "Green Text", SwatchHex = "#3A9104", Action = new RingAction { Kind = RingActionKind.TextToolWithOptionalKeyboard, Command = "text", Arg1 = "0x3a9104" } },
                        new RingSubItem { Id = "txt_purple", Label = "Purple Text", SwatchHex = "#8B5CF6", Action = new RingAction { Kind = RingActionKind.TextToolWithOptionalKeyboard, Command = "text", Arg1 = "0x8b5cf6" } }
                    ]
                }
            ]
        },

        // 8. UNDO & EDIT (10:30) — Undo (Stay Open), Redo (Stay Open), Cut, Copy, Paste, Delete, Clipboard History
        new RingMainItem
        {
            Id = "undo",
            Label = "Undo & Edit",
            SubLabel = "Redo, Cut, Copy, Paste",
            IconKey = "undo",
            AccentHex = "#FB923C",
            DirectAction = new RingAction { Command = "undo", KeepWheelOpen = true },
            SubItems =
            [
                new RingSubItem { Id = "ed_redo", Label = "Redo", IconKey = "redo", AccentHex = "#FB923C", Action = new RingAction { Command = "redo", KeepWheelOpen = true } },
                new RingSubItem { Id = "ed_cut", Label = "Cut Selection", IconKey = "cut", AccentHex = "#FB923C", Action = new RingAction { Command = "cut" } },
                new RingSubItem { Id = "ed_copy", Label = "Copy Selection", IconKey = "copy", AccentHex = "#FB923C", Action = new RingAction { Command = "copy" } },
                new RingSubItem { Id = "ed_paste", Label = "Paste", IconKey = "paste", AccentHex = "#FB923C", Action = new RingAction { Command = "paste" } },
                new RingSubItem { Id = "ed_del", Label = "Delete Selection", IconKey = "delete_sel", AccentHex = "#F87171", Action = new RingAction { Command = "delete_selection", KeepWheelOpen = true } },
                new RingSubItem { Id = "ed_clip", Label = "Clipboard (Win+V)", IconKey = "clipboard", AccentHex = "#2DD4BF", Action = new RingAction { Kind = RingActionKind.OpenClipboardHistory } }
            ]
        }
    ];
}
