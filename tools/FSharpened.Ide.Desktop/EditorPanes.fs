/// The editor area: the editor with its minimap, and a second editor beside or below it (split). The split editor shows a
/// file that is open in a tab and edits the very same document, so a change in one is seen in the other and Undo works in
/// both. It colours the text, follows the editor preferences and has its own find panel; the language-server features
/// (hover, completion, quick fixes...) stay with the main editor.
namespace FSharpened.Ide.Desktop

open System
open System.IO
open Avalonia
open Avalonia.Automation
open Avalonia.Controls
open Avalonia.Input
open Avalonia.Layout
open Avalonia.Media
open AvaloniaEdit
open AvaloniaEdit.Document
open AvaloniaEdit.Search
open AvaloniaEdit.TextMate
open FSharpened.Ide
open FSharpened.Ide.Host

/// Where the split editor sits.
type SplitSide =
    | SplitRight
    | SplitBelow

type EditorPanes(ui: Ui, appearance: Appearance) =
    let primary = ui.Editor

    let secondary =
        TextEditor(
            FontFamily = primary.FontFamily,
            FontSize = primary.FontSize,
            ShowLineNumbers = primary.ShowLineNumbers,
            WordWrap = primary.WordWrap,
            HorizontalScrollBarVisibility = Primitives.ScrollBarVisibility.Auto,
            Padding = primary.Padding
        )

    let textMate =
        secondary.InstallTextMate(ui.PackRegistry :> TextMateSharp.Registry.IRegistryOptions)

    let primaryMinimap = MinimapView(primary)
    let secondaryMinimap = MinimapView(secondary)

    let title =
        TextBlock(VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis)

    let closeButton =
        Button(
            Content = "✕",
            Padding = Thickness(6.0, 2.0),
            Background = Brushes.Transparent,
            BorderThickness = Thickness 0.0,
            VerticalAlignment = VerticalAlignment.Center
        )

    let header = DockPanel(LastChildFill = true)
    let area = Grid()
    let splitter = GridSplitter(Background = Brushes.Transparent)
    let secondaryPane = DockPanel()
    let mutable primaryHost: Control = null
    let mutable shown: OpenDoc option = None
    let mutable side = SplitRight

    let follow (changed: unit -> unit) = ui.OnPrefsApplied.Add changed

    // ---- colours and preferences ---------------------------------------------------------------------------

    /// A brush with some transparency, so the minimap's ink and slider show the text and the editor behind them.
    let withAlpha (b: IBrush) (a: float) : IBrush =
        match b with
        | :? ISolidColorBrush as s -> SolidColorBrush(s.Color, a) :> IBrush
        | _ -> b

    let restyle () =
        let r = ui.Roles
        secondary.Background <- r.EditorBg
        secondary.Foreground <- r.Fg
        secondary.LineNumbersForeground <- r.Muted
        secondary.TextArea.SelectionBrush <- r.Selection
        header.Background <- r.Card
        title.Foreground <- r.Muted
        closeButton.Foreground <- r.Muted
        let ink = withAlpha r.Fg 0.55
        let slider = withAlpha r.Accent 0.22

        for m in [ primaryMinimap; secondaryMinimap ] do
            m.SetColors(ink, slider, r.EditorBg)

        try
            textMate.SetTheme(ui.RegistryOptions.LoadTheme(ui.TextMateTheme ui.Theme))
        with _ ->
            ()

    let applyPrefs () =
        let e = ui.Prefs.Editor
        secondary.FontSize <- float e.FontSize
        secondary.ShowLineNumbers <- e.LineNumbers
        secondary.WordWrap <- e.WordWrap
        secondary.Options.ShowSpaces <- e.RenderWhitespace
        secondary.Options.ShowTabs <- e.RenderWhitespace
        secondary.Options.IndentationSize <- e.TabSize
        secondary.Options.ConvertTabsToSpaces <- e.InsertSpaces
        primaryMinimap.IsVisible <- ui.Prefs.Minimap
        secondaryMinimap.IsVisible <- ui.Prefs.Minimap

    // ---- the split --------------------------------------------------------------------------------------

    let lay () =
        area.ColumnDefinitions.Clear()
        area.RowDefinitions.Clear()
        area.Children.Clear()

        if shown.IsNone then
            Grid.SetRow(primaryHost, 0)
            Grid.SetColumn(primaryHost, 0)
            area.Children.Add primaryHost
        else
            match side with
            | SplitRight ->
                area.ColumnDefinitions.Add(ColumnDefinition(Width = GridLength.Star))
                area.ColumnDefinitions.Add(ColumnDefinition(Width = GridLength 4.0))
                area.ColumnDefinitions.Add(ColumnDefinition(Width = GridLength.Star))
                splitter.ResizeDirection <- GridResizeDirection.Columns
                splitter.Width <- 4.0
                splitter.Height <- Double.NaN
                splitter.HorizontalAlignment <- HorizontalAlignment.Stretch
                splitter.VerticalAlignment <- VerticalAlignment.Stretch
                Grid.SetColumn(primaryHost, 0)
                Grid.SetColumn(splitter, 1)
                Grid.SetColumn(secondaryPane, 2)
                Grid.SetRow(primaryHost, 0)
                Grid.SetRow(splitter, 0)
                Grid.SetRow(secondaryPane, 0)
            | SplitBelow ->
                area.RowDefinitions.Add(RowDefinition(Height = GridLength.Star))
                area.RowDefinitions.Add(RowDefinition(Height = GridLength 4.0))
                area.RowDefinitions.Add(RowDefinition(Height = GridLength.Star))
                splitter.ResizeDirection <- GridResizeDirection.Rows
                splitter.Height <- 4.0
                splitter.Width <- Double.NaN
                splitter.HorizontalAlignment <- HorizontalAlignment.Stretch
                splitter.VerticalAlignment <- VerticalAlignment.Stretch
                Grid.SetRow(primaryHost, 0)
                Grid.SetRow(splitter, 1)
                Grid.SetRow(secondaryPane, 2)
                Grid.SetColumn(primaryHost, 0)
                Grid.SetColumn(splitter, 0)
                Grid.SetColumn(secondaryPane, 0)

            area.Children.Add primaryHost
            area.Children.Add splitter
            area.Children.Add secondaryPane

    let close () =
        if shown.IsSome then
            let hadFocus = secondary.TextArea.IsFocused || secondary.IsKeyboardFocusWithin
            shown <- None
            secondary.Document <- TextDocument("")
            lay ()

            if hadFocus then
                primary.Focus() |> ignore

    let show (d: OpenDoc) (where: SplitSide) =
        side <- where
        shown <- Some d
        secondary.Document <- d.Doc
        secondary.TextArea.Caret.Line <- max 1 d.Line
        secondary.TextArea.Caret.Column <- max 1 d.Column

        try
            textMate.SetGrammar(appearance.ScopeFor d)
        with _ ->
            ()

        title.Text <- d.Rel

        Access.describe
            ("Split editor: " + Path.GetFileName d.Rel)
            "The same file in a second editor. Changes show in both. Close it with the button above it."
            secondary
        |> ignore

        applyPrefs ()
        restyle ()
        lay ()
        secondary.ScrollToLine(max 1 d.Line)
        secondary.Focus() |> ignore

    do
        // the split editor's own find panel and landmark-free accessible names
        SearchPanel.Install secondary |> ignore

        Access.describe "Minimap" "An overview of the whole file. Click or drag to scroll the editor." primaryMinimap
        |> ignore

        Access.describe
            "Minimap of the split editor"
            "An overview of the whole file in the split editor. Click or drag to scroll it."
            secondaryMinimap
        |> ignore

        Access.describe "Close split editor" "Closes the second editor; the file stays open in its tab." closeButton
        |> ignore

        Access.describe "Split editor file" "" title |> ignore

        Access.describe
            "Resize split editor"
            "Drag, or press the arrow keys, to change how the two editors share the space."
            splitter
        |> ignore

        closeButton.Click.Add(fun _ -> close ())
        DockPanel.SetDock(closeButton, Dock.Right)
        header.Children.Add closeButton
        header.Children.Add title
        header.Margin <- Thickness 0.0

        DockPanel.SetDock(header, Dock.Top)
        DockPanel.SetDock(secondaryMinimap, Dock.Right)
        secondaryPane.Children.Add header
        secondaryPane.Children.Add secondaryMinimap
        secondaryPane.Children.Add secondary

        ui.Hooks.Add(fun _ -> restyle ())
        follow applyPrefs

        // a file closed in its tab leaves the split editor too
        ui.OnDocClosed.Add(fun d ->
            match shown with
            | Some s when Object.ReferenceEquals(s, d) -> close ()
            | _ -> ())

        // Save and the like act on the file of the editor that has the keyboard
        ui.SetFocusedDoc(fun () ->
            if shown.IsSome && secondary.IsKeyboardFocusWithin then
                shown
            else
                None)

    /// Puts the editor's host (the editor with its overlays) in the area and gives back the area to put in the window.
    member _.Build(host: Control) : Control =
        primaryHost <- host
        let wrapped = DockPanel()
        DockPanel.SetDock(primaryMinimap, Dock.Right)
        wrapped.Children.Add primaryMinimap
        wrapped.Children.Add host
        primaryHost <- wrapped
        restyle ()
        applyPrefs ()
        lay ()
        area :> Control

    /// Shows the active file in a second editor, to the right of the first or below it.
    member _.SplitActive(where: SplitSide) =
        match ui.Active with
        | Some d -> show d where
        | None -> ui.Say "Open a file first"

    member _.CloseSplit() = close ()

    /// The file shown in the split editor, if there is one.
    member _.Shown = shown

    member _.Side = side
    member _.Secondary = secondary
    member _.PrimaryMinimap = primaryMinimap
    member _.SecondaryMinimap = secondaryMinimap
    member _.SecondaryPane = secondaryPane
    member _.SecondaryFocused = secondary.IsKeyboardFocusWithin

    member _.MinimapShown = ui.Prefs.Minimap

    /// Shows or hides the minimaps and remembers it.
    member _.SetMinimap(on: bool) =
        ui.Prefs <- { ui.Prefs with Minimap = on }
        applyPrefs ()
        appearance.SavePrefs()

    member this.ToggleMinimap() = this.SetMinimap(not ui.Prefs.Minimap)
