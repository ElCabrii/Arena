# ARENA Copilot Instructions

## Rules
1. **Adhere to the GDD**: All code and design decisions must align with the specifications outlined in `GDD.md`. This includes gameplay mechanics, tournament structure, roles, and meta-game features.
2. **Keep the codebase organized**: Follow standard C# project structure and naming conventions. Separate concerns clearly between UI (Avalonia), game logic (MonoGame), and shared services.
3. **Document your code**: Use XML comments for public methods and classes, and inline comments for complex logic. This will help maintain clarity and ease future development.
4. **Testing**: Implement unit tests for critical game logic components, such as tournament progression, betting outcomes, and evolution phase mechanics. Use a testing framework like NUnit or xUnit.
5. **Performance**: Ensure that the game runs smoothly, especially during combat rounds. Optimize rendering and game logic to maintain a consistent frame rate.
6. **Error handling**: Implement robust error handling, especially for network operations (lobby creation/joining) and database interactions. Provide user-friendly error messages when issues arise.
7. **Version control**: Use Git for version control. Make regular commits with clear messages that describe the changes made. Use branches for new features or bug fixes to keep the main branch stable. Always push on a separate branch and create pull requests for code review before merging into the main branch.
8. **Up-to-date C#/.NET documentation**: Use Context7's MCP to resolve the relevant library and fetch current C#/.NET, AvaloniaUI, MonoGame documentation before relying on framework, runtime, or language-version-specific behavior. Prefer official Microsoft documentation surfaced through Context7 when working with newer APIs or unfamiliar features.

## Build, test, and lint commands

No runnable build, test, or lint commands are defined in this repository yet. The current repo content is product documentation only (`GDD.md`).

## High-level architecture

The project is designed as a **C# desktop game client** where **AvaloniaUI** is the application shell and **MonoGame** is embedded for real-time 2D combat.

- **AvaloniaUI** owns home/lobby/history flows, tournament and bracket screens, upgrade UI, spectator UI, and overlays.
- **MonoGame** owns in-match rendering, combat simulation, hitboxes, animation timing, and moment-to-moment gameplay input.
- **Shared C# services** synchronize match state between UI overlays and the combat loop.
- The **host-created lobby** is authoritative for tournament state, betting state, and combat outcomes in multiplayer sessions.
- **PostgreSQL** stores users and tournaments/matches, with JSON payloads used for flexible history and match-detail data.
- A documented fallback allows running MonoGame in a controlled borderless window if embedded hosting is constrained on a target OS.

## Key project conventions

- Tournament design is fixed to **8 teams / 16 players** in a **double-elimination** bracket.
- Each bracket matchup is resolved by **one combat round**; there are no best-of series in the bracket.
- Team composition is role-constrained: **2 players per team**, using **Melee** and **Ranged** roles.
- After every round, players always go through an evolution phase:
  - replace their current ability with a new one
  - choose a persistent stat buff for the remaining tournament
- Lobby access uses a **4-digit join code**.
- Spectator gameplay is first-class: betting and spectator lists are in dedicated UI tabs, and outcomes include a spectator betting podium.
- Keep terminology consistent with the GDD/user stories (`round`, `bracket`, `evolution phase`, `spectator`, `bettor`, `podium`) across code and UI.
