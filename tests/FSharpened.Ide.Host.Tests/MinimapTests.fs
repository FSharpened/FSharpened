/// The minimap's arithmetic: runs of ink in a line, rows and slider for a file of any length, and clicks.
module MinimapTests

open Xunit
open FSharpened.Ide.Host

[<Fact>]
let ``a line is drawn as the stretches that are not white space`` () =
    Assert.Equal<(int * int) list>([ (0, 3); (4, 2) ], Minimap.runs 4 100 "let ab")
    Assert.Equal<(int * int) list>([ (4, 1) ], Minimap.runs 4 100 "\tx")
    Assert.Equal<(int * int) list>([ (8, 3) ], Minimap.runs 4 100 "    \tfoo")
    Assert.Empty(Minimap.runs 4 100 "    ")
    Assert.Empty(Minimap.runs 4 100 "")

[<Fact>]
let ``a long line is cut at the width`` () =
    let runs = Minimap.runs 4 10 (String.replicate 50 "x")
    Assert.Equal<(int * int) list>([ (0, 10) ], runs)

[<Fact>]
let ``a short file has a row for each line`` () =
    let l = Minimap.layout 50 1 20 400.0
    Assert.Equal(1.0, l.Ratio)
    Assert.Equal(50, l.Rows)
    Assert.Equal(0.0, l.SliderTop)
    Assert.Equal(40.0, l.SliderHeight)
    let l2 = Minimap.layout 50 11 20 400.0
    Assert.Equal(20.0, l2.SliderTop)

[<Fact>]
let ``a long file is drawn smaller, a row standing for several lines`` () =
    let l = Minimap.layout 4000 1 40 400.0
    // 400 px holds 200 rows, so 20 lines to a row
    Assert.Equal(20.0, l.Ratio)
    Assert.Equal(200, l.Rows)
    Assert.Equal(Minimap.minSlider, l.SliderHeight) // 40 lines would be 4 px: kept big enough to grab
    Assert.Equal(1, Minimap.lineOfRow l 4000 0)
    Assert.Equal(21, Minimap.lineOfRow l 4000 1)
    Assert.Equal(4000, Minimap.lineOfRow l 4000 5000)

[<Fact>]
let ``the slider stays inside the minimap at the end of the file`` () =
    let l = Minimap.layout 4000 3961 40 400.0
    Assert.True(l.SliderTop + l.SliderHeight <= float l.Rows * Minimap.rowHeight + 0.001)
    Assert.True(l.SliderTop > 0.0)

[<Fact>]
let ``an empty or tiny file does not break the layout`` () =
    let l = Minimap.layout 0 1 0 100.0
    Assert.Equal(1, l.Rows)
    let l1 = Minimap.layout 1 5 50 0.0
    Assert.True(l1.Rows >= 1)
    Assert.True(l1.SliderTop >= 0.0)

[<Fact>]
let ``a click scrolls so the line under it is in the middle of the view`` () =
    let l = Minimap.layout 200 1 40 400.0
    // y = 200 px is row 100 = line 101; with 40 lines in view the first line is 81
    Assert.Equal(101, Minimap.lineAt l 200 200.0)
    Assert.Equal(81, Minimap.firstLineFor l 200 40 200.0)

[<Fact>]
let ``a click near the ends scrolls no further than the file goes`` () =
    let l = Minimap.layout 200 1 40 400.0
    Assert.Equal(1, Minimap.firstLineFor l 200 40 0.0)
    Assert.Equal(161, Minimap.firstLineFor l 200 40 399.0) // 200 - 40 + 1
    Assert.Equal(1, Minimap.firstLineFor l 200 40 -50.0)
