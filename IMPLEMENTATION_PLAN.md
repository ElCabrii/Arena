# ARENA Implementation Plan

## Current Status Snapshot

- Phase 1 is complete. `Arena.Core` and `Arena.Tests` cover bracket progression, role constraints, evolution replacement, and bet settlement.
- Phase 2 is complete for the single-machine flow. `Arena.App` now provides the Avalonia MVVM shell with Home, Host Lobby, Join Lobby, Bracket Overview, Spectator Panel, Evolution Phase, Final Podium, and Game History screens backed by in-memory services.
- Phase 3 is complete for the first combat vertical slice. `Arena.Combat` now provides the combat contracts, simulator, and fallback MonoGame DesktopGL round flow integrated through `CombatSessionService`.
- Phase 4 is complete. `Arena.Infrastructure` now owns the host-authoritative multiplayer session, replicated snapshots, team assignment, spectator betting, remote combat input, authoritative combat snapshot broadcasting, reconnect handling, host shutdown, and party queue foundations, all backed by multiplayer integration tests.
- Phases 5 and 6 are still ahead. Persistence, real history storage, broader content, and production hardening remain to be implemented.

## 1. Fixed Product Constraints

These constraints come directly from the existing project documentation and should not drift during implementation:

- Desktop client in C#.
- AvaloniaUI owns application shell, navigation, overlays, lobby flow, bracket flow, upgrade flow, spectator flow, and history screens.
- MonoGame owns real-time 2D combat rendering, combat simulation, hitboxes, animation timing, and moment-to-moment gameplay input.
- Tournament format is fixed to 8 teams, 16 players, and double elimination.
- Each bracket matchup is decided by exactly one combat round.
- Each team has exactly two players: one Melee and one Ranged.
- Every round is followed by an evolution phase where players replace their current ability and choose a persistent stat buff.
- Lobbies are host-created and joined through a 4-digit code.
- The host is authoritative for lobby state, bracket state, betting state, and combat outcomes.
- PostgreSQL stores users and tournament history, with JSON payloads used for flexible match and build data.

## 2. Open Decisions To Resolve Early

The GDD fixes the product shape, but several implementation details still need explicit decisions before deep feature work:

1. Networking stack for authoritative host multiplayer.
   Locked decision: use LiteNetLib for the first host-authoritative multiplayer milestone.
2. Avalonia and MonoGame embedding approach.
   Locked decision for the first combat milestone: use the fallback MonoGame DesktopGL window. Revisit embedded hosting after the multiplayer baseline is stable.
3. Combat ruleset depth for the first playable slice.
   Define movement, win conditions, health model, cooldown model, and starting ability set.
4. Betting economy rules.
   Starting spectator balance and betting-window timing still need to be defined.
   Locked decisions: use pooled payouts, allow all-in bets, and rank the bettor podium by ending tournament balance only.
5. Persistence boundaries.
   Decide what remains in-memory during development and what reaches PostgreSQL in the first backend milestone.
6. Pre-match party flow details.
   Locked decisions:
   - players are solo by default and can open a party or join one through a party code input
   - party codes are numeric only and fixed at 6 digits
   - solo queue pairing is FIFO only (no skill/MMR constraints)
   - role selection is not user-chosen; queued duos are assigned exactly one Melee and one Ranged randomly
   - if a party leader leaves, the party disbands immediately and a new party code is required for any new duo queue

## 3. Recommended Solution Structure

Create a single .NET solution with clear ownership boundaries:

- `Arena.App`
  Avalonia desktop app, navigation, view models, overlays, and shell composition.
- `Arena.Combat`
  MonoGame runtime, combat scene, entity simulation, animation timing, and input processing.
- `Arena.Core`
  Pure domain logic for tournaments, lobbies, roles, evolution phase, betting settlement, and history records.
- `Arena.Infrastructure`
  PostgreSQL persistence, serialization, networking adapters, and host/client transport implementations.
- `Arena.Tests`
  Unit tests for core rules and contract tests for infrastructure boundaries where appropriate.

This structure keeps the most volatile code at the edges and lets the core tournament rules be tested without UI or engine dependencies.

## 4. Implementation Order

### Phase 1: Foundation And Domain Modeling

Goal: establish the solution skeleton and lock the core rules as executable code.

Status: Complete.

Tasks:

1. Create the .NET solution and project layout.
2. Enable nullable reference types and central package management if needed.
3. Define the domain model in `Arena.Core`:
   - `UserProfile`
   - `Team`
   - `PlayerSlot`
   - `RoleType`
   - `Lobby`
   - `TournamentBracket`
   - `BracketMatch`
   - `RoundResult`
   - `EvolutionChoice`
   - `Bet`
   - `TournamentHistoryRecord`
