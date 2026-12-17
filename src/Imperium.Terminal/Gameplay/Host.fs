namespace Imperium.Terminal.Gameplay

open Imperium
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

    type private HostMessage =
        | Command of GameplayCommand
        | InboundEvent of GameplayInboundEvent

    // ──────────────────────────────────────────────────────────────────────────
    // Helpers
    // ──────────────────────────────────────────────────────────────────────────

    let private toRondelCommand (outbound: GameplayOutboundCommand) : RondelCommand =
        match outbound with
        | SetRondelToStartingPositions cmd ->
            SetToStartingPositions
                { GameId = Id(GameId.value cmd.GameId); Nations = cmd.Nations |> Set.map NationId.toString }

    /// Converts Rondel events Gameplay cares about; returns None for events Gameplay ignores.
    let private toInboundEvent (evt: RondelEvent) : Result<GameplayInboundEvent, string> option =
        match evt with
        | PositionedAtStart e ->
            let contractEvent: Contract.Rondel.PositionedAtStart =
                { GameId = Id.value e.GameId }

            RondelPositionedAtStartInboundEvent.fromContract contractEvent
            |> Result.map RondelPositionedAtStart
            |> Some
        | ActionDetermined _
        | MoveToActionSpaceRejected _ -> None

    let private describeHostMessage =
        function
        | Command(StartGame _) -> "StartGame"
        | InboundEvent(RondelPositionedAtStart _) -> "RondelPositionedAtStart"

    // ──────────────────────────────────────────────────────────────────────────
    // Factory
    // ──────────────────────────────────────────────────────────────────────────

    /// Creates a new GameplayHost with MailboxProcessor serialization
    let create (store: GameplayStore) (bus: IBus) (dispatchToRondel: DispatchToRondel) : GameplayHost =
        let notify severity message =
            let notification: SystemNotification =
                { Severity = severity; Source = NotificationSource.GameplayHost; Message = message }

            bus.Publish notification

        let onMailboxError msg (ex: exn) =
            let severity =
                match msg with
                | Command _ -> NotificationSeverity.Error
                | InboundEvent _ -> NotificationSeverity.Warning

            notify severity $"Failed processing {describeHostMessage msg}: {ex.Message}"

        let dispatch outbound =
            toRondelCommand outbound |> dispatchToRondel ()

        let deps: GameplayDependencies =
            { Load = store.Load; Commit = GameplayDirectCommit.create store.Save bus.Publish dispatch }

        let processMessage =
            function
            | Command cmd -> Gameplay.execute deps cmd
            | InboundEvent evt -> Gameplay.handle deps evt

        let mailbox = SupervisedMailbox.start processMessage onMailboxError

        // Subscribe to Rondel events and convert the relevant ones to Gameplay inbound events
        bus.Subscribe<RondelEvent>(fun evt ->
            async {
                match toInboundEvent evt with
                | Some(Ok inbound) -> InboundEvent inbound |> mailbox.Post
                | Some(Result.Error error) -> do! notify NotificationSeverity.Warning $"Ignored Rondel event: {error}"
                | None -> ()
            })

        let queryDeps: GameplayQueryDependencies =
            {
                LoadStatus =
                    fun gameId ->
                        async {
                            let! state = store.Load gameId
                            return state |> Option.map GameplayStatusProjection.fromState
                        }
            }

        {
            Execute = fun cmd -> async { Command cmd |> mailbox.Post }
            QueryStatus = Gameplay.getGameplayStatus queryDeps
        }
