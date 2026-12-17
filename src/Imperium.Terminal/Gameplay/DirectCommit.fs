namespace Imperium.Terminal.Gameplay

open Imperium.Gameplay
open Imperium.Terminal

// ──────────────────────────────────────────────────────────────────────────
// Direct Commit (terminal sandbox)
// ──────────────────────────────────────────────────────────────────────────

/// Direct (non-durable) commit adapter for GameplayEffects.
/// Thin wrapper over the shared `DirectCommit.create` (save → publish → dispatch).
[<RequireQualifiedAccess>]
module GameplayDirectCommit =
    let create
        (save: GameplayState -> Async<Result<unit, string>>)
        (publish: GameplayEvent -> Async<unit>)
        (dispatch: GameplayOutboundCommand -> Async<Result<unit, string>>)
        : CommitGameplayEffects =
        fun effects ->
            DirectCommit.create save publish dispatch effects.State effects.IntegrationEvents effects.OutboundCommands