4. Implement the bracket engine for 8-team double elimination.
5. Implement evolution phase rules and betting settlement rules.
6. Add unit tests first for bracket progression, elimination, role constraints, evolution replacement, and spectator payouts.

Deliverable:
The tournament can advance from lobby setup to final placements entirely through tested domain services.

### Phase 2: Avalonia Application Shell

Goal: make the non-combat flow real before combat integration.

Status: Complete for the local in-memory tournament flow.

Tasks:

1. Build the Avalonia application shell and navigation.
2. Add screens for:
   - Home
   - Host lobby
   - Join lobby
   - Bracket overview
   - Evolution phase
   - Spectator panel
   - Game history
   - Final podium
3. Bind the UI to in-memory application services backed by `Arena.Core`.
4. Use placeholder data and simulated round outcomes until combat is integrated.

Deliverable:
A user can move through the full tournament flow in a UI-driven mock mode.

Detailed plan:

1. Lock the UI architecture for this phase.
   - Convert `Arena.App` from a console entry point into a standard Avalonia desktop app.
   - Use MVVM throughout the app so the UI stays thin and the flow logic remains testable.
   - Use a `ContentControl` or `TransitioningContentControl` bound to a single `CurrentPage` view model for navigation, because the Phase 2 page set is fixed and does not require a heavier routing framework.
   - Keep `Arena.Core` as the source of truth for tournament rules; Phase 2 services should orchestrate flow rather than reimplement bracket or betting logic.

2. Establish the `Arena.App` project structure.
   - `App.axaml` and `Program.cs` for Avalonia startup and global resources.
   - `Views/` for screen XAML files and minimal code-behind.
   - `ViewModels/` for one view model per screen plus shell-level coordination.
   - `Services/` for in-memory application services and flow coordinators.
   - `Models/` only for lightweight UI state that should not live in `Arena.Core`.

3. Build the shell and navigation first.
   - Create a root `MainWindow` with a persistent application frame.
   - Add a shell view model that owns `CurrentPage`, top-level commands, and temporary session state.
   - Register data templates or a view locator so page view models resolve to their corresponding views automatically.
   - Add a simple transition between pages, but do not spend time on animation polish before the full flow works.

4. Introduce Phase 2 orchestration services.
   - `LobbySessionService`: manages the local host/join mock session, username, join code, teams, and spectators.
   - `TournamentFlowService`: creates a bracket from `Arena.Core`, advances matches, and exposes ready matches.
   - `MockRoundResolutionService`: produces simulated round winners until MonoGame integration exists.
   - `BettingSessionService`: tracks the tournament-local spectator balances, active bets, and settled results using the pooled payout model chosen for the product.
   - Keep all services in-memory for this phase; do not introduce PostgreSQL or network transport yet.

5. Implement screens in dependency order.
   - Home: username entry, new game, join game, game history, and exit.
   - Host lobby: show join code, registered teams, spectator count, and start-tournament action when 8 teams exist.
   - Join lobby: enter code, join as player or spectator, and validate mock admission flow.
   - Bracket overview: visualize the current winners/losers bracket and highlight the next ready match.
   - Spectator panel: display current most successful bettor, current tournament balance, active spectators, and the round bet entry form.
   - Evolution phase: collect each player's replacement ability and persistent stat buff after a match.
   - Final podium: render top 3 teams and top 3 bettors using final tournament balances.
   - Game history: for Phase 2, use static or in-memory sample records shaped like the eventual persisted payloads.

6. Define the minimum mock tournament flow.
   - A local host session can seed all 8 teams without networking.
   - Starting the tournament creates the bracket from `Arena.Core`.
   - Selecting a ready match transitions to a mock in-game/spectator state.
   - Round resolution is simulated by the app service rather than combat.
   - Every completed round forces the evolution phase before the next match can be resolved.
   - Betting opens before mock resolution, settles immediately after the result, and updates the bettor leaderboard.
   - Completing the grand finals transitions to the podium screen.

7. Keep the Phase 2 UI intentionally narrow.
   - Do not embed MonoGame yet.
   - Do not build real host/client synchronization yet.
   - Do not add database-backed history yet.
   - Do not overdesign reusable UI frameworks before the tournament flow is proven.

8. Validate Phase 2 in slices.
   - Add unit tests for the new app services where behavior is not purely visual.
   - Add a narrow smoke test checklist for manual flow validation: home -> lobby -> bracket -> bet -> resolve round -> evolution -> podium.
   - Keep the existing `Arena.Core` tests running as regression protection while the app layer is added.

9. Exit criteria for Phase 2.
   - A user can launch the Avalonia app and navigate through the planned screens without placeholder console entry points.
   - The app can run a full local tournament flow using `Arena.Core` plus simulated round outcomes.
   - Spectator betting uses tournament-local balances and pooled settlement in the UI flow.
   - Final player and bettor podium screens render from actual in-memory session state rather than hardcoded text.
   - The repo remains ready for Phase 3 combat integration without replacing the Phase 2 navigation or flow coordinator design.

