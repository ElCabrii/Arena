using CommunityToolkit.Mvvm.ComponentModel;
using Arena.App.Services;
using Arena.Core.Players;

namespace Arena.App.ViewModels;

public sealed partial class EvolutionPlayerChoiceViewModel : ViewModelBase
{
    public EvolutionPlayerChoiceViewModel(PlayerSlot player)
    {
        ArgumentNullException.ThrowIfNull(player);

        PlayerId = player.PlayerId;
        PlayerName = player.Profile.Username;
        Role = player.Role.ToString();
        CurrentAbility = player.CurrentAbilityId;
        AvailableAbilities = DemoDataFactory.GetReplacementAbilities(player.Role, player.CurrentAbilityId);
        SelectedAbility = AvailableAbilities[0];
        AvailableBuffs = Enum.GetValues<StatBuffType>();
        SelectedBuff = AvailableBuffs[(player.Buffs.Count + (int)player.Role) % AvailableBuffs.Count];
    }

    public IReadOnlyList<string> AvailableAbilities { get; }

    public IReadOnlyList<StatBuffType> AvailableBuffs { get; }

    public string CurrentAbility { get; }

    public Guid PlayerId { get; }

    public string PlayerName { get; }

    public string Role { get; }

    [ObservableProperty]
    private string selectedAbility;

    [ObservableProperty]
    private StatBuffType selectedBuff;
}