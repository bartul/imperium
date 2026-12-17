namespace Imperium.Terminal.Gameplay

open System.Collections.Concurrent
open Imperium.Gameplay

// ──────────────────────────────────────────────────────────────────────────
// Types
// ──────────────────────────────────────────────────────────────────────────

/// Store for Gameplay bounded context persistence
type GameplayStore = { Load: LoadGameplayState; Save: GameplayState -> Async<Result<unit, string>> }

// ──────────────────────────────────────────────────────────────────────────
// In-Memory Implementation
// ──────────────────────────────────────────────────────────────────────────

module InMemoryGameplayStore =

    /// Creates a new in-memory GameplayStore instance
    let create () : GameplayStore =
        let states = ConcurrentDictionary<GameId, GameplayState>()

        {
            Load =
                fun id ->
                    async {
                        match states.TryGetValue id with
                        | true, state -> return Some state
                        | false, _ -> return None
                    }
            Save =
                fun state ->
                    async {
                        states.[state.GameId] <- state
                        return Ok()
                    }
        }
