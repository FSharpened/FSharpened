/// Reading a VS Code settings.json and keybindings.json: what is mapped, what is left out and why.
module VsCodeImportTests

open Xunit
open FSharpened.Ide
open FSharpened.Ide.Host

let private current =
    { Settings.defaults with
        Theme = "dark" }

let private isCommand (id: string) =
    Keybindings.defaults |> List.exists (fun b -> b.Command = id)
    || List.contains id [ "split-down"; "close-split"; "toggle-minimap"; "run" ]

// ---- settings ----------------------------------------------------------------------------------------

[<Fact>]
let ``the settings the editor has are applied, with comments and trailing commas allowed`` () =
    let json =
        """
        {
            // my editor
            "editor.fontSize": 18,
            "editor.tabSize": 2,
            "editor.insertSpaces": false,
            "editor.wordWrap": "on",
            "editor.lineNumbers": "off",
            "editor.renderWhitespace": "all",
            "breadcrumbs.enabled": false,
            "workbench.colorTheme": "Default Light Modern",
        }
        """

    let r = VsCodeImport.settings current json
    Assert.Equal(18, r.Settings.FontSize)
    Assert.Equal(2, r.Settings.TabSize)
    Assert.False r.Settings.InsertSpaces
    Assert.True r.Settings.WordWrap
    Assert.False r.Settings.LineNumbers
    Assert.True r.Settings.RenderWhitespace
    Assert.False r.Settings.Breadcrumbs
    Assert.Equal("light", r.Settings.Theme)
    Assert.Equal(8, r.Applied.Length)
    Assert.Empty r.Skipped

[<Fact>]
let ``what the editor has no setting for is skipped with a reason`` () =
    let json =
        """
        {
            "editor.fontSize": 16,
            "editor.fontFamily": "Fira Code",
            "workbench.colorTheme": "Solarized Dark",
            "editor.tabSize": "four",
            "files.exclude": { "**/.git": true },
            "[fsharp]": { "editor.tabSize": 4 },
            "editor.rulers": [ 80, 120 ]
        }
        """

    let r = VsCodeImport.settings current json
    Assert.Equal(16, r.Settings.FontSize)
    Assert.Equal<string list>([ "editor.fontSize" ], r.Applied)
    let names = r.Skipped |> List.map (fun s -> s.What) |> Set.ofList

    for expected in
        [ "editor.fontFamily"
          "workbench.colorTheme"
          "editor.tabSize"
          "files.exclude"
          "[fsharp]"
          "editor.rulers" ] do
        Assert.Contains(expected, names)

    Assert.Equal(6, r.Skipped.Length)
    // the theme is told apart from a setting that does not exist
    let why (k: string) =
        (r.Skipped |> List.find (fun s -> s.What = k)).Why

    Assert.Contains("no theme", why "workbench.colorTheme")
    Assert.Contains("no such setting", why "editor.fontFamily")
    Assert.Contains("not one the editor can use", why "editor.tabSize")
    Assert.Contains("language", why "[fsharp]")

[<Fact>]
let ``values outside the editor's range are brought into it`` () =
    let r =
        VsCodeImport.settings current """{ "editor.fontSize": 99, "editor.tabSize": 40 }"""

    Assert.Equal(Settings.fontMax, r.Settings.FontSize)
    Assert.Equal(Settings.tabMax, r.Settings.TabSize)

[<Fact>]
let ``the minimap can be written flat or as a group`` () =
    Assert.Equal(Some false, (VsCodeImport.settings current """{ "editor.minimap.enabled": false }""").Minimap)

    Assert.Equal(
        Some true,
        (VsCodeImport.settings current """{ "editor.minimap": { "enabled": true, "side": "left" } }""").Minimap
    )

    Assert.Equal(None, (VsCodeImport.settings current """{ "editor.fontSize": 12 }""").Minimap)
    let bad = VsCodeImport.settings current """{ "editor.minimap.enabled": "yes" }"""
    Assert.Equal(None, bad.Minimap)
    Assert.Equal(1, bad.Skipped.Length)

[<Fact>]
let ``a file that is not settings changes nothing and says so`` () =
    for text in [ "[1,2]"; "not json"; "" ] do
        let r = VsCodeImport.settings current text
        Assert.Equal(current, r.Settings)
        Assert.Empty r.Applied
        Assert.Equal(1, r.Skipped.Length)

// ---- keybindings -------------------------------------------------------------------------------------

