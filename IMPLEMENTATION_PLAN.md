# ARENA Implementation Plan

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
   Options to evaluate: LiteNetLib, ENet bindings, or a custom TCP/UDP layer.
2. Avalonia and MonoGame embedding approach.
   Confirm whether embedded hosting is stable enough on the target platforms or whether the fallback borderless MonoGame window should be the first milestone.
3. Combat ruleset depth for the first playable slice.
   Define movement, win conditions, health model, cooldown model, and starting ability set.
4. Betting economy rules.
   Define starting spectator balance, betting windows, payout model, and tie-breaking for the podium.
5. Persistence boundaries.
   Decide what remains in-memory during development and what reaches PostgreSQL in the first backend milestone.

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

### Phase 3: Combat Vertical Slice

Goal: integrate MonoGame with one working 2v2 combat round.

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

Tasks:

1. Implement host lobby creation and 4-digit join code generation.
2. Implement client join flow and state synchronization.
3. Send player inputs to the host and broadcast authoritative state back to clients.
4. Synchronize bracket updates, betting state, and evolution choices.
5. Add failure handling for disconnects, invalid join codes, and host shutdown.

Deliverable:
Multiple users can participate in the same tournament session with the host as the authority.

### Phase 5: Persistence And History

Goal: persist user and tournament outcomes cleanly.

Tasks:

1. Add PostgreSQL schema and migrations.
2. Persist users, tournament summaries, and JSON match payloads.
3. Implement the game history screen against real stored data.
4. Persist spectator betting results and podium standings.

Deliverable:
Completed tournaments can be reviewed from stored history instead of temporary session data.

### Phase 6: Content Expansion And Hardening

Goal: move from a technical prototype to a playable tournament game.

Tasks:

1. Add more abilities and stat buffs per role.
2. Improve combat feel, hit feedback, animation timing, and balance.
3. Add spectator UX polish and betting lock timers.
4. Add diagnostics, structured logging, and resilience around networking and persistence.
5. Expand automated tests around edge cases and regression-prone flows.

Deliverable:
A stable end-to-end tournament experience aligned with the GDD.

## 5. Immediate Backlog

These are the first tasks worth doing in the repository:

1. Create the .NET solution and the five initial projects.
2. Implement the first `Arena.Core` models and services.
3. Write tests for bracket generation and advancement.
4. Add a basic Avalonia shell with Home, Lobby, and Bracket screens.
5. Decide the networking library before starting multiplayer implementation.
6. Decide whether embedded MonoGame or the fallback window is the first combat milestone.

## 6. Definition Of The First Playable Milestone

The first milestone should be considered successful when all of the following are true:

1. A host can create a local tournament session.
2. Eight teams can be seeded into a double-elimination bracket.
3. Matches can be advanced through a controlled flow, even if combat is still simulated.
4. Every completed round triggers the evolution phase.
5. Final placements and a bettor leaderboard can be produced.
6. Core tournament rules are covered by automated tests.

## 7. Recommended Next Step

Start with `Arena.Core` and `Arena.Tests` before UI or engine work. The bracket, evolution, and betting logic are the highest-value stable rules in the product, and validating them early reduces rework across Avalonia, MonoGame, networking, and persistence.