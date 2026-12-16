namespace Imperium.Terminal.Gameplay

open Imperium.Gameplay
open Imperium.Primitives
open Imperium.Rondel
open Imperium.Terminal
open Imperium.Terminal.Shell

// ──────────────────────────────────────────────────────────────────────────
// Types
// ──────────────────────────────────────────────────────────────────────────

/// Thunk for dispatching commands to Rondel - resolves at call time to break circular deps
type DispatchToRondel = unit -> RondelCommand -> Async<Result<unit, string>>

/// Host for Gameplay bounded context with MailboxProcessor serialization
type GameplayHost =
    {
        /// Enqueues a command for serialized processing. Returns immediately after
        /// the command enters the mailbox queue (enqueue acknowledgment only).
        /// Does not await processing completion. Processing errors are reported
        /// via SystemNotification on the bus.
        Execute: GameplayCommand -> Async<unit>
        /// Queries bypass mailbox, read directly from the store
        QueryStatus: GetGameplayStatusQuery -> Async<GameplayStatusView option>
    }

module GameplayHost =
    // ──────────────────────────────────────────────────────────────────────────
    // Internal Types
    // ──────────────────────────────────────────────────────────────────────────

    type private HostMessage = Command of GameplayCommand

    // ──────────────────────────────────────────────────────────────────────────
    // Helpers
    // ──────────────────────────────────────────────────────────────────────────

    let private toRondelCommand (outbound: GameplayOutboundCommand) : RondelCommand =
        match outbound with
        | SetRondelToStartingPositions cmd ->
            SetToStartingPositions
                { GameId = Id(GameId.value cmd.GameId); Nations = cmd.Nations |> Set.map NationId.toString }

    let private describeHostMessage =
        function
        | Command(StartGame _) -> "StartGame"

    // ──────────────────────────────────────────────────────────────────────────
    // Factory
    // ──────────────────────────────────────────────────────────────────────────

    /// Creates a new GameplayHost with MailboxProcessor serialization
    let create (store: GameplayStore) (bus: IBus) (dispatchToRondel: DispatchToRondel) : GameplayHost =
        let onMailboxError msg (ex: exn) =
            let notification: SystemNotification =
                {
                    Severity = NotificationSeverity.Error
                    Source = NotificationSource.GameplayHost
                    Message = $"Failed processing {describeHostMessage msg}: {ex.Message}"
                }

            bus.Publish notification

        let dispatch outbound =
            toRondelCommand outbound |> dispatchToRondel ()

        let deps: GameplayDependencies =
            { Load = store.Load; Commit = GameplayDirectCommit.create store.Save bus.Publish dispatch }

        let processMessage =
            function
            | Command cmd -> Gameplay.execute deps cmd

        let mailbox = SupervisedMailbox.start processMessage onMailboxError

        {
            Execute = fun cmd -> async { Command cmd |> mailbox.Post }
            QueryStatus = fun _ -> failwith "Not implemented."
        }
