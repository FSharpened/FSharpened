/// Importing VS Code settings and shortcuts in the real window (headless): only the chosen file is read, what is
/// understood is applied and remembered, and the rest is listed in the Output panel with the reason.
module ImportWindowTests

open System.IO
open Avalonia.Controls
open Avalonia.Input
open Xunit
open FSharpened.Ide.Desktop
open FSharpened.Ide.Host
open HeadlessHarness

let private settingsJson =
    """
    {
        // from my VS Code
        "editor.fontSize": 19,
        "editor.tabSize": 2,
        "editor.wordWrap": "on",
        "editor.minimap.enabled": false,
        "workbench.colorTheme": "Default Light Modern",
        "editor.fontFamily": "Fira Code",
        "files.autoSave": "afterDelay"
    }
    """

let private keysJson =
    """
    [
        { "key": "ctrl+shift+k", "command": "workbench.action.showCommands" },
        { "key": "ctrl+alt+m", "command": "editor.action.toggleMinimap" },
        { "key": "ctrl+k ctrl+s", "command": "workbench.action.openGlobalKeybindings" },
        { "key": "ctrl+e", "command": "some.extension.thing" }
    ]
    """

[<Fact>]
let ``the commands to import are there, named, and in the File menu`` () =
    withWindow true [ "a.txt", "x\n" ] (fun s ->
        for id in
            [ "import-vscode-settings"
              "import-vscode-keybindings"
              "split-right"
              "split-down"
              "close-split"
              "toggle-minimap" ] do
            Assert.Contains(id, s.Shell.CommandIds)

        // split editor right has its shortcut, the others are on the palette and menus
        Assert.Equal("Ctrl+\\", s.Shell.Keys "split-right"))

[<Fact>]
let ``imported settings are applied to the window, remembered and reported`` () =
    withWindow true [ "a.txt", "x\n" ] (fun s ->
        s.OpenFolder()
        s.Shell.OpenFile("a.txt", 1, 1)
        pump 50
        let r = s.Shell.VsCodeImport.ImportSettingsText settingsJson
        pump 50
        Assert.Equal(19, r.Settings.FontSize)
        let editor = find<AvaloniaEdit.TextEditor> s.Window "code-editor"
        Assert.Equal(19.0, editor.FontSize)
        Assert.True editor.WordWrap
        Assert.Equal("light", s.Shell.ThemeName)
        Assert.False((find<MinimapView> s.Window "minimap").IsVisible)

        // remembered for the next start
        let saved = s.Workspace.Env.LoadPrefs()
        Assert.Equal(19, saved.Editor.FontSize)
        Assert.Equal(2, saved.Editor.TabSize)
        Assert.Equal("light", saved.Editor.Theme)
        Assert.False saved.Minimap

        // what was left out is in the report, with why
        let report = s.Shell.VsCodeImport.LastReport
        Assert.Contains("5 imported, 2 skipped", report)
        Assert.Contains("skipped   editor.fontFamily: the editor has no such setting", report)
        Assert.Contains("skipped   files.autoSave", report))

[<Fact>]
let ``a settings file is read from the path that was chosen and nothing else`` () =
    withWindow true [ "a.txt", "x\n"; "vscode/settings.json", settingsJson ] (fun s ->
        s.OpenFolder()
        s.Shell.VsCodeImport.ImportSettingsFile(s.Workspace.Path "vscode/settings.json")
        Assert.Equal(19, s.Workspace.Env.LoadPrefs().Editor.FontSize)
        // a file that is not there is said, and changes nothing
        let before = s.Workspace.Env.LoadPrefs()
        s.Shell.VsCodeImport.ImportSettingsFile(s.Workspace.Path "vscode/nope.json")
        Assert.Equal(before, s.Workspace.Env.LoadPrefs()))

[<Fact>]
let ``a file that is too large is not read`` () =
    let big =
        "{ \"editor.fontSize\": 20, \"x\": \""
        + System.String('a', VsCodeImport.maxBytes + 10)
        + "\" }"

    withWindow true [ "a.txt", "x\n"; "big.json", big ] (fun s ->
        s.OpenFolder()
        let before = s.Workspace.Env.LoadPrefs()
        s.Shell.VsCodeImport.ImportSettingsFile(s.Workspace.Path "big.json")
        Assert.Equal(before, s.Workspace.Env.LoadPrefs()))

[<Fact>]
let ``a file with nothing usable changes nothing and says what was wrong`` () =
    withWindow true [ "a.txt", "x\n" ] (fun s ->
        let before = s.Workspace.Env.LoadPrefs()
        let r = s.Shell.VsCodeImport.ImportSettingsText "this is not json"
        Assert.Empty r.Applied
        Assert.Equal(before, s.Workspace.Env.LoadPrefs())
        Assert.Contains("0 imported, 1 skipped", s.Shell.VsCodeImport.LastReport))

[<Fact>]
let ``imported shortcuts work at once, are saved in the shortcuts file and what is left out is reported`` () =
    withWindow true [ "a.txt", "x\n" ] (fun s ->
        let r = s.Shell.VsCodeImport.ImportKeybindingsText keysJson
        Assert.Equal(2, r.Applied.Length)
        Assert.Equal(2, r.Skipped.Length)

        Assert.Equal(
            Some "palette",
            Keymap.resolve s.Shell.Bindings Key.K (KeyModifiers.Control ||| KeyModifiers.Shift) false
        )

        Assert.Equal(
            Some "toggle-minimap",
            Keymap.resolve s.Shell.Bindings Key.M (KeyModifiers.Control ||| KeyModifiers.Alt) false
        )

        Assert.Contains("Ctrl+Shift+K", s.Shell.Keys "palette")

        // written to the person's file, so the next start has them
        let text = File.ReadAllText s.Workspace.Env.KeybindingsFile
        Assert.Contains("ctrl+shift+k", text)
        Assert.Contains("toggle-minimap", text)

        let report = s.Shell.VsCodeImport.LastReport
        Assert.Contains("2 imported, 2 skipped", report)
        Assert.Contains("several steps", report)
        Assert.Contains("no matching command", report)

        // the Keyboard Shortcuts view lists what was imported
        s.Shell.Run "keybindings"
        pump 50
        let list = find<ListBox> s.Window "shortcuts"

        let rows =
            [ for i in list.Items do
                  match i with
                  | :? TextBlock as t -> yield t.Text
                  | _ -> () ]

        Assert.Contains(rows, fun r -> r.Contains "Ctrl+Alt+M"))

[<Fact>]
let ``imported shortcuts are laid over the person's own, not in place of them`` () =
    withWindow true [ "a.txt", "x\n" ] (fun s ->
        s.Shell.Keybindings.Rebind("format", "ctrl+alt+f")
        s.Shell.VsCodeImport.ImportKeybindingsText keysJson |> ignore

        Assert.Equal(
            Some "format",
            Keymap.resolve s.Shell.Bindings Key.F (KeyModifiers.Control ||| KeyModifiers.Alt) false
        )

        Assert.Equal(
            Some "palette",
            Keymap.resolve s.Shell.Bindings Key.K (KeyModifiers.Control ||| KeyModifiers.Shift) false
        ))