### Phase 3: Combat Vertical Slice

Goal: integrate MonoGame with one working 2v2 combat round.

Status: Complete for the first fallback-window combat slice.

Tasks:

1. Set up MonoGame hosting with a minimal arena scene.
2. Implement player movement, basic attacks, health, round timer, and a single victory condition.
3. Create one starting ability for Melee and one for Ranged.
4. Define the match state contract between `Arena.App` and `Arena.Combat`.
5. Surface Avalonia overlays for timer, player status, and round result.

Deliverable:
One bracket match can be resolved by actual combat instead of simulation.

### Phase 4: Multiplayer And Host Authority

Goal: make the documented host-authoritative room model functional.

Status: Complete.

Implemented so far:

1. Added `IMultiplayerSessionTransport` plus in-memory and LiteNetLib transport implementations in `Arena.Infrastructure`.
2. Added `MultiplayerHostSessionCoordinator` and `MultiplayerClientSessionService` for room creation, join flow, replicated session snapshots, team assignment, betting, evolution submission, and combat input.
3. Extended `Arena.Combat` so the host can run authoritative combat with player-controlled fighters on either team while continuing to support the existing local fallback window.
4. Added host-owned combat pumping and snapshot publication so connected clients receive near-real-time combat state while the host remains the single authority for round outcomes.
5. Added `PartyQueueService` as the first pre-match queue/party service.
6. Expanded `MultiplayerSessionIntegrationTests` and `PartyQueueServiceTests` to cover reconnects, invalid-code handling, host shutdown, betting, combat synchronization, and evolution-gated bracket progression.

Tasks:

1. Implement the transport boundary, host session coordinator, and 4-digit room creation flow.
2. Implement client join, handshake, replicated state sync, and role assignment.
3. Send player input and UI commands to the host while broadcasting authoritative combat and tournament state back to clients.
4. Synchronize lobby, bracket, betting, and evolution updates across all participants.
5. Add failure handling for invalid join codes, disconnects, reconnect attempts, and host shutdown.

Deliverable:
Multiple users can participate in the same tournament session with the host as the authority.

Detailed plan:

1. Lock the networking scope before coding the transport.
   - The first multiplayer milestone should target host-created peer sessions on LAN or direct-connect rather than internet relay, NAT traversal, or public matchmaking.
   - The 4-digit code remains the room identity, and clients use a manually entered host endpoint (host/IP + port) with code validation on join.
   - Use LiteNetLib for this phase, but keep transport concerns behind `Arena.Infrastructure` interfaces so the app does not depend directly on the transport API.

2. Split authoritative host state from replicated client state.
   - The host process should own the authoritative `LobbySessionService`, `TournamentFlowService`, `BettingSessionService`, and combat execution path.
   - Clients should keep replicated read models for lobby, bracket, betting, and combat state instead of mutating shared domain services directly.
   - All state-changing actions must become explicit commands sent to the host: join lobby, claim team slot, start tournament, place bet, submit evolution, send combat input, create party, join party code, and queue party/solo.

3. Define the network protocol and message model up front.
   - Add a message envelope with session id, lobby code, participant id, sequence number, timestamp, and payload type.
   - Separate payloads into clear categories:
     - session handshake: connect, join, accept, reject, heartbeat, disconnect, reconnect
     - lobby commands and events: team registration, spectator join, readiness, host start
     - tournament events: bracket snapshot, ready match, round result, podium update
     - betting commands and events: place bet, close betting, settlement, leaderboard update
     - combat input and state: input frames from players, authoritative combat snapshots and round results from host
     - evolution commands and events: pending teams, submitted choices, phase completion
   - Keep these payloads versioned DTOs rather than sending `Arena.Core` entities directly over the wire.

4. Implement the host runtime first.
   - Create a host session coordinator in `Arena.Infrastructure` that listens for connections, validates join attempts, assigns participant roles, and broadcasts state updates.
   - Let the host own the lobby code lifecycle, participant roster, and in-memory connection table for this phase.
   - Reuse the existing local services on the host and treat incoming client messages as commands against those services.

5. Implement the client runtime second.
   - Add a client session service that connects, completes the handshake, receives a full host snapshot, and drives the existing Avalonia screens from replicated state.
   - Keep the UI locally responsive for input forms, but do not let clients decide authoritative outcomes for lobby, betting, bracket, or combat.
   - Add a full-state resync path so reconnecting or newly joined clients can rebuild the current session state from the host snapshot.

6. Synchronize the non-combat tournament flow before deep combat networking.
   - Broadcast lobby updates whenever teams, spectators, or readiness state change.
   - When the host starts the tournament, send the full bracket snapshot and the current ready-match state to all participants.
   - After every resolved round, broadcast the result, updated standings, pending evolution teams, and the next ready match.
   - Spectators should receive the same bracket and betting state as players, but without control permissions for combat or team-only actions.

