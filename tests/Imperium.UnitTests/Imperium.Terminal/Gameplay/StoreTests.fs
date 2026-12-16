module Imperium.UnitTests.TerminalGameplayStoreTests

open Expecto
open Imperium.Gameplay
open Imperium.Terminal.Gameplay

// ──────────────────────────────────────────────────────────────────────────
// Fixtures
// ──────────────────────────────────────────────────────────────────────────

let private sampleState status : GameplayState =
    let players =
        PlayerRoster.create [ System.Guid.NewGuid(); System.Guid.NewGuid() ]
        |> Result.defaultWith failwith

    { GameId = GameId.newId (); Players = players; Status = status; CompletedInitializations = Set.empty }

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

            testCase "save then load returns saved state"
            <| fun _ ->
                let store = InMemoryGameplayStore.create ()
                let state = sampleState InSetup

                store.Save state |> Async.RunSynchronously |> ignore
                let loaded = store.Load state.GameId |> Async.RunSynchronously

                Expect.equal loaded (Some state) "saved state should be loadable"

            testCase "save overwrites existing state"
            <| fun _ ->
                let store = InMemoryGameplayStore.create ()
                let initial = sampleState InSetup
                let updated = { initial with Status = InPlay }

                store.Save initial |> Async.RunSynchronously |> ignore
                store.Save updated |> Async.RunSynchronously |> ignore
                let loaded = store.Load initial.GameId |> Async.RunSynchronously

                Expect.equal loaded (Some updated) "should have updated state"
        ]
