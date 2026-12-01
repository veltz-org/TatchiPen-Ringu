namespace TatchiPenRingu.Models;

public sealed record IconDefinition(string Key, string DisplayName, string PathData);

public sealed record XournalActionPreset(string DisplayName, string Command, string Arg1, string SuggestedIconKey, bool DefaultKeepOpen = false);

public static class IconLibrary
{
    public static readonly IReadOnlyList<IconDefinition> All =
    [
        new("pen", "Pen", "M17 3a2.85 2.85 0 1 1 4 4L7.5 20.5 2 22l1.5-5.5Z"),
        new("highlighter", "Highlighter", "m9 11-6 6v3h9l3-3 M22 12l-4.6 4.6a2 2 0 0 1-2.8 0l-5.2-5.2a2 2 0 0 1 0-2.8L14 4"),
        new("eraser", "Eraser", "m7 21-4.3-4.3c-1-1-1-2.5 0-3.4l9.6-9.6c1-1 2.5-1 3.4 0l5.6 5.6c1 1 1 2.5 0 3.4L13 21 M22 21H7 M5 11l9 9"),
        new("ruler", "Ruler", "M21.3 15.3a2.4 2.4 0 0 1 0 3.4l-2.6 2.6a2.4 2.4 0 0 1-3.4 0L2.7 8.7a2.4 2.4 0 0 1 0-3.4l2.6-2.6a2.4 2.4 0 0 1 3.4 0Z M14.5 12.5l2-2 M11.5 9.5l2-2 M8.5 6.5l2-2 M17.5 15.5l2-2"),
        new("select", "Box Select", "M5 3a2 2 0 0 0-2 2 M19 3a2 2 0 0 1 2 2 M21 19a2 2 0 0 1-2 2 M5 21a2 2 0 0 1-2-2 M9 3h1 M9 21h1 M14 3h1 M14 21h1 M3 9v1 M21 9v1 M3 14v1 M21 14v1"),
        new("lasso", "Lasso", "M7 22a5 5 0 0 1-2-4 M3.3 14A6.8 6.8 0 0 1 2 10c0-4.4 4.5-8 10-8s10 3.6 10 8-4.5 8-10 8a12 12 0 0 1-5-1 M5 18a2 2 0 1 0 0-4 2 2 0 0 0 0 4Z"),
        new("page", "Page Plus", "M15 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7Z M14 2v4a2 2 0 0 0 2 2h4 M12 18v-6 M9 15h6"),
        new("prev_page", "Previous Page", "M15 18l-6-6 6-6"),
        new("next_page", "Next Page", "M9 18l6-6-6-6"),
        new("lock_open", "Unlock", "M7 11V7a5 5 0 0 1 9.9-1 M5 11h14a2 2 0 0 1 2 2v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-7a2 2 0 0 1 2-2Z"),
        new("lock_closed", "Lock", "M7 11V7a5 5 0 0 1 10 0v4 M5 11h14a2 2 0 0 1 2 2v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-7a2 2 0 0 1 2-2Z"),
        new("keyboard", "Keyboard", "M2 6a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2Z M6 8h.01 M10 8h.01 M14 8h.01 M18 8h.01 M6 12h.01 M10 12h.01 M14 12h.01 M18 12h.01 M7 16h10"),
        new("clipboard", "Clipboard", "M9 2h6a1 1 0 0 1 1 1v2a1 1 0 0 1-1 1H9a1 1 0 0 1-1-1V3a1 1 0 0 1 1-1Z M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2 M9 12h6 M9 16h4"),
        new("gemini", "Gemini AI", "M12 2C12.7 7.3 16.7 11.3 22 12C16.7 12.7 12.7 16.7 12 22C11.3 16.7 7.3 12.7 2 12C7.3 11.3 11.3 7.3 12 2Z"),
        new("text", "Text (T)", "M4 7V4h16v3 M9 20h6 M12 4v16"),
        new("latex", "LaTeX Formula", "M4 6h14l-7 6 7 6H4"),
        new("undo", "Undo", "M3 7v6h6 M21 17a9 9 0 0 0-9-9 9 9 0 0 0-6 2.3L3 13"),
        new("redo", "Redo", "M21 7v6h-6 M3 17a9 9 0 0 1 9-9 9 9 0 0 1 6 2.3L21 13"),
        new("line", "Line", "M4 20 20 4"),
        new("dashed", "Dashed Line", "M3 12h4 M10 12h4 M17 12h4"),
        new("dotted_line", "Dotted Line", "M4 12h.01 M9 12h.01 M14 12h.01 M19 12h.01"),
        new("fill", "Shape Fill", "M12 3l8 8-7 7-8-8 7-7Z M20 15c0 2-1.5 3.5-1.5 4.5a1.5 1.5 0 0 0 3 0c0-1-1.5-2.5-1.5-4.5Z"),
        new("setsquare", "Setsquare", "M3 20h18L3 4v16Z M7 16v-4l4 4H7Z"),
        new("compass", "Compass", "M12 3a2 2 0 1 0 0 4 2 2 0 0 0 0-4Z M10.5 7 5 21 M13.5 7 19 21 M7 15h10"),
        new("rect", "Rectangle", "M4 6a2 2 0 0 1 2-2h12a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2Z"),
        new("ellipse", "Circle", "M12 4a8 8 0 1 0 0 16 8 8 0 1 0 0-16Z"),
        new("arrow", "Arrow", "M5 19 19 5 M10 5h9v9"),
        new("double_arrow", "Double Arrow", "M5 19 19 5 M12 5h7v7 M5 12v7h7"),
        new("spline", "Curve / Spline", "M4 19C6 8 18 16 20 5"),
        new("coords", "Axes", "M5 3v18 M3 19h18 M3 6l2-3 2 3 M18 17l3 2-3 2"),
        new("sparkle", "Auto Shape", "M12 3l1.9 5.8L20 11l-6.1 2.2L12 19l-1.9-5.8L4 11l6.1-2.2Z"),
        new("snap_grid", "Grid Snap", "M4 8h16 M4 16h16 M8 4v16 M16 4v16"),
        new("snap_angle", "Angle Snap", "M5 19h14 M5 19L15 7 M11 19a6 6 0 0 0-2-4.5"),
        new("hand", "Hand Pan", "M18 11V6a2 2 0 0 0-4 0v4 M14 10V4a2 2 0 0 0-4 0v6 M10 10.5V6a2 2 0 0 0-4 0v8 M6 14a6 6 0 0 0 12 0v-3"),
        new("space", "Vertical Space", "M12 3v18 M8 7l4-4 4 4 M8 17l4 4 4-4 M4 12h16"),
        new("sidebar", "Sidebar", "M3 5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2Z M9 3v18"),
        new("fullscreen", "Fullscreen", "M8 3H5a2 2 0 0 0-2 2v3 M21 8V5a2 2 0 0 0-2-2h-3 M3 16v3a2 2 0 0 0 2 2h3 M16 21h3a2 2 0 0 0 2-2v-3"),
        new("save", "Save", "M19 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11l5 5v11a2 2 0 0 1-2 2Z M17 21v-8H7v8 M7 3v5h8"),
        new("layers", "Layers", "M12 2L2 7l10 5 10-5-10-5Z M2 12l10 5 10-5 M2 17l10 5 10-5"),
        new("grid", "Grid Paper", "M3 3h18v18H3Z M9 3v18 M15 3v18 M3 9h18 M3 15h18"),
        new("lined", "Lined Paper", "M4 6h16 M4 10h16 M4 14h16 M4 18h16"),
        new("dotted", "Dotted Paper", "M6 6h.01 M12 6h.01 M18 6h.01 M6 12h.01 M12 12h.01 M18 12h.01 M6 18h.01 M12 18h.01 M18 18h.01"),
        new("blank", "Blank Paper", "M6 3h9l5 5v13a1 1 0 0 1-1 1H6a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1Z"),
        new("duplicate", "Duplicate", "M8 8h12v12H8Z M4 16H3a1 1 0 0 1-1-1V3a1 1 0 0 1 1-1h12a1 1 0 0 1 1 1v1"),
        new("arrow_up", "Move Up", "M12 19V5 M5 12l7-7 7 7"),
        new("arrow_down", "Move Down", "M12 5v14 M5 12l7 7 7-7"),
        new("trash", "Delete", "M3 6h18 M8 6V4h8v2 M6 6l1 14h10l1-14"),
        new("cut", "Cut", "M6 6a3 3 0 1 0 0 6 3 3 0 0 0 0-6Z M6 12a3 3 0 1 0 0 6 3 3 0 0 0 0-6Z M20 4L8.5 15.5 M14.5 14.5L20 20 M8.5 8.5L12 12"),
        new("copy", "Copy", "M9 9h11v11H9Z M5 15H4a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1h10a1 1 0 0 1 1 1v1"),
        new("paste", "Paste", "M8 4H6a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V6a2 2 0 0 0-2-2h-2 M9 2h6v4H9Z"),
        new("select_all", "Select All", "M4 4h4v4H4Z M16 4h4v4h-4Z M4 16h4v4H4Z M16 16h4v4h-4Z M10 6h4 M10 18h4 M6 10v4 M18 10v4"),
        new("zoom_fit", "Zoom Fit", "M4 9V4h5 M20 9V4h-5 M4 15v5h5 M20 15v5h-5"),
        new("zoom_in", "Zoom In", "M11 4a7 7 0 1 0 0 14 7 7 0 1 0 0-14Z M20 20l-4-4 M11 8v6 M8 11h6"),
        new("zoom_out", "Zoom Out", "M11 4a7 7 0 1 0 0 14 7 7 0 1 0 0-14Z M20 20l-4-4 M8 11h6"),
        new("object", "Select Object", "M5 4l7 16 2.5-6.5L21 11Z"),
        new("globe", "Web / App", "M12 2a10 10 0 1 0 0 20 10 10 0 1 0 0-20Z M2 12h20 M12 2a15 15 0 0 1 0 20 M12 2a15 15 0 0 0 0 20"),
        new("bolt", "Shortcut / Quick Action", "M13 2 3 14h9l-1 8 10-12h-9l1-8Z"),
        new("star", "Star", "M12 2l3.1 6.3 6.9 1-5 4.9 1.2 6.8L12 17.8 5.8 21 7 14.2 2 9.3l6.9-1Z"),
        new("palette", "Colors / Palette", "M12 2a10 10 0 0 0 0 20h1.5a2.5 2.5 0 0 0 0-5H12a2 2 0 0 1 0-4h4.5A5.5 5.5 0 0 0 12 2Z M7.5 10.5h.01 M10.5 6.5h.01 M15.5 7.5h.01")
    ];

