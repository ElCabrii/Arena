using System.Numerics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using Vector2 = Microsoft.Xna.Framework.Vector2;
using NumericsVector2 = System.Numerics.Vector2;

namespace Arena.Combat;

/// <summary>
/// Hosts a MonoGame window for one combat round and returns the authoritative result.
/// </summary>
public sealed class CombatMatchRunner
{
    /// <summary>
    /// Runs a combat round on a dedicated background thread.
    /// </summary>
    public Task<CombatRoundResult> RunAsync(
        CombatMatchRequest request,
        IProgress<CombatMatchSnapshot>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Task.Factory.StartNew(
            () => Run(request, progress, cancellationToken),
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    /// <summary>
    /// Runs a combat round synchronously.
    /// </summary>
    public CombatRoundResult Run(
        CombatMatchRequest request,
        IProgress<CombatMatchSnapshot>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var game = new CombatRoundGame(request, progress, cancellationToken);
        game.Run();
        return game.GetResult();
    }
}

internal sealed class CombatRoundGame : Game
{
    private readonly CancellationToken cancellationToken;
    private readonly GraphicsDeviceManager graphics;
    private readonly IProgress<CombatMatchSnapshot>? progress;
    private readonly CombatMatchRequest request;
    private readonly CombatMatchSimulator simulator;

    private CombatRoundResult? result;
    private SpriteBatch? spriteBatch;
    private Texture2D? pixel;

    public CombatRoundGame(
        CombatMatchRequest request,
        IProgress<CombatMatchSnapshot>? progress,
        CancellationToken cancellationToken)
    {
        this.request = request;
        this.progress = progress;
        this.cancellationToken = cancellationToken;
        simulator = new CombatMatchSimulator(request);

        graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1280,
            PreferredBackBufferHeight = 720,
            SynchronizeWithVerticalRetrace = true
        };

        IsFixedTimeStep = true;
        TargetElapsedTime = TimeSpan.FromSeconds(1d / 60d);
        IsMouseVisible = true;
    }

    public CombatRoundResult GetResult()
    {
        return result ?? simulator.ForceComplete();
    }

    protected override void Initialize()
    {
        Window.Title = $"ARENA Combat - {request.TeamA.TeamName} vs {request.TeamB.TeamName}";
        Window.AllowUserResizing = false;
        base.Initialize();
    }

    protected override void LoadContent()
    {
        spriteBatch = new SpriteBatch(GraphicsDevice);
        pixel = new Texture2D(GraphicsDevice, 1, 1);
        pixel.SetData([Color.White]);
        progress?.Report(simulator.Snapshot);
    }

    protected override void Update(GameTime gameTime)
    {
        if (cancellationToken.IsCancellationRequested || Keyboard.GetState().IsKeyDown(Keys.Escape))
        {
            result ??= simulator.ForceComplete();
            Exit();
            return;
        }

        var input = new CombatInputFrame(
            ReadMovement(Keys.A, Keys.D, Keys.W, Keys.S),
            ReadMovement(Keys.Left, Keys.Right, Keys.Up, Keys.Down));

        simulator.Step(gameTime.ElapsedGameTime, input);
        progress?.Report(simulator.Snapshot);

        if (simulator.Result is not null)
        {
            result = simulator.Result;
            Exit();
            return;
        }

        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(pixel);

        GraphicsDevice.Clear(new Color(8, 15, 24));
        spriteBatch.Begin();

        DrawArena(spriteBatch, pixel);
        DrawProjectiles(spriteBatch, pixel);
        DrawFighters(spriteBatch, pixel);

        spriteBatch.End();
        base.Draw(gameTime);
    }

    private void DrawArena(SpriteBatch batch, Texture2D brush)
    {
        DrawRectangle(batch, brush, new Rectangle(60, 50, 1160, 620), new Color(17, 24, 39));
        DrawRectangle(batch, brush, new Rectangle(58, 48, 1164, 2), new Color(34, 197, 94));
        DrawRectangle(batch, brush, new Rectangle(58, 670, 1164, 2), new Color(34, 197, 94));
        DrawRectangle(batch, brush, new Rectangle(58, 48, 2, 624), new Color(34, 197, 94));
        DrawRectangle(batch, brush, new Rectangle(1220, 48, 2, 624), new Color(34, 197, 94));
        DrawRectangle(batch, brush, new Rectangle(639, 70, 2, 580), new Color(71, 85, 105));
    }

    private void DrawProjectiles(SpriteBatch batch, Texture2D brush)
    {
        foreach (var projectile in simulator.Projectiles)
        {
            var color = projectile.TeamId == request.TeamA.TeamId ? new Color(96, 165, 250) : new Color(251, 146, 60);
            DrawRectangle(
                batch,
                brush,
                new Rectangle((int)projectile.Position.X + 60 - 5, (int)projectile.Position.Y + 50 - 5, 10, 10),
                color);
        }
    }

    private void DrawFighters(SpriteBatch batch, Texture2D brush)
    {
        foreach (var fighter in simulator.Fighters)
        {
            var isTeamA = fighter.TeamId == request.TeamA.TeamId;
            var fillColor = isTeamA
                ? fighter.Definition.Role == Arena.Core.Players.RoleType.Melee ? new Color(59, 130, 246) : new Color(56, 189, 248)
                : fighter.Definition.Role == Arena.Core.Players.RoleType.Melee ? new Color(249, 115, 22) : new Color(251, 191, 36);
            if (!fighter.IsAlive)
            {
                fillColor = new Color(51, 65, 85);
            }

            var bounds = new Rectangle((int)fighter.Position.X + 60 - 20, (int)fighter.Position.Y + 50 - 20, 40, 40);
            DrawRectangle(batch, brush, bounds, fillColor);

            if (fighter.IsPlayerControlled)
            {
                DrawOutline(batch, brush, bounds, new Color(241, 245, 249));
            }

            var healthPercent = fighter.CurrentHealth / fighter.MaxHealth;
            var healthWidth = (int)(40 * healthPercent);
            DrawRectangle(batch, brush, new Rectangle(bounds.X, bounds.Y - 10, 40, 5), new Color(51, 65, 85));
            DrawRectangle(batch, brush, new Rectangle(bounds.X, bounds.Y - 10, healthWidth, 5), new Color(34, 197, 94));
        }
    }

    private static void DrawOutline(SpriteBatch batch, Texture2D brush, Rectangle bounds, Color color)
    {
        DrawRectangle(batch, brush, new Rectangle(bounds.X - 2, bounds.Y - 2, bounds.Width + 4, 2), color);
        DrawRectangle(batch, brush, new Rectangle(bounds.X - 2, bounds.Bottom, bounds.Width + 4, 2), color);
        DrawRectangle(batch, brush, new Rectangle(bounds.X - 2, bounds.Y - 2, 2, bounds.Height + 4), color);
        DrawRectangle(batch, brush, new Rectangle(bounds.Right, bounds.Y - 2, 2, bounds.Height + 4), color);
    }

    private static void DrawRectangle(SpriteBatch batch, Texture2D brush, Rectangle bounds, Color color)
    {
        batch.Draw(brush, bounds, color);
    }

    private static NumericsVector2 ReadMovement(Keys left, Keys right, Keys up, Keys down)
    {
        var keyboardState = Keyboard.GetState();
        var movement = NumericsVector2.Zero;

        if (keyboardState.IsKeyDown(left))
        {
            movement.X -= 1f;
        }

        if (keyboardState.IsKeyDown(right))
        {
            movement.X += 1f;
        }

        if (keyboardState.IsKeyDown(up))
        {
            movement.Y -= 1f;
        }

        if (keyboardState.IsKeyDown(down))
        {
            movement.Y += 1f;
        }

        return movement.LengthSquared() > 1f ? NumericsVector2.Normalize(movement) : movement;
    }
}