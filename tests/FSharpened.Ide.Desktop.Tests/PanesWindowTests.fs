/// The split editor and the minimap in the real window (headless): a second editor on the same document, closing with its
/// file, saving the file the keyboard is in, and the minimap's slider, clicks and switch.
module PanesWindowTests

open System
open System.IO
open Avalonia
open Avalonia.Automation
open Avalonia.Controls
open Avalonia.Input
open Xunit
open FSharpened.Ide.Desktop
open FSharpened.Ide.Host
open HeadlessHarness

let private editorOf (s: Session) =
    find<AvaloniaEdit.TextEditor> s.Window "code-editor"

let private open1 (s: Session) (rel: string) =
    s.Shell.OpenFile(rel, 1, 1)
    pump 50

let private lines (n: int) =
    String.Join("\n", [ for i in 1..n -> sprintf "let value%d = %d // line" i i ])
    + "\n"

// ---- split editors ---------------------------------------------------------------------------------

[<Fact>]
let ``splitting shows the active file in a second editor on the same document`` () =
    withWindow true [ "a.txt", "one\ntwo\n" ] (fun s ->
        s.OpenFolder()
        open1 s "a.txt"
        Assert.True s.Shell.Panes.Shown.IsNone
        s.Shell.Run "split-right"
        pump 50
        Assert.Equal(Some "a.txt", s.Shell.Panes.Shown |> Option.map (fun d -> d.Rel))
        let second = s.Shell.Panes.Secondary
        Assert.Equal("one\ntwo\n", second.Text)

        // a change in one editor is seen in the other, and is one document with one undo history
        second.Document.Insert(0, "X")
        Assert.Equal("Xone\ntwo\n", (editorOf s).Text)
        Assert.Contains("a.txt", (find<TextBlock> s.Window "split-editor-file").Text)
        (editorOf s).Document.UndoStack.Undo()
        Assert.Equal("one\ntwo\n", second.Text)
        s.Shell.Run "close-split"
        Assert.True s.Shell.Panes.Shown.IsNone)

[<Fact>]
let ``the split sits beside the editor or below it`` () =
    withWindow true [ "a.txt", "x\n" ] (fun s ->
        s.OpenFolder()
        open1 s "a.txt"
        s.Shell.Run "split-right"
        pump 50
        let pane = s.Shell.Panes.SecondaryPane
        let main = (editorOf s)
        Assert.True(pane.Bounds.Width > 100.0, "the split editor has room")
        Assert.True(pane.Bounds.Width < s.Window.Bounds.Width)
        let right = pane.TranslatePoint(Avalonia.Point(0.0, 0.0), s.Window)
        let left = main.TranslatePoint(Avalonia.Point(0.0, 0.0), s.Window)
        Assert.True(right.Value.X > left.Value.X + 100.0, "beside")
        Assert.Equal(left.Value.Y, right.Value.Y, 2.0)

        s.Shell.Run "split-down"
        pump 50

        let below =
            s.Shell.Panes.SecondaryPane.TranslatePoint(Avalonia.Point(0.0, 0.0), s.Window)

        Assert.Equal(left.Value.X, below.Value.X, 2.0)
        Assert.True(below.Value.Y > left.Value.Y + 50.0, "below")
        Assert.Equal(SplitBelow, s.Shell.Panes.Side)

        // closing puts the editor back as it was, and splitting again is allowed
        s.Shell.Run "close-split"
        pump 50
        Assert.Null s.Shell.Panes.SecondaryPane.Parent
        s.Shell.Run "split-right"
        Assert.True s.Shell.Panes.Shown.IsSome)

[<Fact>]
let ``splitting with nothing open says so and does nothing`` () =
    withWindow true [ "a.txt", "x\n" ] (fun s ->
        s.OpenFolder()
        s.Shell.Run "split-right"
        Assert.True s.Shell.Panes.Shown.IsNone)

[<Fact>]
let ``closing the file's tab closes the split that shows it`` () =
    withWindow true [ "a.txt", "one\n"; "b.txt", "two\n" ] (fun s ->
        s.OpenFolder()
        open1 s "a.txt"
        s.Shell.Run "split-right"
        open1 s "b.txt"
        // another file in the main editor: the split keeps its own
        Assert.Equal(Some "a.txt", s.Shell.Panes.Shown |> Option.map (fun d -> d.Rel))
        Assert.Equal("two\n", (editorOf s).Text)
        Assert.Equal("one\n", s.Shell.Panes.Secondary.Text)
        // closing a.txt (not the active tab) ends the split
        open1 s "a.txt"
        s.Shell.Run "close-tab"
        pump 50
        Assert.True s.Shell.Panes.Shown.IsNone)

[<Fact>]
let ``Save saves the file of the editor that has the keyboard`` () =
    withWindow true [ "a.txt", "one\n"; "b.txt", "two\n" ] (fun s ->
        s.OpenFolder()
        open1 s "b.txt"
        s.Shell.Run "split-right"
        open1 s "a.txt"
        // b.txt is in the split, a.txt in the main editor; the change is made in the split
        s.Shell.Panes.Secondary.Document.Insert(0, "NEW ")
        s.Shell.Panes.Secondary.TextArea.Focus() |> ignore
        pump 50
        Assert.True(s.Shell.Panes.SecondaryFocused, "the split editor has the keyboard")
        s.Shell.Run "save"
        Assert.Equal("NEW two\n", s.Workspace.Read "b.txt")
        Assert.Equal("one\n", s.Workspace.Read "a.txt"))