    private static readonly Dictionary<string, string> Map = All.ToDictionary(i => i.Key, i => i.PathData, StringComparer.OrdinalIgnoreCase);

    public static bool TryGetPath(string key, out string path) => Map.TryGetValue(key, out path!);
    public static string GetPath(string key) => Map.TryGetValue(key, out var p) ? p : Map["pen"];
}

public static class XournalActionCatalog
{
    public static readonly IReadOnlyList<XournalActionPreset> All =
    [
        new("Pen (Freehand)", "pen", "", "pen"),
        new("Pen Color: Black", "pen_color", "0x000000", "pen"),
        new("Pen Color: Blue", "pen_color", "0x3333cc", "pen"),
        new("Pen Color: Red", "pen_color", "0xff0000", "pen"),
        new("Pen Color: Green", "pen_color", "0x008000", "pen"),
        new("Pen Color: Orange", "pen_color", "0xff8000", "pen"),
        new("Pen Color: Light Blue", "pen_color", "0x00c0ff", "pen"),
        new("Pen Color: Magenta", "pen_color", "0xff00ff", "pen"),
        new("Pen Size: Very Fine", "pen_size", "very_fine", "pen"),
        new("Pen Size: Fine", "pen_size", "fine", "pen"),
        new("Pen Size: Medium", "pen_size", "medium", "pen"),
        new("Pen Size: Thick", "pen_size", "thick", "pen"),
        new("Pen Size: Very Thick", "pen_size", "very_thick", "pen"),
        new("Pen Line: Solid", "pen_line_style", "plain", "line"),
        new("Pen Line: Dashed", "pen_line_style", "dash", "dashed"),
        new("Pen Line: Dotted", "pen_line_style", "dot", "dotted_line"),
        new("Toggle Pen Shape Fill", "toggle_pen_fill", "", "fill"),
        new("Highlighter (Yellow)", "highlighter", "0xffff00", "highlighter"),
        new("Highlighter (Green)", "highlighter", "0x00ff00", "highlighter"),
        new("Highlighter (Pink)", "highlighter", "0xff80c0", "highlighter"),
        new("Eraser", "eraser", "", "eraser"),
        new("Eraser Mode: Delete Stroke", "eraser_mode", "delete_stroke", "eraser"),
        new("Eraser Mode: Standard", "eraser_mode", "standard", "eraser"),
        new("Eraser Mode: Whiteout", "eraser_mode", "whiteout", "eraser"),
        new("Eraser Size: Fine", "eraser_size", "fine", "eraser"),
        new("Eraser Size: Medium", "eraser_size", "medium", "eraser"),
        new("Eraser Size: Thick", "eraser_size", "thick", "eraser"),
        new("Straight Line / Ruler", "draw_line", "", "line"),
        new("Setsquare Ruler", "setsquare", "", "setsquare"),
        new("Compass", "compass", "", "compass"),
        new("Rectangle", "draw_rect", "", "rect"),
        new("Circle / Ellipse", "draw_ellipse", "", "ellipse"),
        new("Arrow", "draw_arrow", "", "arrow"),
        new("Double Arrow", "draw_double_arrow", "", "double_arrow"),
        new("Curve / Spline", "draw_spline", "", "spline"),
        new("Coordinate Axes", "draw_coords", "", "coords"),
        new("Shape Recognizer", "draw_shape_rec", "", "sparkle"),
        new("Toggle Grid Snapping", "toggle_grid_snap", "", "snap_grid", DefaultKeepOpen: true),
        new("Toggle Rotation Snapping", "toggle_rot_snap", "", "snap_angle", DefaultKeepOpen: true),
        new("Box Select", "select_rect", "", "select"),
        new("Lasso Select", "select_lasso", "", "lasso"),
        new("Select Object", "select_object", "", "object"),
        new("Select All", "select_all", "", "select_all"),
        new("Vertical Space", "vertical_space", "", "space"),
        new("Hand Pan", "hand", "", "hand"),
        new("Text Tool (T)", "text", "", "text"),
        new("Insert LaTeX Equation", "latex", "", "latex"),
        new("Undo", "undo", "", "undo", DefaultKeepOpen: true),
        new("Redo", "redo", "", "redo", DefaultKeepOpen: true),
        new("Cut Selection", "cut", "", "cut"),
        new("Copy", "copy", "", "copy"),
        new("Paste", "paste", "", "paste"),
        new("Delete Selection", "delete_selection", "", "trash", DefaultKeepOpen: true),
        new("Save Document (Ctrl+S)", "save", "", "save"),
        new("Export as PDF", "export_pdf", "", "save"),
        new("Toggle Fullscreen", "toggle_fullscreen", "", "fullscreen"),
        new("Previous Page", "page_prev", "", "prev_page", DefaultKeepOpen: true),
        new("Next Page", "page_next", "", "next_page", DefaultKeepOpen: true),
        new("New Page After", "page_new_after", "", "page", DefaultKeepOpen: true),
        new("New Page Before", "page_new_before", "", "page", DefaultKeepOpen: true),
        new("Paper: Blank (Plain)", "page_bg", "plain", "blank"),
        new("Paper: Lined", "page_bg", "lined", "lined"),
        new("Paper: Ruled", "page_bg", "ruled", "lined"),
        new("Paper: Grid / Graph", "page_bg", "graph", "grid"),
        new("Paper: Dotted", "page_bg", "dotted", "dotted"),
        new("Paper: Isometric Dotted", "page_bg", "isodotted", "dotted"),
        new("Toggle Page Sidebar", "toggle_sidebar", "", "sidebar"),
        new("Duplicate Page", "page_duplicate", "", "duplicate", DefaultKeepOpen: true),
        new("Move Page Up", "page_move_up", "", "arrow_up", DefaultKeepOpen: true),
        new("Move Page Down", "page_move_down", "", "arrow_down", DefaultKeepOpen: true),
        new("Delete Page", "page_delete", "", "trash"),
        new("New Layer Above", "layer_new", "", "layers"),
        new("Next Layer", "layer_next", "", "arrow_up", DefaultKeepOpen: true),
        new("Previous Layer", "layer_prev", "", "arrow_down", DefaultKeepOpen: true),
        new("Zoom to Fit", "zoom_fit", "", "zoom_fit", DefaultKeepOpen: true),
        new("Zoom 100%", "zoom_100", "", "zoom_fit", DefaultKeepOpen: true),
        new("Zoom In", "zoom_in", "", "zoom_in", DefaultKeepOpen: true),
        new("Zoom Out", "zoom_out", "", "zoom_out", DefaultKeepOpen: true)
    ];
}

