namespace Imperium.Terminal

// ──────────────────────────────────────────────────────────────────────────
// Direct Commit (terminal sandbox)
// ──────────────────────────────────────────────────────────────────────────

/// Direct (non-durable) commit adapter shared by all terminal-hosted bounded contexts.
/// Sequences state save → integration-event publish → outbound-command dispatch.
/// A save or dispatch `Error` is raised as an exception and skips the remaining steps.
[<RequireQualifiedAccess>]
module DirectCommit =
    let create
        (save: 'state -> Async<Result<unit, string>>)
        (publish: 'event -> Async<unit>)
        (dispatch: 'command -> Async<Result<unit, string>>)
        (state: 'state option)
        (events: 'event list)
        (commands: 'command list)
        : Async<unit> =
        async {
            match state with
            | Some state ->
                match! save state with
                | Error e -> return failwith $"Failed to save state: {e}"
                | Ok() -> ()
            | None -> ()

            for event in events do
                do! publish event

            for command in commands do
                match! dispatch command with
                | Error e -> return failwith $"Failed to dispatch command: {e}"
                | Ok() -> ()
        }