7. Integrate host-authoritative combat on top of the current Phase 3 slice.
   - Extend the current `Arena.Combat` contract so the host can accept remote input for participating players and emit authoritative combat snapshots at a fixed cadence.
   - Only the host should run the authoritative combat simulation and decide the final round result.
   - Clients should send input frames and render the replicated combat state they receive from the host.
   - Client-side prediction, rollback, and reconciliation should stay out of scope for the first multiplayer milestone.
   - If mirrored combat rendering is too unstable at first, keep the host-run combat window authoritative and let remote participants observe synchronized read-only combat state until client rendering is solid.

8. Define disconnection and failure policies before wiring the UI.
   - Invalid join codes should be rejected before a participant enters the replicated session.
   - Spectator disconnects during lobby setup may vacate the participant slot, but player slots should stay reserved and not be released automatically.
   - A disconnected player can reconnect at any time while the tournament is still running.
   - On reconnect, if the player's team is still alive and currently in an active round, reconnect as spectator for the remainder of that round and restore player control on that team's next round.
   - On reconnect, if the player's team is eliminated, reconnect as spectator only.
   - Host shutdown should close the session for all clients and return them to a safe screen with a clear reason.

9. Keep the first multiplayer milestone intentionally narrow.
   - Do not add dedicated servers, public matchmaking, or relay infrastructure in this phase.
   - Do not add persistence-backed session recovery in this phase.
   - Do not mix persistence work into the transport layer; PostgreSQL remains a later milestone.
   - Do not overdesign combat netcode features like rollback before the host-authoritative baseline is proven.

10. Validate Phase 4 in slices.
    - Add transport-level smoke tests for create, join, leave, heartbeat, and reconnect.
    - Add host integration tests that cover command handling, state mutation, and outbound snapshot broadcasting.
    - Add combat sync tests for input ordering, snapshot application, and winner consistency.
    - Use a manual smoke checklist that covers host create -> remote join -> team assignment -> betting -> combat -> evolution -> podium.

11. Exit criteria for Phase 4.
    - A host can create a room and remote users can join through the documented flow.
    - The host is the only authority for lobby, bracket, betting, and combat outcomes.
    - Remote players can send controls that affect the host-run combat round.
    - Spectators receive near-real-time bracket, betting, and combat state updates.
    - Disconnect, reconnect, invalid-code, and host-shutdown paths behave predictably.
    - The existing single-machine flow still works when networking is disabled.

### Phase 5: Persistence And History

Goal: persist user and tournament outcomes cleanly.

Status: Not started.

Tasks:

1. Add PostgreSQL schema and migrations.
2. Persist users, tournament summaries, and JSON match payloads.
3. Implement the game history screen against real stored data.
4. Persist spectator betting results and podium standings.

Deliverable:
Completed tournaments can be reviewed from stored history instead of temporary session data.

### Phase 6: Content Expansion And Hardening

Goal: move from a technical prototype to a playable tournament game.

Status: Not started.

Tasks:

1. Add more abilities and stat buffs per role.
2. Improve combat feel, hit feedback, animation timing, and balance.
3. Add spectator UX polish and betting lock timers.
4. Add diagnostics, structured logging, and resilience around networking and persistence.
5. Expand automated tests around edge cases and regression-prone flows.

Deliverable:
A stable end-to-end tournament experience aligned with the GDD.

## 5. Immediate Backlog

These are the next tasks worth doing in the repository:

1. Start Phase 5 persistence work: PostgreSQL schema, migrations, and persisted tournament history.
2. Replace the in-memory history screen data with real stored tournament summaries and match payloads.
3. Persist spectator betting outcomes and final podium results alongside tournament history.
4. Reassess embedded MonoGame hosting now that the fallback-window multiplayer baseline is stable.
5. Expand Phase 6 combat content, balance, and spectator UX after persistence is in place.

## 6. Status Of The First Playable Milestone

The first local playable milestone is effectively complete. The current codebase satisfies the original milestone in single-machine mode:

1. A host can create a local tournament session.
2. Eight teams can be seeded into a double-elimination bracket.
3. Matches can be advanced through the current flow, including the fallback combat slice.
4. Every completed round triggers the evolution phase.
5. Final placements and a bettor leaderboard can be produced.
6. Core tournament rules and the current app/combat slices are covered by automated tests.

The remaining gap between the first playable build and the next milestone is Phase 4 multiplayer completion, not local tournament flow.

## 7. Recommended Next Step

Move into Phase 5. The multiplayer session model and host-authoritative contracts are now stable enough to persist, so the next work should focus on PostgreSQL-backed tournament history, betting results, and the game history screen.