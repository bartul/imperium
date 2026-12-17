namespace Imperium.Terminal.Rondel

open Imperium.Accounting
open Imperium.Primitives
open Imperium.Rondel
open Imperium.Terminal
open Imperium.Terminal.Shell

// ──────────────────────────────────────────────────────────────────────────
// Types
// ──────────────────────────────────────────────────────────────────────────

/// Thunk for dispatching commands to Accounting - resolves at call time to break circular deps
type DispatchToAccounting = unit -> AccountingCommand -> Async<Result<unit, string>>

/// Host for Rondel bounded context with MailboxProcessor serialization
type RondelHost =
    {
        /// Enqueues a command for serialized processing. Returns immediately after
        /// the command enters the mailbox queue (enqueue acknowledgment only).
        /// Does not await processing completion. Processing errors are reported
        /// via SystemNotification on the bus.
        Execute: RondelCommand -> Async<unit>
        /// Queries bypass mailbox, read directly from the store
        QueryPositions: GetNationPositionsQuery -> Async<RondelPositionsView option>
        /// Queries bypass mailbox, read directly from the store
        QueryOverview: GetRondelOverviewQuery -> Async<RondelView option>
    }

module RondelHost =
    // ──────────────────────────────────────────────────────────────────────────
    // Internal Types
    // ──────────────────────────────────────────────────────────────────────────

    type private HostMessage =
        | Command of RondelCommand
        | InboundEvent of RondelInboundEvent

    // ──────────────────────────────────────────────────────────────────────────
    // Helpers
    // ──────────────────────────────────────────────────────────────────────────

    let private toAccountingCommand (outbound: RondelOutboundCommand) : AccountingCommand =
        match outbound with
        | ChargeMovement cmd ->
            ChargeNationForRondelMovement
                {
                    GameId = cmd.GameId
                    Nation = cmd.Nation
                    Amount = cmd.Amount
                    BillingId = Id(RondelBillingId.value cmd.BillingId)
                }
        | VoidCharge cmd ->
            VoidRondelCharge { GameId = cmd.GameId; BillingId = Id(RondelBillingId.value cmd.BillingId) }

    let private toInboundEvent (evt: AccountingEvent) : RondelInboundEvent =
        match evt with
        | RondelInvoicePaid e -> InvoicePaid { GameId = e.GameId; BillingId = RondelBillingId.ofId e.BillingId }
        | RondelInvoicePaymentFailed e ->
            InvoicePaymentFailed { GameId = e.GameId; BillingId = RondelBillingId.ofId e.BillingId }

    let private describeHostMessage =
        function
        | Command(SetToStartingPositions _) -> "SetToStartingPositions"
        | Command(Move _) -> "Move"
        | InboundEvent(InvoicePaid _) -> "InvoicePaid"
        | InboundEvent(InvoicePaymentFailed _) -> "InvoicePaymentFailed"

    // ──────────────────────────────────────────────────────────────────────────
    // Factory
    // ──────────────────────────────────────────────────────────────────────────

    /// Creates a new RondelHost with MailboxProcessor serialization
    let create (store: RondelStore) (bus: IBus) (dispatchToAccounting: DispatchToAccounting) : RondelHost =
        let onMailboxError (msg: HostMessage) (ex: exn) : Async<unit> =
            let severity =
                match msg with
                | Command _ -> NotificationSeverity.Error
                | InboundEvent _ -> NotificationSeverity.Warning

            let notification: SystemNotification =
                {
                    Severity = severity
                    Source = NotificationSource.RondelHost
                    Message = $"Failed processing {describeHostMessage msg}: {ex.Message}"
                }

            bus.Publish notification

        let dispatch (outbound: RondelOutboundCommand) =
            toAccountingCommand outbound |> dispatchToAccounting ()

        let deps: RondelDependencies =
            { Load = store.Load; Commit = RondelDirectCommit.create store.Save bus.Publish dispatch }

        let processMessage =
            function
            | Command cmd -> Rondel.execute deps cmd
            | InboundEvent evt -> Rondel.handle deps evt

        let mailbox = SupervisedMailbox.start processMessage onMailboxError

        // Subscribe to Accounting events and convert to Rondel inbound events
        bus.Subscribe<AccountingEvent>(fun evt -> async { toInboundEvent evt |> InboundEvent |> mailbox.Post })

        let queryDeps: RondelQueryDependencies = { Load = store.Load }

        {
            Execute = fun cmd -> async { Command cmd |> mailbox.Post }
            QueryPositions = fun query -> Rondel.getNationPositions queryDeps query
            QueryOverview = fun query -> Rondel.getRondelOverview queryDeps query
        }
