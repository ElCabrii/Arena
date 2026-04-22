# Game Design Document: ARENA

## 1. Executive Summary

**Arena** is a competitive 2D multiplayer combat game built around a tournament framework. The core experience features intense 2v2 tactical battles structured in a double-elimination bracket system, drawing inspiration from modern esports tournament formats (like the LEC). Each bracket matchup is resolved by a single decisive combat round. The game places a strong emphasis on evolving team composition, role strategy (Melee vs. Ranged combo), and an integrated spectator/betting experience that engages non-playing participants.

**Core Pillars:**
- **Dynamic Team Synergy:** 2v2 combat requiring mastery of distinct Melee and Ranged roles.
- **Evolving Builds:** Players swap powers and choose stat buffs after every round to counter opponents.
- **High-Stakes Brackets:** An 8-team, double-elimination format ensures fair but structured progression.
- **Interactive Spectation:** A meta-game where spectators place bets on rounds, competing on a leaderboard for prestige.

---

## 2. Gameplay Mechanics

### 2.1 Core Loop (Tournament Flow)
1. **Lobby Creation / Join:** Players and spectators gather in a host-created room via a 4-digit code.
2. **Bracket Generation:** The system seeds the 8 teams (16 players total).
3. **Drafting / Initial Setup:** Players select roles (Melee or Ranged) within their 2-person team.
4. **Combat Resolution:** Each bracket matchup is a single 2v2 combat round played in a full-screen 2D combat arena.
5. **Post-Round Evolution:** Winners and losers proceed to the upgrade phase to swap powers and select buffs.
6. **Progression:** The bracket updates, moving players toward the finals or into the lower/loser bracket.
7. **Resolution:** A final podium celebrates the top 3 teams and the top 3 spectators/bettors.

### 2.2 Roles and Combat Attributes

Teams consist of exactly two players, strictly adhering to role constraints to enforce strategic teamwork:
*   **Melee Role**
    *   **Initial State:** Starts with one unique Melee power.
    *   **Playstyle:** Close-quarters engagement, tanking, or burst damage.
*   **Ranged Role**
    *   **Initial State:** Starts with one unique Ranged power.
    *   **Playstyle:** Sustained damage, crowd control, or support.

### 2.3 Post-Round Upgrades (The Evolution Phase)
To keep combat dynamic and allow for counter-play after every round (regardless of win/loss), players enter an upgrade screen:
1.  **Ability Swap:** Players choose a new power to *replace* their current one. This forces adaptation rather than infinite scaling of buttons.
2.  **Stat Buffs:** Players select a passive stat bonus (e.g., Health, Move Speed, Damage output) to permanently augment their character for the remainder of the tournament.

---

## 3. Tournament System

### 3.1 Bracket Structure
*   **Size:** 8 Teams (16 Players total per lobby).
*   **Format:** Double Elimination (modeled after LEC Winter Split 2026).
    *   **Winner's Bracket:** Teams that have not lost a match.
    *   **Loser's Bracket:** Teams that suffer one defeat drop here. A fair chance at recovery. A second loss means elimination.
*   **Match Resolution:** Every bracket matchup is decided by one combat round; there are no best-of series in the bracket.
*   **Grand Finals:** Usually involves the Winner of the Winner's Bracket versus the Winner of the Loser's Bracket.

### 3.2 Post-Game Recognition
At the conclusion of the tournament, a dedicated screen displays:
*   **Player Podium:** Top 3 teams (Finalists of the winner bracket, plus the winner of the loser bracket).
*   **Spectator Podium:** Top 3 bettors based on their ending tournament balance for that event.

---

## 4. Meta-Game: Spectators & Betting

Spectators are highly engaged participants, interacting with the system while matches occur.

### 4.1 Spectator Mode UI
When users are observing a match, the interface displays:
*   **Main View:** The real-time 2D combat.
*   **Left Drawer (Tabs):**
    *   **Bet:** Interface to wager on the current round's outcome.
    *   **Spectators:** A list of all users currently watching.
*   **Top Drawer:**
    *   *Right:* The user's own profile / Username.
    *   *Left:* Display of the *Current Most Successful Bettor* (Leader of the meta-game).

### 4.2 Betting Rules
*   **Bet Type:** Spectators bet on the winner of the current round only.
*   **Economy Scope:** Betting uses a tournament-local virtual balance rather than a persistent currency economy.
*   **Payout Model:** Winning spectators are paid from the losing side's pool. For a winning bet with stake $s$, total winning stake $W$, and total losing stake $L$, the payout is $s + \lfloor s / W \times L \rfloor$.
*   **Risk Profile:** Spectators may wager any amount up to their full current tournament balance, including all-in bets.
*   **Podium Basis:** The spectator podium is ranked only by ending tournament balance for that tournament.

---

## 5. User Interface & Flow

### 5.1 Home Screen
*   **Username Field:** Identifier used in lobbies, leaderboards, and game history.
*   **New Game:** Acts as the host, generates a 4-digit code, and creates the lobby infrastructure.
*   **Join Game:** Input field for the 4-digit code to enter a lobby.
*   **Game History:** Navigation to view past match results.
*   **Exit:** Safely close the application.

### 5.2 Game History
*   **Data Source:** Reads JSON records of past tournaments.
*   **Display:** Granular details on teams, final placements, and potentially the builds/power swaps used.

### 5.3 In-Game Screen
*   **Embedded Full Screen Combat:** MonoGame renders the 2D arena inside an Avalonia-hosted surface, allowing immersive combat while preserving the ability to show Avalonia HUD overlays (timers, betting prompts, and round state).

---

## 6. Technical Architecture

### 6.1 Frontend / Desktop Client
*   **Framework:** C# Desktop using **AvaloniaUI**. Chosen for modern, cross-platform capabilities.

### 6.2 2D Game Engine Integration
*   **Chosen Engine:** **MonoGame (C#)**, embedded directly inside the AvaloniaUI desktop client.
*   **Integration Model:** Avalonia acts as the application shell (home, lobby, bracket, upgrade screens, spectator drawers), while a dedicated embedded rendering surface hosts the MonoGame combat loop.
*   **Responsibility Split:**
    *   **AvaloniaUI:** Navigation, overlays, tournament panels, betting UI, and non-combat workflows.
    *   **MonoGame:** Real-time 2D rendering, combat simulation, hitboxes, animation timing, and moment-to-moment input handling.
*   **Synchronization:** Shared C# services coordinate match state so Avalonia overlays and MonoGame gameplay remain in sync during each round.
*   **Fallback Strategy:** If an OS-specific embedding constraint appears, the Avalonia host can launch a controlled borderless MonoGame combat window while retaining the same tournament flow.

### 6.3 Backend & Database
*   **Database:** PostgreSQL.
*   **Data Models Required:**
    *   `Users` (Profiles, overall bettor score, match history links).
    *   `Matches/Tournaments` (ID, JSON payload of stats, Placements).
*   The game history utilizes JSON structures for flexible storage of match metrics, roles, and upgrade paths.

### 6.4 Networking & Match Authority
*   **Lobby Model:** Multiplayer sessions are hosted through a host-created room identified by a 4-digit code.
*   **Authority Model:** The host is authoritative for lobby state, bracket progression, betting state, and combat outcomes.
*   **Client Role:** Joining clients submit player input and UI actions, while the host validates and broadcasts the resulting state to all participants.
