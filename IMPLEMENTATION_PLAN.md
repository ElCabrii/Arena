# ARENA Implementation Plan

## 0. Current Status Snapshot (2026-04-23)

Completed work:

- Phase 1 core domain is implemented in `Arena.Core` with bracket, evolution, betting, and tournament history models/services.
- Phase 2 Avalonia shell is implemented in `Arena.App` with Home, Host Lobby, Join Lobby, Bracket, Evolution, Spectator, History, Combat Round, and Podium flows.
- Phase 3 combat vertical slice is implemented in `Arena.Combat` with a MonoGame round runner, deterministic simulator, and `Arena.App` integration through `CombatSessionService`.
- Phase 4 host-authoritative scope is implemented in `Arena.Infrastructure.Multiplayer`, including team assignment, betting commands, evolution submission, combat input replication, in-memory transport flow, and LiteNetLib transport join/resync path.
- Automated test coverage exists for core/app/combat/multiplayer scenarios in `Arena.Tests` (validated on 2026-04-23: 30 passed, 0 failed).

Remaining work (highest priority):

1. Implement PostgreSQL persistence (schema, migrations, tournament history, bettor results).
2. Move game history screen from in-memory/demo records to persisted queries.
3. Add diagnostics and structured logging around multiplayer session lifecycle and transport failures.
4. Expand content, balance, and spectator UX polish.
5. Harden reliability with deeper regression coverage and failure-injection tests.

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

## 2. Decision Tracking

The original open decisions are tracked here with current status:

1. Networking stack for authoritative host multiplayer.
   Status: resolved. LiteNetLib is selected and a transport scaffold is implemented for the first host-authoritative milestone.
2. Avalonia and MonoGame embedding approach.
   Status: partially resolved. Current combat runs in a dedicated MonoGame window via `CombatMatchRunner`; embedded hosting validation is still pending.
3. Combat ruleset depth for the first playable slice.
   Status: baseline resolved. Movement, attacks, health, cooldowns, round timer, and winner logic are implemented; deeper balancing/content remains in Phase 6.
4. Betting economy rules.
   Status: mostly resolved. Pooled payouts, all-in bets, and podium ranking by ending balance are implemented; multiplayer baseline currently uses a starting spectator balance of 1000. Betting-window timing for fully networked rounds still needs finalization.
5. Persistence boundaries.
   Status: resolved for current milestones. Development remains in-memory and PostgreSQL work is intentionally deferred to Phase 5.
6. Pre-match party flow details.
   Status: resolved and implemented in `PartyQueueService` with tests for party code format, FIFO solo pairing, role constraints, and leader-leave disband behavior.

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

Status: completed.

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

Status: completed for single-machine local flow.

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

Status: completed for local host-run combat.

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

Status: completed for the Phase 4 milestone scope.

Tasks:

1. Implement the transport boundary, host session coordinator, and 4-digit room creation flow.
2. Implement client join, handshake, replicated state sync, and role assignment.
3. Send player input and UI commands to the host while broadcasting authoritative combat and tournament state back to clients.
4. Synchronize lobby, bracket, betting, and evolution updates across all participants.
5. Add failure handling for invalid join codes, disconnects, reconnect attempts, and host shutdown.

Deliverable:
Multiple users can participate in the same tournament session with the host as the authority.

Implemented in this milestone:

- `IMultiplayerSessionTransport`, `InMemoryMultiplayerSessionTransport`, and `LiteNetLibMultiplayerSessionTransport` exist behind an infrastructure boundary.
- `MultiplayerHostSessionCoordinator` implements host authority, join/reconnect handling, room code validation, role transitions, and snapshot publication.
- `MultiplayerClientSessionService` provides join, heartbeat, command sending, and snapshot/session-closed event handling.
- `SessionEnvelope` and typed payloads now include team assignment, betting, evolution submission, and combat input/state flow.
- `PartyQueueService` implements locked party rules (6-digit numeric party codes, FIFO solo pairing, random one-melee/one-ranged assignment, disband on leader leave).
- Integration and unit tests now include full remote in-memory tournament round flow and LiteNetLib transport join/resync coverage.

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

Status: complete.

Tasks:

1. Add PostgreSQL schema and migrations.
2. Persist users, tournament summaries, and JSON match payloads.
3. Implement the game history screen against real stored data.
4. Persist spectator betting results and podium standings.

Current Phase 5 progress:

- Added PostgreSQL-ready history repository implementations with in-memory fallback.
- Added migration scripts for `tournament_history`, `tournament_match_history`, and `tournament_bettor_standings`.
- Persisted tournament summary rows plus normalized bracket match and bettor standing detail records.
- Wired tournament completion flow to save summary/detail history records through repository APIs.
- Added user persistence (`users`, `tournament_users`) plus repository APIs for user upsert and tournament-user mapping.
- Added JSON match payload persistence for each bracket match row.
- Updated history screen loading to read persisted match details, bettor standings, and participant users from repository queries.
- Added PostgreSQL integration tests (environment-gated via `ARENA_POSTGRES_TEST_CONNECTION`) for summary/detail/user round trips.

Deliverable:
Completed tournaments can be reviewed from stored history instead of temporary session data.

### Phase 6: Content Expansion And Hardening

Goal: move from a technical prototype to a playable tournament game.

Status: not started.

Tasks:

1. Add more abilities and stat buffs per role.
2. Improve combat feel, hit feedback, animation timing, and balance.
3. Add spectator UX polish and betting lock timers.
4. Add diagnostics, structured logging, and resilience around networking and persistence.
5. Expand automated tests around edge cases and regression-prone flows.

Deliverable:
A stable end-to-end tournament experience aligned with the GDD.

## 5. Immediate Backlog

These are the next highest-value tasks in the repository:

1. Start Phase 5 with PostgreSQL schema and migration baseline for users, tournaments, and match payload JSON.
2. Introduce persistence interfaces/repositories in `Arena.Infrastructure` and wire them into history retrieval flows.
3. Persist spectator betting outcomes and podium standings per tournament.
4. Add migration/test fixtures for persistence-backed integration tests.
5. Keep multiplayer reliability improving (disconnect/reconnect jitter, host shutdown messaging, transport timeout diagnostics).

## 6. Status Of The First Playable Milestone

The first local playable milestone is effectively complete. The current codebase satisfies the original milestone in single-machine mode:

1. A host can create a local tournament session.
2. Eight teams can be seeded into a double-elimination bracket.
3. Matches can be advanced through the current flow, including the fallback combat slice.
4. Every completed round triggers the evolution phase.
5. Final placements and a bettor leaderboard can be produced.
6. Core tournament rules are covered by automated tests.

Status update:
This milestone is achieved for both single-machine flow and Phase 4 host-authoritative multiplayer baseline.

## 7. Recommended Next Step

Begin Phase 6 content expansion and hardening work while keeping Phase 5 integration tests in CI environments that provide PostgreSQL.