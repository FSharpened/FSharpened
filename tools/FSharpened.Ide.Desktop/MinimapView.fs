/// The minimap: the whole file drawn small beside an editor, with a slider over the part in view. Click or drag to
/// scroll. What is drawn where is worked out by `Minimap` (pure, tested without a window); this draws and listens.
namespace FSharpened.Ide.Desktop

open System
open Avalonia
open Avalonia.Controls
open Avalonia.Input
open Avalonia.Media
open Avalonia.Threading
open AvaloniaEdit
open FSharpened.Ide.Host

type MinimapView(editor: TextEditor) as this =
    inherit Control()

    let tv = editor.TextArea.TextView
    let mutable ink: IBrush = Brushes.Gray
    let mutable sliderFill: IBrush = Brushes.Transparent
    let mutable back: IBrush = Brushes.Transparent
    let mutable pending = false
    let mutable dragging = false

    /// Columns drawn for a line, and the pixel width of one.
    let maxColumns = 120
    let columnWidth = 0.65
    let inset = 4.0

    let lineCount () =
        match editor.Document with
        | null -> 0
        | d -> d.LineCount

    /// The first document line in view and how many document lines are.
    let view () =
        if tv.VisualLinesValid && tv.VisualLines.Count > 0 then
            let first = tv.VisualLines[0].FirstDocumentLine.LineNumber
            let lastLine = tv.VisualLines[tv.VisualLines.Count - 1].LastDocumentLine.LineNumber
            first, max 1 (lastLine - first + 1)
        else
            1, 1

    let layoutNow () =
        let first, visible = view ()
        Minimap.layout (lineCount ()) first visible this.Bounds.Height

    let redraw () =
        if not pending then
            pending <- true

            Dispatcher.UIThread.Post(
                (fun () ->
                    pending <- false
                    this.InvalidateVisual()),
                DispatcherPriority.Background
            )

    /// Scrolls the editor so the line at `y` (pixels from the top of the minimap) is in the middle of the view.
    let scrollTo (y: float) =
        let l = layoutNow ()
        let _, visible = view ()
        let first = Minimap.firstLineFor l (lineCount ()) visible y
        let doc = editor.Document

        if not (isNull doc) then
            let top = tv.GetVisualTopByDocumentLine first
            let scrollable = tv :> Avalonia.Controls.Primitives.IScrollable
            scrollable.Offset <- Vector(scrollable.Offset.X, top)
            redraw ()

    do
        this.Width <- 90.0
        this.ClipToBounds <- true
        this.Focusable <- false
        this.Cursor <- new Cursor(StandardCursorType.Arrow)

        // the view's own events: the text changing, the editor scrolling, the document being swapped
        tv.ScrollOffsetChanged.Add(fun _ -> redraw ())
        tv.VisualLinesChanged.Add(fun _ -> redraw ())
        editor.TextChanged.Add(fun _ -> redraw ())
        editor.DocumentChanged.Add(fun _ -> redraw ())

    /// The colours: the ink of the text lines, the slider, and the background behind them.
    member _.SetColors(text: IBrush, slider: IBrush, background: IBrush) =
        ink <- text
        sliderFill <- slider
        back <- background
        redraw ()

    /// The rows and slider for the editor as it is now: for the tests.
    member _.CurrentLayout = layoutNow ()

    /// Scrolls as a click at `y` does: for the tests.
    member _.ScrollToY(y: float) = scrollTo y

    /// Draws now instead of at the next idle moment: for the tests.
    member _.Refresh() = this.InvalidateVisual()

    override _.Render(ctx: DrawingContext) =
        let w = this.Bounds.Width
        let h = this.Bounds.Height
        ctx.FillRectangle(back, Rect(0.0, 0.0, w, h))
        let doc = editor.Document

        if not (isNull doc) && h > 0.0 then
            let l = layoutNow ()
            let count = doc.LineCount
            let tab = max 1 editor.Options.IndentationSize

            for row in 0 .. l.Rows - 1 do
                let line = doc.GetLineByNumber(Minimap.lineOfRow l count row)

                if line.Length > 0 then
                    let text = doc.GetText(line.Offset, min line.Length (maxColumns * 2))

                    for (col, len) in Minimap.runs tab maxColumns text do
                        ctx.FillRectangle(
                            ink,
                            Rect(
                                inset + float col * columnWidth,
                                float row * Minimap.rowHeight,
                                max 1.0 (float len * columnWidth),
                                Minimap.rowHeight - 0.5
                            )
                        )

            ctx.FillRectangle(sliderFill, Rect(0.0, l.SliderTop, w, l.SliderHeight))

    override _.OnPointerPressed(e: PointerPressedEventArgs) =
        if e.GetCurrentPoint(this).Properties.IsLeftButtonPressed then
            dragging <- true
            e.Pointer.Capture this
            scrollTo (e.GetPosition this).Y
            e.Handled <- true

    override _.OnPointerMoved(e: PointerEventArgs) =
        if dragging then
            scrollTo (e.GetPosition this).Y
            e.Handled <- true

    override _.OnPointerReleased(e: PointerReleasedEventArgs) =
        if dragging then
            dragging <- false
            e.Pointer.Capture null
            e.Handled <- true
