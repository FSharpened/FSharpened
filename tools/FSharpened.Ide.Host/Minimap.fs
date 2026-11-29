/// The arithmetic of a minimap: the whole file drawn small beside the editor, with a slider over the part in view.
/// Pure (lines and pixels), so it is tested without a window; `MinimapView` draws what this works out.
namespace FSharpened.Ide.Host

open System

/// Where things are in a minimap of a given height.
type MinimapLayout =
    {
        /// Document lines drawn on each row (1 when the file is short enough to show every line).
        Ratio: float
        /// How many rows are drawn.
        Rows: int
        /// The slider, in pixels from the top.
        SliderTop: float
        SliderHeight: float
    }

module Minimap =
    /// The height of one row in pixels.
    let rowHeight = 2.0

    /// The slider is never thinner than this, so it can still be seen and grabbed on a long file.
    let minSlider = 12.0

    /// A line's text as runs of ink, `(column, length)`: the stretches that are not white space, with a tab as
    /// `tabSize` columns, and nothing past `maxColumns`.
    let runs (tabSize: int) (maxColumns: int) (line: string) : (int * int) list =
        let result = ResizeArray<int * int>()
        let mutable col = 0
        let mutable start = -1
        let tab = max 1 tabSize

        let close (at: int) =
            if start >= 0 then
                result.Add((start, at - start))
                start <- -1

        let mutable i = 0

        while i < line.Length && col < maxColumns do
            let c = line[i]

            if c = '\t' then
                close col
                col <- col + tab - (col % tab)
            elif Char.IsWhiteSpace c then
                close col
                col <- col + 1
            else
                if start < 0 then
                    start <- col

                col <- col + 1

            i <- i + 1

        close (min col maxColumns)
        Seq.toList result

    /// The rows and the slider for a file of `lineCount` lines of which `visibleLines` are in view from `firstVisible`
    /// (1-based), in a minimap `height` pixels tall. A file taller than the minimap is drawn smaller: each row stands
    /// for several lines.
    let layout (lineCount: int) (firstVisible: int) (visibleLines: int) (height: float) : MinimapLayout =
        let lines = max 1 lineCount
        let capacity = max 1 (int (Math.Floor(height / rowHeight)))
        let ratio = max 1.0 (float lines / float capacity)
        let rows = min capacity (int (Math.Ceiling(float lines / ratio)))
        let first = max 1 (min lines firstVisible)
        let seen = float (max 1 (min lines visibleLines))
        let top = float (first - 1) / ratio * rowHeight
        let h = max minSlider (seen / ratio * rowHeight)
        let drawn = float rows * rowHeight

        { Ratio = ratio
          Rows = rows
          SliderTop = max 0.0 (min top (max 0.0 (drawn - h)))
          SliderHeight = min h (max minSlider drawn) }

    /// The document line drawn on a row (1-based).
    let lineOfRow (l: MinimapLayout) (lineCount: int) (row: int) : int =
        max 1 (min (max 1 lineCount) (1 + int (Math.Floor(float row * l.Ratio))))

    /// The document line under a pointer `y` pixels from the top of the minimap.
    let lineAt (l: MinimapLayout) (lineCount: int) (y: float) : int =
        lineOfRow l lineCount (int (Math.Floor(max 0.0 y / rowHeight)))

    /// The line to scroll to the top of the editor so that the line under the pointer is in the middle of the view.
    let firstLineFor (l: MinimapLayout) (lineCount: int) (visibleLines: int) (y: float) : int =
        let target = lineAt l lineCount y
        let last = max 1 (lineCount - visibleLines + 1)
        max 1 (min last (target - visibleLines / 2))