[<Fact>]
let ``shortcuts for commands the editor has are mapped`` () =
    let json =
        """
        [
            { "key": "ctrl+shift+k", "command": "workbench.action.showCommands" },
            { "key": "ctrl+alt+s", "command": "workbench.action.files.saveAll" },
            { "key": "F2", "command": "editor.action.rename", "when": "editorTextFocus" },
            { "key": "ctrl+k", "command": "-editor.action.formatDocument" },
        ]
        """

    let r = VsCodeImport.keybindings "win" isCommand json
    Assert.Empty r.Skipped
    Assert.Equal(4, r.Applied.Length)

    Assert.Equal<UserEntry list>(
        [ { Key = "ctrl+shift+k"
            Command = "palette"
            When = ""
            Remove = false }
          { Key = "ctrl+alt+s"
            Command = "save-all"
            When = ""
            Remove = false }
          { Key = "f2"
            Command = "rename-symbol"
            When = "editorFocus"
            Remove = false }
          { Key = "ctrl+k"
            Command = "format"
            When = ""
            Remove = true } ],
        r.Entries
    )

[<Fact>]
let ``what cannot be mapped is skipped with a reason`` () =
    let json =
        """
        [
            { "key": "ctrl+x", "command": "some.extension.command" },
            { "key": "ctrl+k ctrl+s", "command": "workbench.action.openGlobalKeybindings" },
            { "key": "ctrl+e", "command": "workbench.action.files.save", "when": "explorerViewletVisible" },
            { "key": "ctrl+r", "command": "workbench.action.terminal.sendSequence", "args": { "text": "x" } },
            { "key": "p", "command": "workbench.action.files.save" },
            { "command": "workbench.action.files.save" },
            "oops"
        ]
        """

    let r = VsCodeImport.keybindings "win" isCommand json
    Assert.Empty r.Entries
    Assert.Equal(7, r.Skipped.Length)
    let why (i: int) = r.Skipped[i].Why
    Assert.Contains("no matching command", why 0)
    Assert.Contains("several steps", why 1)
    Assert.Contains("explorerViewletVisible", why 2)
    Assert.Contains("arguments", why 3)
    Assert.Contains("no key", why 5)
    Assert.Contains("not an object", why 6)

[<Fact>]
let ``a line's own key for this machine wins over the general one`` () =
    let json =
        """[ { "key": "ctrl+alt+p", "mac": "cmd+alt+p", "command": "workbench.action.quickOpen" } ]"""

    Assert.Equal("ctrl+alt+p", (VsCodeImport.keybindings "win" isCommand json).Entries[0].Key)
    Assert.Equal("alt+meta+p", (VsCodeImport.keybindings "mac" isCommand json).Entries[0].Key)

[<Fact>]
let ``a command the editor does not have yet is not imported`` () =
    let json =
        """[ { "key": "ctrl+alt+m", "command": "editor.action.toggleMinimap" } ]"""

    let without = VsCodeImport.keybindings "win" (fun id -> id <> "toggle-minimap") json
    Assert.Empty without.Entries
    Assert.Equal(1, without.Skipped.Length)
    Assert.Equal(1, (VsCodeImport.keybindings "win" isCommand json).Entries.Length)

[<Fact>]
let ``every mapped command is one the editor ships`` () =
    // the table must not drift from the shipped commands: each target is a default binding's command or a split/minimap one
    let shipped = Keybindings.defaults |> List.map (fun b -> b.Command) |> Set.ofList
    let own = Set.union shipped (set [ "split-down"; "close-split"; "toggle-minimap" ])

    for (vs, mine) in VsCodeImport.commandMap do
        Assert.True(own.Contains mine, sprintf "%s maps to %s, which is not a command" vs mine)

[<Fact>]
let ``a keybindings file that is not a list changes nothing and says so`` () =
    for text in [ "{}"; "nope" ] do
        let r = VsCodeImport.keybindings "win" isCommand text
        Assert.Empty r.Entries
        Assert.Equal(1, r.Skipped.Length)

[<Fact>]
let ``imported shortcuts are laid over the table in force, the chord's old command losing it`` () =
    let r =
        VsCodeImport.keybindings
            "win"
            isCommand
            """[ { "key": "ctrl+s", "command": "workbench.action.files.saveAll" } ]"""

    let table = Keybindings.apply Keybindings.defaults r.Entries
    Assert.Equal(Some "save-all", Keybindings.resolve table "ctrl+s" false)
    // laid over a table with a shortcut of the person's own, theirs stays
    let own = Keybindings.setChord Keybindings.defaults "format" "ctrl+alt+f" |> fst
    let both = Keybindings.apply own r.Entries
    Assert.Equal(Some "format", Keybindings.resolve both "ctrl+alt+f" false)
    Assert.Equal(Some "save-all", Keybindings.resolve both "ctrl+s" false)

[<Fact>]
let ``the report says what was done in a line and in full`` () =
    let r =
        VsCodeImport.settings current """{ "editor.fontSize": 15, "editor.fontFamily": "x" }"""

    Assert.Equal("Settings: 1 imported, 1 skipped", VsCodeImport.summary "Settings" r.Applied r.Skipped)
    let text = VsCodeImport.describe "Settings" r.Applied r.Skipped
    Assert.Contains("imported  editor.fontSize", text)
    Assert.Contains("skipped   editor.fontFamily: the editor has no such setting", text)
