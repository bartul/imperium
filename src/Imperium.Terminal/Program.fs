module Imperium.Terminal.Program

#nowarn "40" // Recursive object references checked at runtime (intentional lazy pattern)

open Imperium.Terminal
open Imperium.Terminal.Gameplay
open Imperium.Terminal.Rondel
open Imperium.Terminal.Accounting
open Imperium.Terminal.Shell

// ──────────────────────────────────────────────────────────────────────────
// Composition Root
// ──────────────────────────────────────────────────────────────────────────

let private createHosts () =
    let bus = Bus.create ()
    let gameplayStore = InMemoryGameplayStore.create ()
    let rondelStore = InMemoryRondelStore.create ()

    let rec gameplayHost: Lazy<GameplayHost> =
        lazy
            (GameplayHost.create gameplayStore bus (fun () cmd ->
                async {
                    do! rondelHost.Value.Execute cmd
                    return Ok()
                }))

    and rondelHost: Lazy<RondelHost> =
        lazy
            (RondelHost.create rondelStore bus (fun () cmd ->
                async {
                    do! accountingHost.Value.Execute cmd
                    return Ok()
                }))

    and accountingHost: Lazy<AccountingHost> = lazy (AccountingHost.create bus)

    // Force initialization to fail fast on configuration errors
    let gameplay = gameplayHost.Force()
    let rondel = rondelHost.Force()
    let accounting = accountingHost.Force()

    gameplay, rondel, accounting, bus

// ──────────────────────────────────────────────────────────────────────────
// Entry Point
// ──────────────────────────────────────────────────────────────────────────

[<EntryPoint>]
let main _ =
    let gameplayHost, rondelHost, accountingHost, bus = createHosts ()
    App.run gameplayHost rondelHost accountingHost bus
    0
