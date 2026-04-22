using CommunityToolkit.Mvvm.Input;
using Arena.App.Models;

namespace Arena.App.ViewModels;

public sealed class GameHistoryViewModel : ViewModelBase
{
    public GameHistoryViewModel(IEnumerable<GameHistoryRecord> historyRecords, Action goHome)
    {
        ArgumentNullException.ThrowIfNull(historyRecords);
        ArgumentNullException.ThrowIfNull(goHome);

        Records = historyRecords
            .OrderByDescending(record => record.CompletedAt)
            .Select(record => new GameHistoryRecordViewModel(record))
            .ToArray();
        HomeCommand = new RelayCommand(goHome);
    }

    public IRelayCommand HomeCommand { get; }

    public IReadOnlyList<GameHistoryRecordViewModel> Records { get; }
}