[<Fact>]
let ``the split editor and its controls are named`` () =
    withWindow true [ "a.txt", "one\n" ] (fun s ->
        s.OpenFolder()
        open1 s "a.txt"
        s.Shell.Run "split-right"
        pump 50
        let second = s.Shell.Panes.Secondary
        Assert.Equal("Split editor: a.txt", AutomationProperties.GetName second)
        let close = find<Button> s.Window "close-split-editor"
        Assert.Equal("Close split editor", AutomationProperties.GetName close)
        let grip = find<GridSplitter> s.Window "resize-split-editor"
        Assert.False(String.IsNullOrWhiteSpace(AutomationProperties.GetHelpText grip))
        close.RaiseEvent(Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent))
        Assert.True s.Shell.Panes.Shown.IsNone)

[<Fact>]
let ``the split editor follows the editor preferences`` () =
    withWindow true [ "a.txt", "one\n" ] (fun s ->
        s.OpenFolder()
        open1 s "a.txt"
        s.Shell.Run "split-right"
        let before = s.Shell.Panes.Secondary.FontSize
        s.Shell.Run "zoom-in"
        Assert.Equal(before + 1.0, s.Shell.Panes.Secondary.FontSize)
        s.Shell.Run "wrap"
        Assert.True s.Shell.Panes.Secondary.WordWrap
        s.Shell.Run "line-numbers"
        Assert.False s.Shell.Panes.Secondary.ShowLineNumbers)

[<Fact>]
let ``the split editor colours the text and follows the theme`` () =
    withWindow true [ "a.fs", "let x = 1\n" ] (fun s ->
        s.OpenFolder()
        open1 s "a.fs"
        s.Shell.Run "split-right"
        pump 100
        let dark = s.Shell.Panes.Secondary.Background
        s.Shell.SetTheme "light"
        pump 50
        Assert.NotEqual(dark, s.Shell.Panes.Secondary.Background)
        Assert.Equal((editorOf s).Background, s.Shell.Panes.Secondary.Background))

// ---- the minimap -----------------------------------------------------------------------------------

[<Fact>]
let ``the minimap is named, shown by default and switched with a command that is remembered`` () =
    withWindow true [ "a.txt", lines 40 ] (fun s ->
        s.OpenFolder()
        open1 s "a.txt"
        let map = find<MinimapView> s.Window "minimap"
        Assert.Equal("Minimap", AutomationProperties.GetName map)
        Assert.False map.Focusable
        Assert.True map.IsEffectivelyVisible
        Assert.True((s.Workspace.Env.LoadPrefs()).Minimap)

        s.Shell.Run "toggle-minimap"
        Assert.False map.IsVisible
        Assert.False(s.Workspace.Env.LoadPrefs().Minimap)
        s.Shell.Run "toggle-minimap"
        Assert.True map.IsVisible
        Assert.True(s.Workspace.Env.LoadPrefs().Minimap))

[<Fact>]
let ``the minimap draws a row for each line of a short file and the slider covers the part in view`` () =
    withWindow true [ "a.txt", lines 30 ] (fun s ->
        s.OpenFolder()
        open1 s "a.txt"
        pump 100
        let map = find<MinimapView> s.Window "minimap"
        let l = map.CurrentLayout
        Assert.Equal(1.0, l.Ratio)
        Assert.Equal(31, l.Rows) // the empty line after the last newline is a line
        Assert.Equal(0.0, l.SliderTop)
        Assert.True(l.SliderHeight > 0.0))

[<Fact>]
let ``clicking the minimap scrolls the editor and the slider follows`` () =
    withWindow true [ "a.txt", lines 400 ] (fun s ->
        s.OpenFolder()
        open1 s "a.txt"
        pump 100
        let map = find<MinimapView> s.Window "minimap"
        let tv = (editorOf s).TextArea.TextView
        Assert.Equal(0.0, tv.ScrollOffset.Y)
        let before = map.CurrentLayout.SliderTop
        map.ScrollToY(map.Bounds.Height / 2.0)
        pump 100

        Assert.True(
            tv.ScrollOffset.Y > 0.0,
            sprintf
                "the editor scrolled: bounds %A layout %A offset %A height %A"
                map.Bounds
                map.CurrentLayout
                tv.ScrollOffset
                tv.DocumentHeight
        )

        Assert.True(map.CurrentLayout.SliderTop > before, "the slider moved down")

        // the end of the minimap is the end of the file: the editor does not scroll past it
        map.ScrollToY(map.Bounds.Height)
        pump 100

        Assert.True(
            map.CurrentLayout.SliderTop + map.CurrentLayout.SliderHeight
            <= map.Bounds.Height + 0.5
        ))

[<Fact>]
let ``the minimap draws without trouble, on both editors`` () =
    withWindow true [ "a.fs", lines 60 ] (fun s ->
        s.OpenFolder()
        open1 s "a.fs"
        s.Shell.Run "split-right"
        pump 100

        for map in [ s.Shell.Panes.PrimaryMinimap; s.Shell.Panes.SecondaryMinimap ] do
            use bmp = new Avalonia.Media.Imaging.RenderTargetBitmap(Avalonia.PixelSize(90, 200))

            map.Measure(Avalonia.Size(90.0, 200.0))
            map.Arrange(Avalonia.Rect(0.0, 0.0, 90.0, 200.0))
            bmp.Render map

        Assert.Equal("Minimap of the split editor", AutomationProperties.GetName s.Shell.Panes.SecondaryMinimap))