public static class DefaultRingLayout
{
    public static List<RingMainItem> CreateDefaultItems() =>
    [
        new RingMainItem
        {
            Id = "pen",
            Label = "Pen",
            SubLabel = "Colors, Size, Style",
            IconKey = "pen",
            AccentHex = "#2574F5",
            ActiveMatchTool = "pen",
            DirectAction = new RingAction { Command = "pen" },
            SubItems =
            [
                new RingSubItem
                {
                    Id = "pen_colors_group",
                    Label = "Pen Colors",
                    IconKey = "palette",
                    AccentHex = "#2574F5",
                    Action = new RingAction { Command = "pen" },
                    SubItems =
                    [
                        new RingSubItem { Id = "pen_black", Label = "Black Pen", SwatchHex = "#1A1D24", ActiveMatchTool = "pen", ActiveMatchColor = 0x000000, Action = new RingAction { Command = "pen_color", Arg1 = "0x000000" } },
                        new RingSubItem { Id = "pen_blue", Label = "Blue Pen", SwatchHex = "#3333CC", ActiveMatchTool = "pen", ActiveMatchColor = 0x3333cc, Action = new RingAction { Command = "pen_color", Arg1 = "0x3333cc" } },
                        new RingSubItem { Id = "pen_red", Label = "Red Pen", SwatchHex = "#FF2D2D", ActiveMatchTool = "pen", ActiveMatchColor = 0xff0000, Action = new RingAction { Command = "pen_color", Arg1 = "0xff0000" } },
                        new RingSubItem { Id = "pen_green", Label = "Green Pen", SwatchHex = "#009933", ActiveMatchTool = "pen", ActiveMatchColor = 0x008000, Action = new RingAction { Command = "pen_color", Arg1 = "0x008000" } },
                        new RingSubItem { Id = "pen_orange", Label = "Orange Pen", SwatchHex = "#FF8000", ActiveMatchTool = "pen", ActiveMatchColor = 0xff8000, Action = new RingAction { Command = "pen_color", Arg1 = "0xff8000" } },
                        new RingSubItem { Id = "pen_lightblue", Label = "Light Blue Pen", SwatchHex = "#00C0FF", ActiveMatchTool = "pen", ActiveMatchColor = 0x00c0ff, Action = new RingAction { Command = "pen_color", Arg1 = "0x00c0ff" } },
                        new RingSubItem { Id = "pen_magenta", Label = "Magenta Pen", SwatchHex = "#E030E0", ActiveMatchTool = "pen", ActiveMatchColor = 0xff00ff, Action = new RingAction { Command = "pen_color", Arg1 = "0xff00ff" } }
                    ]
                },
                new RingSubItem
                {
                    Id = "pen_size_group",
                    Label = "Pen Size",
                    SizeDotDiameter = 11,
                    AccentHex = "#2574F5",
                    Action = new RingAction { Command = "pen_size", Arg1 = "medium" },
                    SubItems =
                    [
                        new RingSubItem { Id = "pen_fine", Label = "Fine Pen", SizeDotDiameter = 6, ActiveMatchSize = "thin", Action = new RingAction { Command = "pen_size", Arg1 = "fine" } },
                        new RingSubItem { Id = "pen_medium", Label = "Medium Pen", SizeDotDiameter = 11, ActiveMatchSize = "medium", Action = new RingAction { Command = "pen_size", Arg1 = "medium" } },
                        new RingSubItem { Id = "pen_thick", Label = "Thick Pen", SizeDotDiameter = 17, ActiveMatchSize = "thick", Action = new RingAction { Command = "pen_size", Arg1 = "thick" } }
                    ]
                },
                new RingSubItem
                {
                    Id = "pen_style_group",
                    Label = "Line Style",
                    IconKey = "dashed",
                    AccentHex = "#2574F5",
                    Action = new RingAction { Command = "pen_line_style", Arg1 = "plain" },
                    SubItems =
                    [
                        new RingSubItem { Id = "pen_solid", Label = "Solid Line", IconKey = "line", Action = new RingAction { Command = "pen_line_style", Arg1 = "plain" } },
                        new RingSubItem { Id = "pen_dashed", Label = "Dashed Line", IconKey = "dashed", Action = new RingAction { Command = "pen_line_style", Arg1 = "dash" } },
                        new RingSubItem { Id = "pen_dotted", Label = "Dotted Line", IconKey = "dotted_line", Action = new RingAction { Command = "pen_line_style", Arg1 = "dot" } },
                        new RingSubItem { Id = "pen_fill", Label = "Toggle Fill", IconKey = "fill", Action = new RingAction { Command = "toggle_pen_fill" } }
                    ]
                },
                new RingSubItem
                {
                    Id = "hl_group",
                    Label = "Highlighter",
                    IconKey = "highlighter",
                    AccentHex = "#FFE600",
                    ActiveMatchTool = "highlighter",
                    Action = new RingAction { Command = "highlighter", Arg1 = "0xffff00" },
                    SubItems =
                    [
                        new RingSubItem { Id = "hl_yellow", Label = "Yellow Highlighter", SwatchHex = "#FFE600", ActiveMatchTool = "highlighter", Action = new RingAction { Command = "highlighter", Arg1 = "0xffff00" } },
                        new RingSubItem { Id = "hl_green", Label = "Green Highlighter", SwatchHex = "#22E55B", ActiveMatchTool = "highlighter", Action = new RingAction { Command = "highlighter", Arg1 = "0x00ff00" } },
                        new RingSubItem { Id = "hl_pink", Label = "Pink Highlighter", SwatchHex = "#FF7AC3", ActiveMatchTool = "highlighter", Action = new RingAction { Command = "highlighter", Arg1 = "0xff80c0" } }
                    ]
                },
                new RingSubItem { Id = "pen_freehand", Label = "Freehand Pen", IconKey = "pen", ActiveMatchTool = "pen", Action = new RingAction { Command = "pen" } }
            ]
        },
        new RingMainItem
        {
            Id = "eraser",
            Label = "Eraser",
            SubLabel = "Modes & Sizes",
            IconKey = "eraser",
            AccentHex = "#FF6B8B",
            ActiveMatchTool = "eraser",
            DirectAction = new RingAction { Command = "eraser" },
            SubItems =
            [
                new RingSubItem { Id = "er_stroke", Label = "Delete Stroke", BadgeText = "STR", AccentHex = "#FF6B8B", ActiveMatchEraserType = "deleteStroke", Action = new RingAction { Command = "eraser_mode", Arg1 = "delete_stroke" } },
                new RingSubItem { Id = "er_standard", Label = "Standard Eraser", BadgeText = "STD", AccentHex = "#FF6B8B", ActiveMatchEraserType = "default", Action = new RingAction { Command = "eraser_mode", Arg1 = "standard" } },
                new RingSubItem { Id = "er_whiteout", Label = "Whiteout Eraser", BadgeText = "WHT", AccentHex = "#FF6B8B", ActiveMatchEraserType = "whiteout", Action = new RingAction { Command = "eraser_mode", Arg1 = "whiteout" } },
                new RingSubItem
                {
                    Id = "er_size_group",
                    Label = "Eraser Size",
                    SizeDotDiameter = 12,
                    AccentHex = "#FF6B8B",
                    Action = new RingAction { Command = "eraser_size", Arg1 = "medium" },
                    SubItems =
                    [
                        new RingSubItem { Id = "er_fine", Label = "Fine Eraser", SizeDotDiameter = 7, Action = new RingAction { Command = "eraser_size", Arg1 = "fine" } },
                        new RingSubItem { Id = "er_med", Label = "Medium Eraser", SizeDotDiameter = 12, Action = new RingAction { Command = "eraser_size", Arg1 = "medium" } },
                        new RingSubItem { Id = "er_thick", Label = "Thick Eraser", SizeDotDiameter = 18, Action = new RingAction { Command = "eraser_size", Arg1 = "thick" } }
                    ]
                }
            ]
        },
        new RingMainItem
        {
            Id = "rulers_shapes",
            Label = "Rulers & Shapes",
            SubLabel = "Rulers, Shapes, Snap",
            IconKey = "ruler",
            AccentHex = "#A78BFA",
            DirectAction = new RingAction { Command = "draw_line" },
            SubItems =
            [
                new RingSubItem { Id = "sh_line", Label = "Straight Line / Ruler", IconKey = "line", AccentHex = "#A78BFA", Action = new RingAction { Command = "draw_line" } },
                new RingSubItem { Id = "sh_setsquare", Label = "Setsquare Ruler", IconKey = "setsquare", AccentHex = "#A78BFA", Action = new RingAction { Command = "setsquare" } },
                new RingSubItem { Id = "sh_compass", Label = "Compass", IconKey = "compass", AccentHex = "#A78BFA", Action = new RingAction { Command = "compass" } },
                new RingSubItem
                {
                    Id = "sh_shapes_group",
                    Label = "Shapes",
                    IconKey = "rect",
                    AccentHex = "#A78BFA",
                    Action = new RingAction { Command = "draw_rect" },
                    SubItems =
                    [
                        new RingSubItem { Id = "sh_rect", Label = "Rectangle", IconKey = "rect", AccentHex = "#A78BFA", Action = new RingAction { Command = "draw_rect" } },
                        new RingSubItem { Id = "sh_ellipse", Label = "Circle / Ellipse", IconKey = "ellipse", AccentHex = "#A78BFA", Action = new RingAction { Command = "draw_ellipse" } },
                        new RingSubItem { Id = "sh_arrow", Label = "Arrow", IconKey = "arrow", AccentHex = "#A78BFA", Action = new RingAction { Command = "draw_arrow" } },
                        new RingSubItem { Id = "sh_darrow", Label = "Double Arrow", IconKey = "double_arrow", AccentHex = "#A78BFA", Action = new RingAction { Command = "draw_double_arrow" } },
                        new RingSubItem { Id = "sh_spline", Label = "Curve / Spline", IconKey = "spline", AccentHex = "#A78BFA", Action = new RingAction { Command = "draw_spline" } },
                        new RingSubItem { Id = "sh_coords", Label = "Coordinate Axes", IconKey = "coords", AccentHex = "#A78BFA", Action = new RingAction { Command = "draw_coords" } },
                        new RingSubItem { Id = "sh_auto", Label = "Shape Recognizer", IconKey = "sparkle", AccentHex = "#A78BFA", Action = new RingAction { Command = "draw_shape_rec" } }
                    ]
                },
                new RingSubItem
                {
                    Id = "sh_snap_group",
                    Label = "Snapping",
                    IconKey = "snap_grid",
                    AccentHex = "#A78BFA",
                    Action = new RingAction { Command = "toggle_grid_snap", KeepWheelOpen = true },
                    SubItems =
                    [
                        new RingSubItem { Id = "snap_grid", Label = "Grid Snap", IconKey = "snap_grid", Action = new RingAction { Command = "toggle_grid_snap", KeepWheelOpen = true } },
                        new RingSubItem { Id = "snap_rot", Label = "Rotation Snap", IconKey = "snap_angle", Action = new RingAction { Command = "toggle_rot_snap", KeepWheelOpen = true } }
                    ]
                }
            ]
        },
        new RingMainItem
        {
            Id = "select",
            Label = "Select",
            SubLabel = "Box, Lasso, Space",
            IconKey = "select",
            AccentHex = "#38BDF8",
            ActiveMatchTool = "selectRect",
            DirectAction = new RingAction { Command = "select_rect" },
            SubItems =
            [
                new RingSubItem { Id = "sel_rect", Label = "Box Select", IconKey = "select", AccentHex = "#38BDF8", ActiveMatchTool = "selectRect", Action = new RingAction { Command = "select_rect" } },
                new RingSubItem { Id = "sel_lasso", Label = "Lasso Select", IconKey = "lasso", AccentHex = "#38BDF8", ActiveMatchTool = "selectRegion", Action = new RingAction { Command = "select_lasso" } },
                new RingSubItem { Id = "sel_obj", Label = "Select Object", IconKey = "object", AccentHex = "#38BDF8", ActiveMatchTool = "selectObject", Action = new RingAction { Command = "select_object" } },
                new RingSubItem { Id = "sel_vspace", Label = "Vertical Space", IconKey = "space", AccentHex = "#38BDF8", ActiveMatchTool = "verticalSpace", Action = new RingAction { Command = "vertical_space" } },
                new RingSubItem { Id = "sel_hand", Label = "Hand Pan", IconKey = "hand", AccentHex = "#38BDF8", ActiveMatchTool = "hand", Action = new RingAction { Command = "hand" } },
                new RingSubItem { Id = "sel_all", Label = "Select All", IconKey = "select_all", AccentHex = "#38BDF8", Action = new RingAction { Command = "select_all" } }
            ]
        },
        new RingMainItem
        {
            Id = "page",
            Label = "Pages & View",
            SubLabel = "Navigate, Paper, Save",
            IconKey = "page",
            AccentHex = "#34D399",
            DirectAction = new RingAction { Command = "page_new_after", KeepWheelOpen = true },
            SubItems =
            [
                new RingSubItem { Id = "pg_prev", Label = "Previous Page", IconKey = "prev_page", AccentHex = "#34D399", Action = new RingAction { Command = "page_prev", KeepWheelOpen = true } },
                new RingSubItem { Id = "pg_next", Label = "Next Page", IconKey = "next_page", AccentHex = "#34D399", Action = new RingAction { Command = "page_next", KeepWheelOpen = true } },
                new RingSubItem { Id = "pg_new", Label = "New Page After", IconKey = "page", AccentHex = "#34D399", Action = new RingAction { Command = "page_new_after", KeepWheelOpen = true } },
                new RingSubItem
                {
                    Id = "pg_style_group",
                    Label = "Paper Style",
                    IconKey = "grid",
                    AccentHex = "#34D399",
                    Action = new RingAction { Command = "page_bg", Arg1 = "graph" },
                    SubItems =
                    [
                        new RingSubItem { Id = "pg_plain", Label = "Blank Paper", IconKey = "blank", AccentHex = "#34D399", ActiveMatchPageBg = "plain", Action = new RingAction { Command = "page_bg", Arg1 = "plain" } },
                        new RingSubItem { Id = "pg_lined", Label = "Lined Paper", IconKey = "lined", AccentHex = "#34D399", ActiveMatchPageBg = "lined", Action = new RingAction { Command = "page_bg", Arg1 = "lined" } },
                        new RingSubItem { Id = "pg_ruled", Label = "Ruled Paper", IconKey = "lined", AccentHex = "#34D399", ActiveMatchPageBg = "ruled", Action = new RingAction { Command = "page_bg", Arg1 = "ruled" } },
                        new RingSubItem { Id = "pg_graph", Label = "Grid / Graph Paper", IconKey = "grid", AccentHex = "#34D399", ActiveMatchPageBg = "graph", Action = new RingAction { Command = "page_bg", Arg1 = "graph" } },
                        new RingSubItem { Id = "pg_dotted", Label = "Dotted Paper", IconKey = "dotted", AccentHex = "#34D399", ActiveMatchPageBg = "dotted", Action = new RingAction { Command = "page_bg", Arg1 = "dotted" } }
                    ]
                },
                new RingSubItem
                {
                    Id = "pg_manage_group",
                    Label = "Manage & View",
                    IconKey = "sidebar",
                    AccentHex = "#34D399",
                    Action = new RingAction { Command = "toggle_sidebar" },
                    SubItems =
                    [
                        new RingSubItem { Id = "pg_sidebar", Label = "Toggle Sidebar", IconKey = "sidebar", AccentHex = "#34D399", Action = new RingAction { Command = "toggle_sidebar" } },
                        new RingSubItem { Id = "pg_fullscreen", Label = "Fullscreen", IconKey = "fullscreen", AccentHex = "#34D399", Action = new RingAction { Command = "toggle_fullscreen" } },
                        new RingSubItem { Id = "pg_save", Label = "Save (Ctrl+S)", IconKey = "save", AccentHex = "#34D399", Action = new RingAction { Command = "save" } },
                        new RingSubItem { Id = "pg_dup", Label = "Duplicate Page", IconKey = "duplicate", AccentHex = "#34D399", Action = new RingAction { Command = "page_duplicate", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pg_up", Label = "Move Page Up", IconKey = "arrow_up", AccentHex = "#34D399", Action = new RingAction { Command = "page_move_up", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pg_down", Label = "Move Page Down", IconKey = "arrow_down", AccentHex = "#34D399", Action = new RingAction { Command = "page_move_down", KeepWheelOpen = true } },
                        new RingSubItem { Id = "pg_del", Label = "Delete Page", IconKey = "trash", AccentHex = "#F87171", Action = new RingAction { Command = "page_delete" } }
                    ]
                }
            ]
        },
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
                new RingSubItem { Id = "zm_100", Label = "Zoom 100%", BadgeText = "100%", AccentHex = "#F59E0B", Action = new RingAction { Command = "zoom_100", KeepWheelOpen = true } },
                new RingSubItem { Id = "zm_in", Label = "Zoom In", IconKey = "zoom_in", AccentHex = "#F59E0B", Action = new RingAction { Command = "zoom_in", KeepWheelOpen = true } },
                new RingSubItem { Id = "zm_out", Label = "Zoom Out", IconKey = "zoom_out", AccentHex = "#F59E0B", Action = new RingAction { Command = "zoom_out", KeepWheelOpen = true } }
            ]
        },
        new RingMainItem
        {
            Id = "gemini",
            Label = "Gemini AI",
            SubLabel = "Save + Ask Helper",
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
        new RingMainItem
        {
            Id = "keyboard",
            Label = "Compact Keyboard",
            SubLabel = "Floating Small Mode",
            IconKey = "keyboard",
            AccentHex = "#00C8A8",
            DirectAction = new RingAction { Kind = RingActionKind.OpenCompactKeyboard }
        },
        new RingMainItem
        {
            Id = "clipboard",
            Label = "Clipboard (Win+V)",
            SubLabel = "Paste History",
            IconKey = "clipboard",
            AccentHex = "#2DD4BF",
            DirectAction = new RingAction { Kind = RingActionKind.OpenClipboardHistory }
        },
        new RingMainItem
        {
            Id = "text",
            Label = "Text (T)",
            SubLabel = "Type, LaTeX, Colors",
            IconKey = "text",
            AccentHex = "#60A5FA",
            ActiveMatchTool = "text",
            DirectAction = new RingAction { Kind = RingActionKind.TextToolWithOptionalKeyboard, Command = "text" },
            SubItems =
            [
                new RingSubItem { Id = "txt_kbd", Label = "Text + Compact Keyboard", IconKey = "keyboard", AccentHex = "#60A5FA", Action = new RingAction { Kind = RingActionKind.TextToolWithOptionalKeyboard, Command = "text", ForceCompactKeyboard = true } },
                new RingSubItem { Id = "txt_only", Label = "Text Tool Only", IconKey = "text", AccentHex = "#60A5FA", Action = new RingAction { Command = "text" } },
                new RingSubItem { Id = "txt_latex", Label = "LaTeX Formula", IconKey = "latex", AccentHex = "#60A5FA", Action = new RingAction { Command = "latex" } },
                new RingSubItem
                {
                    Id = "txt_color_group",
                    Label = "Text Color",
                    IconKey = "palette",
                    AccentHex = "#60A5FA",
                    Action = new RingAction { Kind = RingActionKind.TextToolWithOptionalKeyboard, Command = "text", Arg1 = "0x3333cc" },
                    SubItems =
                    [
                        new RingSubItem { Id = "txt_black", Label = "Black Text", SwatchHex = "#1A1D24", Action = new RingAction { Kind = RingActionKind.TextToolWithOptionalKeyboard, Command = "text", Arg1 = "0x000000" } },
                        new RingSubItem { Id = "txt_blue", Label = "Blue Text", SwatchHex = "#3333CC", Action = new RingAction { Kind = RingActionKind.TextToolWithOptionalKeyboard, Command = "text", Arg1 = "0x3333cc" } },
                        new RingSubItem { Id = "txt_red", Label = "Red Text", SwatchHex = "#FF2D2D", Action = new RingAction { Kind = RingActionKind.TextToolWithOptionalKeyboard, Command = "text", Arg1 = "0xff0000" } }
                    ]
                }
            ]
        },
        new RingMainItem
        {
            Id = "undo",
            Label = "Undo",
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
                new RingSubItem { Id = "ed_del", Label = "Delete Selection", IconKey = "trash", AccentHex = "#F87171", Action = new RingAction { Command = "delete_selection", KeepWheelOpen = true } }
            ]
        }
    ];
}
