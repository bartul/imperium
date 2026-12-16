module Imperium.UnitTests.TerminalDirectCommitTests

open System.Collections.Generic
open Expecto
open Imperium.Terminal

// ──────────────────────────────────────────────────────────────────────────
// Tests
// ──────────────────────────────────────────────────────────────────────────

[<Tests>]
let tests =
    testList
        "Terminal.DirectCommit"
        [
            testCase "saves state, then publishes events, then dispatches commands"
            <| fun _ ->
                let log = List<string>()

                let save state =
                    async {
                        log.Add $"save {state}"
                        return Ok()
                    }

                let publish event = async { log.Add $"publish {event}" }

                let dispatch command =
                    async {
                        log.Add $"dispatch {command}"
                        return Ok()
                    }

                DirectCommit.create save publish dispatch (Some "state") [ "first"; "second" ] [ 1; 2 ]
                |> Async.RunSynchronously

                Expect.sequenceEqual
                    log
                    [ "save state"; "publish first"; "publish second"; "dispatch 1"; "dispatch 2" ]
                    "commit ordering"
        ]
