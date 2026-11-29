/// Importing a person's VS Code settings and keyboard shortcuts: they choose a `settings.json` or `keybindings.json`, only
/// that file is read, what the editor understands is applied and the rest is listed in the Output panel with the reason.
/// What is mapped, and what is left out, is decided by `VsCodeImport` (pure); this file is the file picker and the report.
namespace FSharpened.Ide.Desktop

open System
open System.IO
open Avalonia.Controls
open Avalonia.Platform.Storage
open FSharpened.Ide
open FSharpened.Ide.Host

type VsCodeImportFeature(ui: Ui, appearance: Appearance, commands: Commands, keybindings: KeybindingsFeature) =
    let ids = commands.Commands |> List.map (fun c -> c.Id) |> Set.ofList
    let mutable lastReport = ""

    /// The key a keybindings line has for this machine.
    let platform =
        if OperatingSystem.IsMacOS() then "mac"
        elif OperatingSystem.IsLinux() then "linux"
        else "win"

    let report (title: string) (applied: string list) (skipped: Skipped list) =
        lastReport <- VsCodeImport.describe title applied skipped
        ui.SetOutput lastReport
        appearance.SetPanelVisible true
        appearance.ShowPanel "output"
        ui.Say(VsCodeImport.summary title applied skipped)

    /// Reads a file the person chose, if it is small enough.
    let readChosen (path: string) : Result<string, string> =
        try
            if FileInfo(path).Length > int64 VsCodeImport.maxBytes then
                Error(
                    sprintf
                        "%s is larger than %d bytes, so it was not read"
                        (Path.GetFileName path)
                        VsCodeImport.maxBytes
                )
            else
                Ok(File.ReadAllText path)
        with e ->
            Error(sprintf "Could not read %s: %s" (Path.GetFileName path) e.Message)

    /// Applies the text of a settings.json. The theme, font, tabs, wrapping, line numbers, whitespace, brackets,
    /// breadcrumbs and minimap are changed and remembered.
    let applySettings (text: string) : SettingsReport =
        let r = VsCodeImport.settings ui.Prefs.Editor text

        if not r.Applied.IsEmpty then
            let themeChanged = r.Settings.Theme <> ui.Theme.Id

            ui.Prefs <-
                { ui.Prefs with
                    Editor = r.Settings
                    Minimap = defaultArg r.Minimap ui.Prefs.Minimap }

            if themeChanged then
                appearance.ApplyTheme(Palette.find r.Settings.Theme)

            appearance.ApplyEditorPrefs()
            appearance.SavePrefs()

        report "VS Code settings" r.Applied r.Skipped
        r

    /// Applies the text of a keybindings.json over the shortcuts now in force.
    let applyKeybindings (text: string) : KeybindingsReport =
        let r = VsCodeImport.keybindings platform ids.Contains text

        if not r.Entries.IsEmpty then
            keybindings.Import r.Entries |> ignore

        report "VS Code keyboard shortcuts" r.Applied r.Skipped
        r

    let fromFile (path: string) (apply: string -> unit) =
        match readChosen path with
        | Ok text -> apply text
        | Error why -> ui.Say why

    let choose (title: string) (apply: string -> unit) =
        task {
            let options =
                FilePickerOpenOptions(
                    Title = title,
                    AllowMultiple = false,
                    FileTypeFilter = [| FilePickerFileType("JSON files", Patterns = [| "*.json"; "*.jsonc" |]) |]
                )

            let! files = ui.Window.StorageProvider.OpenFilePickerAsync options

            if files.Count > 0 then
                match files[0].TryGetLocalPath() with
                | null -> ui.Say "That file is not on this computer"
                | path -> fromFile path apply
        }
        |> ignore

    do
        ui.ImportFn <-
            (fun what ->
                match what with
                | "settings" -> choose "Choose your VS Code settings.json" (applySettings >> ignore)
                | _ -> choose "Choose your VS Code keybindings.json" (applyKeybindings >> ignore))

    /// Imports the settings.json at a path, as choosing it in the picker does: for the tests.
    member _.ImportSettingsFile(path: string) = fromFile path (applySettings >> ignore)

    member _.ImportKeybindingsFile(path: string) =
        fromFile path (applyKeybindings >> ignore)

    /// Imports the text of a settings.json and returns what was done: for the tests.
    member _.ImportSettingsText(text: string) = applySettings text

    member _.ImportKeybindingsText(text: string) = applyKeybindings text

    /// The report last written to the Output panel.
    member _.LastReport = lastReport
