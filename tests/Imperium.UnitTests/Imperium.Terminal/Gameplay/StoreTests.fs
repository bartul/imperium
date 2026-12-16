module Imperium.UnitTests.TerminalGameplayStoreTests

open Expecto
open Imperium.Gameplay
open Imperium.Terminal.Gameplay

// ──────────────────────────────────────────────────────────────────────────
// Tests
// ──────────────────────────────────────────────────────────────────────────

[<Tests>]
let tests =
    testList
        "Terminal.GameplayStore"
        [
            testCase "load returns None for unknown game"
            <| fun _ ->
                let store = InMemoryGameplayStore.create ()
                let result = store.Load(GameId.newId ()) |> Async.RunSynchronously

                Expect.isNone result "unknown game should return None"
        ]
