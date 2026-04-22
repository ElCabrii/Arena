using CommunityToolkit.Mvvm.ComponentModel;
using Arena.Combat;
using Arena.Core.Players;

namespace Arena.App.ViewModels;

public sealed partial class CombatFighterStatusViewModel : ViewModelBase
{
    public CombatFighterStatusViewModel(Guid playerId, string displayName, RoleType role, bool isControlled)
    {
        PlayerId = playerId;
        DisplayName = displayName;
        RoleLabel = role.ToString();
        ControlLabel = isControlled ? "Player Controlled" : "AI Controlled";
        HealthLabel = "Ready";
        HealthPercent = 1d;
    }

    public string ControlLabel { get; }

    public string DisplayName { get; }

    [ObservableProperty]
    private string healthLabel;

    [ObservableProperty]
    private double healthPercent;

    public Guid PlayerId { get; }

    public string RoleLabel { get; }

    public void Update(CombatFighterSnapshot snapshot)
    {
        HealthPercent = snapshot.MaxHealth <= 0f ? 0d : snapshot.CurrentHealth / snapshot.MaxHealth;
        HealthLabel = snapshot.IsAlive
            ? $"{MathF.Ceiling(snapshot.CurrentHealth)}/{MathF.Ceiling(snapshot.MaxHealth)} HP"
            : "Eliminated";
    }
}