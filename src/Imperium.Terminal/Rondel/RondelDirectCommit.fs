namespace Imperium.Terminal.Rondel

open Imperium.Rondel
open Imperium.Terminal

// ──────────────────────────────────────────────────────────────────────────
// Direct Commit (terminal sandbox)
// ──────────────────────────────────────────────────────────────────────────

/// Direct (non-durable) commit adapter for RondelEffects.
/// Thin wrapper over the shared `DirectCommit.create` (save → publish → dispatch).
[<RequireQualifiedAccess>]
module RondelDirectCommit =
    let create
        (save: RondelState -> Async<Result<unit, string>>)
        (publish: RondelEvent -> Async<unit>)
        (dispatch: RondelOutboundCommand -> Async<Result<unit, string>>)
        : CommitRondelEffects =
        fun effects ->
            DirectCommit.create save publish dispatch effects.State effects.IntegrationEvents effects.OutboundCommands
