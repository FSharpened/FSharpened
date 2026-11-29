/// Reading a person's VS Code `settings.json` and `keybindings.json` (files they chose, nothing else is looked at): what
/// the editor understands is mapped, and everything left out is reported with the reason. Pure: text in, report out.
namespace FSharpened.Ide.Host

open System
open System.Text.Json
open FSharpened.Ide

/// Something that was not imported: what it was, and why.
type Skipped = { What: string; Why: string }

/// What a `settings.json` changed.
type SettingsReport =
    {
        Settings: EditorSettings
        /// `editor.minimap.enabled`, when the file has it.
        Minimap: bool option
        Applied: string list
        Skipped: Skipped list
    }

/// What a `keybindings.json` gave.
type KeybindingsReport =
    {
        /// Lines to lay over the current shortcuts, in the file's order.
        Entries: UserEntry list
        Applied: string list
        Skipped: Skipped list
    }

module VsCodeImport =
    /// More than this many bytes of a file are not read.
    let maxBytes = 1024 * 1024

    let private options =
        JsonDocumentOptions(CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)

    // ---- settings ---------------------------------------------------------------------------------------

    /// The settings of VS Code the editor has an equivalent for (the minimap one is handled here, the rest by
    /// `Settings.ofVsCode`).
    let private known =
        set
            [ "editor.fontSize"
              "editor.tabSize"
              "editor.insertSpaces"
              "editor.wordWrap"
              "editor.lineNumbers"
              "editor.renderWhitespace"
              "editor.autoClosingBrackets"
              "breadcrumbs.enabled"
              "workbench.colorTheme"
              "editor.minimap.enabled" ]

    let private skip what why = { What = what; Why = why }

    let private noSetting = "the editor has no such setting"

    /// Reads a settings file on top of the settings in force. A setting the editor has no equivalent for, one with a
    /// value it cannot use, a block for one language and a list are skipped and said so.
    let settings (current: EditorSettings) (json: string) : SettingsReport =
        let fail why =
            { Settings = current
              Minimap = None
              Applied = []
              Skipped = [ skip "settings.json" why ] }

        try
            use doc = JsonDocument.Parse(json, options)

            if doc.RootElement.ValueKind <> JsonValueKind.Object then
                fail "not an object of settings"
            else
                let pairs = ResizeArray<string * VsValue>()
                let skipped = ResizeArray<Skipped>()
                let mutable minimap: bool option = None

                let take (key: string) (v: JsonElement) =
                    match v.ValueKind with
                    | JsonValueKind.Number ->
                        match v.TryGetDouble() with
                        | true, n -> pairs.Add((key, VNum n))
                        | _ -> skipped.Add(skip key "a number that does not fit")
                    | JsonValueKind.String -> pairs.Add((key, VText(v.GetString())))
                    | JsonValueKind.True -> pairs.Add((key, VFlag true))
                    | JsonValueKind.False -> pairs.Add((key, VFlag false))
                    | JsonValueKind.Object -> skipped.Add(skip key "a group of settings (write each as a whole key)")
                    | JsonValueKind.Array -> skipped.Add(skip key "a list is not a setting the editor has")
                    | _ -> skipped.Add(skip key "no value")

                for p in doc.RootElement.EnumerateObject() |> Seq.truncate 5000 do
                    if p.Name.StartsWith "[" then
                        skipped.Add(skip p.Name "settings for one language are not imported")
                    elif p.Name = "editor.minimap" && p.Value.ValueKind = JsonValueKind.Object then
                        match p.Value.TryGetProperty "enabled" with
                        | true, e when e.ValueKind = JsonValueKind.True -> minimap <- Some true
                        | true, e when e.ValueKind = JsonValueKind.False -> minimap <- Some false
                        | _ -> skipped.Add(skip p.Name "only “enabled” of the minimap is imported")
                    else
                        take p.Name p.Value

                let minimapPairs, rest =
                    pairs
                    |> Seq.toList
                    |> List.partition (fun (k, _) -> k = "editor.minimap.enabled")

                for (_, v) in minimapPairs do
                    match v with
                    | VFlag b -> minimap <- Some b
                    | _ -> skipped.Add(skip "editor.minimap.enabled" "the value must be true or false")

                let r = Settings.ofVsCode current rest

                let why (key: string) =
                    if not (known.Contains key) then
                        noSetting
                    elif key = "workbench.colorTheme" then
                        "the editor has no theme by that name"
                    else
                        "the value is not one the editor can use"

                let applied =
                    r.Applied @ (if minimap.IsSome then [ "editor.minimap.enabled" ] else [])

                { Settings = r.Settings
                  Minimap = minimap
                  Applied = applied
                  Skipped = (Seq.toList skipped) @ [ for k in r.Ignored -> skip k (why k) ] }
        with :? JsonException as e ->
            fail ("not valid JSON (" + e.Message + ")")

    // ---- keybindings ------------------------------------------------------------------------------------

    /// VS Code's command ids and the editor's.
    let commandMap: (string * string) list =
        [ "workbench.action.showCommands", "palette"
          "workbench.action.quickOpen", "quick-open"
          "workbench.view.scm", "git-view"
          "workbench.action.gotoLine", "goto-line"
          "workbench.action.gotoSymbol", "goto-symbol"
          "workbench.action.files.openFolder", "open-folder"
          "workbench.action.files.openFileFolder", "open-folder"
          "workbench.action.files.saveAll", "save-all"
          "workbench.action.files.save", "save"
          "workbench.action.files.newUntitledFile", "new-file"
          "workbench.action.closeActiveEditor", "close-tab"
          "workbench.action.nextEditor", "next-tab"
          "workbench.action.previousEditor", "previous-tab"
          "workbench.action.focusActiveEditorGroup", "focus-editor"
          "workbench.action.toggleSidebarVisibility", "toggle-sidebar"
          "workbench.action.togglePanel", "toggle-panel"
          "workbench.view.explorer", "explorer"
          "workbench.view.search", "find-files"
          "actions.find", "find"
          "workbench.action.terminal.toggleTerminal", "terminal"
          "workbench.action.replaceInFiles", "replace-in-files"
          "editor.action.startFindReplace", "replace-in-file"
          "workbench.actions.view.problems", "problems"
          "editor.action.triggerParameterHints", "signature-help"
          "editor.action.triggerSuggest", "complete"
          "editor.action.quickFix", "quick-fix"
          "editor.action.goToReferences", "references"
          "editor.action.referenceSearch.trigger", "references"
          "editor.action.revealDefinition", "definition"
          "workbench.action.debug.run", "run"
          "workbench.action.debug.start", "debug-start"
          "workbench.action.debug.stop", "debug-stop"
          "workbench.action.debug.stepOver", "debug-step-over"
          "workbench.action.debug.stepInto", "debug-step-into"
          "workbench.action.debug.stepOut", "debug-step-out"
          "editor.debug.action.toggleBreakpoint", "toggle-breakpoint"
          "editor.action.rename", "rename-symbol"
          "editor.action.formatDocument", "format"
          "editor.action.toggleWordWrap", "wrap"
          "workbench.action.zoomIn", "zoom-in"
          "workbench.action.zoomOut", "zoom-out"
          "editor.action.insertCursorBelow", "cursor-below"
          "editor.action.insertCursorAbove", "cursor-above"
          "editor.action.addSelectionToNextFindMatch", "select-next-match"
          "editor.action.selectHighlights", "select-all-matches"
          "workbench.action.openGlobalKeybindings", "keybindings"
          "workbench.action.splitEditor", "split-right"
          "workbench.action.splitEditorRight", "split-right"
          "workbench.action.splitEditorDown", "split-down"
          "workbench.action.joinTwoGroups", "close-split"
          "workbench.action.closeEditorsInOtherGroups", "close-split"
          "editor.action.toggleMinimap", "toggle-minimap" ]

    let private ownCommand (vscode: string) : string option =
        commandMap |> List.tryFind (fun (v, _) -> v = vscode) |> Option.map snd

    /// "win", "linux" or "mac": which of a line's own keys ("win": "...") is the one for this machine.
    type Platform = string

    /// Reads a keybindings file. `isCommand` says which of the editor's commands exist; `platform` picks the line's
    /// own key for this machine when it has one. A line whose command the editor has no match for, one with arguments,
    /// a `when` other than editorTextFocus, a shortcut of several steps and one that is not an object are skipped.
    let keybindings (platform: Platform) (isCommand: string -> bool) (json: string) : KeybindingsReport =
        let fail why =
            { Entries = []
              Applied = []
              Skipped = [ skip "keybindings.json" why ] }

        try
            use doc = JsonDocument.Parse(json, options)

            if doc.RootElement.ValueKind <> JsonValueKind.Array then
                fail "not a list of shortcuts"
            else
                let entries = ResizeArray<UserEntry>()
                let applied = ResizeArray<string>()
                let skipped = ResizeArray<Skipped>()

                doc.RootElement.EnumerateArray()
                |> Seq.truncate Keybindings.maxEntries
                |> Seq.iteri (fun i el ->
                    let str (name: string) =
                        match el.ValueKind with
                        | JsonValueKind.Object ->
                            match el.TryGetProperty name with
                            | true, v when v.ValueKind = JsonValueKind.String -> v.GetString()
                            | _ -> ""
                        | _ -> ""

                    let has (name: string) =
                        el.ValueKind = JsonValueKind.Object && (el.TryGetProperty name |> fst)

                    let command = str "command"

                    let key =
                        match str platform with
                        | "" -> str "key"
                        | own -> own

                    let what =
                        if command = "" then
                            sprintf "entry %d" (i + 1)
                        else
                            sprintf "%s %s" (if key = "" then "(no key)" else key) command

                    let remove = command.StartsWith "-"
                    let id = if remove then command.Substring 1 else command

                    if el.ValueKind <> JsonValueKind.Object then
                        skipped.Add(skip what "not an object")
                    elif id = "" then
                        skipped.Add(skip what "no command")
                    elif has "args" then
                        skipped.Add(skip what "a command with arguments")
                    else
                        match ownCommand id with
                        | None -> skipped.Add(skip what "the editor has no matching command")
                        | Some own when not (isCommand own) ->
                            skipped.Add(skip what "the editor has no matching command")
                        | Some own ->
                            let whenText =
                                match (str "when").Trim() with
                                | ""
                                | "editorTextFocus"
                                | "editorFocus"
                                | "textInputFocus" as w -> Ok(if w = "" then "" else "editorFocus")
                                | w -> Error w

                            match whenText with
                            | Error w -> skipped.Add(skip what (sprintf "the condition “%s” is not supported" w))
                            | Ok w ->
                                if key = "" && not remove then
                                    skipped.Add(skip what "no key")
                                elif key = "" then
                                    entries.Add
                                        { Key = ""
                                          Command = own
                                          When = w
                                          Remove = true }

                                    applied.Add what
                                else
                                    match Keybindings.normalize key with
                                    | Error why -> skipped.Add(skip what why)
                                    | Ok chord ->
                                        entries.Add
                                            { Key = chord
                                              Command = own
                                              When = w
                                              Remove = remove }

                                        applied.Add what)

                { Entries = Seq.toList entries
                  Applied = Seq.toList applied
                  Skipped = Seq.toList skipped }
        with :? JsonException as e ->
            fail ("not valid JSON (" + e.Message + ")")

    // ---- a report as text -------------------------------------------------------------------------------

    /// The lines to show for what an import did.
    let describe (title: string) (applied: string list) (skipped: Skipped list) : string =
        let sb = Text.StringBuilder()

        sb.AppendLine(sprintf "%s: %d imported, %d skipped" title applied.Length skipped.Length)
        |> ignore

        for a in applied do
            sb.AppendLine("  imported  " + a) |> ignore

        for s in skipped do
            sb.AppendLine(sprintf "  skipped   %s: %s" s.What s.Why) |> ignore

        sb.ToString()

    /// The one line for the status bar.
    let summary (title: string) (applied: string list) (skipped: Skipped list) : string =
        sprintf "%s: %d imported, %d skipped" title applied.Length skipped.Length
