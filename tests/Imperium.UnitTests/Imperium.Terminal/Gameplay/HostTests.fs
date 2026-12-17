module Imperium.UnitTests.GameplayHostTests

open System
open System.Collections.Concurrent
open Expecto
open Imperium.Gameplay
open Imperium.Primitives
open Imperium.Rondel
open Imperium.Terminal
open Imperium.Terminal.Gameplay

// ──────────────────────────────────────────────────────────────────────────
// Test Helpers
// ──────────────────────────────────────────────────────────────────────────

let private waitFor (check: unit -> bool) =
    let rec loop delay attempts =
        if check () then
            ()
        elif attempts <= 0 then
            failwith "waitFor timed out"
        else
            Threading.Thread.Sleep(delay: int)
            loop (delay * 2) (attempts - 1)

    loop 5 12

let private createGameplayHost () =
    let publishedEvents = ConcurrentQueue<obj>()
    let dispatchedCommands = ConcurrentQueue<RondelCommand>()
    let innerBus = Bus.create ()

    let bus =
        { new IBus with
            member _.Publish<'T>(event: 'T) =
                publishedEvents.Enqueue(box event)
                innerBus.Publish event

            member _.Subscribe<'T>(handler: 'T -> Async<unit>) = innerBus.Subscribe<'T> handler
        }

    let dispatchToRondel: DispatchToRondel =
        fun () ->
            fun cmd ->
                async {
                    dispatchedCommands.Enqueue cmd
                    return Ok()
                }

    let store = InMemoryGameplayStore.create ()
    let host = GameplayHost.create store bus dispatchToRondel

    {|
        Execute = fun cmd -> host.Execute cmd |> Async.RunSynchronously
        Load = fun gameId -> store.Load gameId |> Async.RunSynchronously
        QueryStatus = fun query -> host.QueryStatus query |> Async.RunSynchronously
        PublishRondelEvent = fun (event: RondelEvent) -> bus.Publish event |> Async.RunSynchronously
        PublishedEvents = publishedEvents
        DispatchedCommands = dispatchedCommands
    |}

let private startGameCommand () =
    let players =
        PlayerRoster.create [ Guid.NewGuid(); Guid.NewGuid() ]
        |> Result.defaultWith failwith

    { GameId = GameId.newId (); Players = players }

// ──────────────────────────────────────────────────────────────────────────
// Tests - Plumbing verification only
// ──────────────────────────────────────────────────────────────────────────

[<Tests>]
let tests =
    testList
        "Terminal.GameplayHost"
        [
            testCase "wires command execution to domain"
            <| fun _ ->
                let host = createGameplayHost ()
                let command = startGameCommand ()

                StartGame command |> host.Execute

                waitFor (fun () -> (host.Load command.GameId).IsSome)
                Expect.isSome (host.Load command.GameId) "command should reach domain and persist"

            testCase "wires outbound commands to dispatch thunk"
            <| fun _ ->
                let host = createGameplayHost ()
                let command = startGameCommand ()

                StartGame command |> host.Execute

                waitFor (fun () -> not host.DispatchedCommands.IsEmpty)

                let expected =
                    SetToStartingPositions
                        {
                            GameId = Id(GameId.value command.GameId)
                            Nations = set [ "Austria-Hungary"; "France"; "Germany"; "Great Britain"; "Italy"; "Russia" ]
                        }

                Expect.sequenceEqual
                    host.DispatchedCommands
                    [ expected ]
                    "rondel should be asked to set starting positions for all nations"

            testCase "wires rondel positioned-at-start to domain handler"
            <| fun _ ->
                let host = createGameplayHost ()
                let command = startGameCommand ()

                StartGame command |> host.Execute
                waitFor (fun () -> (host.Load command.GameId).IsSome)

                PositionedAtStart { GameId = Id(GameId.value command.GameId) }
                |> host.PublishRondelEvent

                let hasSetupCompleted () =
                    host.PublishedEvents
                    |> Seq.exists (function
                        | :? GameplayEvent as event -> event = SetupCompleted { GameId = command.GameId }
                        | _ -> false)

                waitFor hasSetupCompleted
                Expect.isTrue (hasSetupCompleted ()) "setup completion should be published to the bus"

                let status = host.Load command.GameId |> Option.map _.Status
                Expect.equal status (Some InPlay) "game should be in play after rondel setup"

            testCase "wires queries to store"
            <| fun _ ->
                let host = createGameplayHost ()
                let command = startGameCommand ()

                StartGame command |> host.Execute
                waitFor (fun () -> (host.Load command.GameId).IsSome)

                let result = host.QueryStatus { GameId = command.GameId }

                Expect.equal
                    result
                    (Some { GameId = command.GameId; InPlay = false; NumberOfPlayers = 2 })
                    "query should read the game status from the store"
        ]
